using Microsoft.AspNetCore.Components.WebAssembly.Http;
using Microsoft.JSInterop;
using SGC.AntonioAnte.Client.Infrastructure.Security;
using SGC.AntonioAnte.Client.Services.Seguridad.Contracts;
using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Client.Infrastructure.Http
{
    public sealed class IdentityHandler : DelegatingHandler
    {
        private TimeSpan MargenRenovacion =>
            TimeSpan.FromSeconds(
                _settings.RefreshMarginSeconds);

        private readonly AuthSessionState _sessionState;

        private readonly IAuthService _authService;

        private readonly ApiEndpointSettings _settings;

        private readonly BrowserAuthCoordinator _browserCoordinator;

        public IdentityHandler(
            AuthSessionState sessionState,
            IAuthService authService,
            ApiEndpointSettings settings,
            BrowserAuthCoordinator browserCoordinator)
        {
            _sessionState = sessionState;

            _authService = authService;

            _settings = settings;

            _browserCoordinator = browserCoordinator;
        }

        protected override async Task<HttpResponseMessage>
            SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
        {
            // =============================================
            // 1. VALIDAR DESTINO
            // =============================================

            if (!_settings.EsDestinoPermitido(
                    request.RequestUri))
            {
                throw new InvalidOperationException(
                    "El destino HTTP no pertenece " +
                    "a la API autorizada.");
            }

            request.SetBrowserRequestOption(
                "redirect",
                "error");

            request.SetBrowserRequestCredentials(
                BrowserRequestCredentials.Omit);

            request.Headers.Authorization = null;

            // =============================================
            // 2. CAPTURAR SESIÓN ORIGINAL
            // =============================================

            if (!await ComprobarIdentidadCompartidaAsync())
            {
                return CrearRespuestaLocal(
                    request,
                    HttpStatusCode.Unauthorized,
                    "CLIENTE_IDENTIDAD_CAMBIADA",
                    "La identidad cambió o no pudo comprobarse.");
            }

            var sesionOriginal =
                _sessionState.Sesion;

            if (sesionOriginal == null)
            {
                return CrearRespuestaLocal(
                    request,
                    HttpStatusCode.Unauthorized,
                    "CLIENTE_SIN_SESION",
                    "No existe una sesión local autenticada.");
            }

            // =============================================
            // 3. RENOVACIÓN PREVENTIVA
            // =============================================

            if (_sessionState.RequiereRenovacion(
                    MargenRenovacion))
            {
                var renovacion = await _authService
                    .RenovarSesionAsync(
                        sesionOriginal.AccessToken,
                        cancellationToken);

                // No ejecutar una solicitud que pertenecía
                // a otro funcionario o sesión.

                if (!await ComprobarIdentidadCompartidaAsync() ||
                    !EsMismaSesion(sesionOriginal))
                {
                    return CrearRespuestaLocal(
                        request,
                        HttpStatusCode.Unauthorized,
                        "CLIENTE_SESION_CAMBIADA",
                        "La sesión dejó de estar disponible.");
                }

                if (!renovacion.Exitoso &&
                    !_sessionState.TieneAccessTokenVigente)
                {
                    return CrearRespuestaRenovacionFallida(
                        request,
                        renovacion);
                }
            }

            // =============================================
            // 4. OBTENER ACCESS TOKEN UTILIZABLE
            // =============================================

            if (!await ComprobarIdentidadCompartidaAsync() ||
                !EsMismaSesion(sesionOriginal))
            {
                return CrearRespuestaLocal(
                    request,
                    HttpStatusCode.Unauthorized,
                    "CLIENTE_SESION_CAMBIADA",
                    "La sesión dejó de estar disponible.");
            }

            var token =
                _sessionState.ObtenerAccessToken();

            if (string.IsNullOrWhiteSpace(token))
            {
                return CrearRespuestaLocal(
                    request,
                    HttpStatusCode.Unauthorized,
                    "CLIENTE_TOKEN_NO_DISPONIBLE",
                    "No existe un Access Token utilizable.");
            }

            request.Headers.Authorization =
                new AuthenticationHeaderValue(
                    "Bearer",
                    token);

            // =============================================
            // 5. ENVIAR SOLICITUD ORIGINAL
            // =============================================

            var respuesta = await base.SendAsync(
                request,
                cancellationToken);

            // No entregar datos de una identidad anterior
            // si la sesión cambió durante la solicitud.

            if (!await ComprobarRespuestaAsync(respuesta, sesionOriginal))
            {
                return CrearRespuestaLocal(
                    request,
                    HttpStatusCode.Unauthorized,
                    "CLIENTE_SESION_CAMBIADA",
                    "La sesión cambió durante la solicitud.");
            }

            if (respuesta.StatusCode !=
                HttpStatusCode.Unauthorized)
            {
                return respuesta;
            }

            // =============================================
            // 6. TRATAR HTTP 401
            // =============================================

            ResultadoRenovacionSesion resultado;

            try
            {
                resultado = await _authService
                    .RenovarSesionAsync(
                        token,
                        cancellationToken);

                if (!await ComprobarIdentidadCompartidaAsync() ||
                    !EsMismaSesion(sesionOriginal))
                {
                    respuesta.Dispose();

                    return CrearRespuestaLocal(
                        request,
                        HttpStatusCode.Unauthorized,
                        "CLIENTE_SESION_CAMBIADA",
                        "La sesión cambió durante la renovación.");
                }
            }
            catch
            {
                respuesta.Dispose();

                throw;
            }

            if (!resultado.Exitoso)
            {
                return respuesta;
            }

            // =============================================
            // 7. NO REPETIR ESCRITURAS
            // =============================================

            if (!PuedeReintentarse(request))
            {
                return respuesta;
            }

            // Verificar la generación antes de preparar el reintento.
            if (!await ComprobarRespuestaAsync(respuesta, sesionOriginal))
            {
                return CrearRespuestaLocal(
                    request,
                    HttpStatusCode.Unauthorized,
                    "CLIENTE_SESION_CAMBIADA",
                    "La sesión cambió antes del reintento.");
            }

            var nuevoToken =
                _sessionState.ObtenerAccessToken();

            if (string.IsNullOrWhiteSpace(nuevoToken) ||
                nuevoToken == token)
            {
                return respuesta;
            }

            // =============================================
            // 8. REINTENTAR LECTURA UNA SOLA VEZ
            // =============================================

            using var reintento =
                ClonarPeticionLectura(request);

            reintento.Headers.Authorization =
                new AuthenticationHeaderValue(
                    "Bearer",
                    nuevoToken);

            reintento.SetBrowserRequestCredentials(
                BrowserRequestCredentials.Omit);

            reintento.SetBrowserRequestOption(
                "redirect",
                "error");

            respuesta.Dispose();

            // Usar base.SendAsync evita volver a entrar
            // recursivamente en este IdentityHandler.

            var respuestaReintento =
                await base.SendAsync(
                    reintento,
                    cancellationToken);

            if (!await ComprobarRespuestaAsync(respuestaReintento, sesionOriginal))
            {
                return CrearRespuestaLocal(
                    request,
                    HttpStatusCode.Unauthorized,
                    "CLIENTE_SESION_CAMBIADA",
                    "La sesión cambió durante el reintento.");
            }

            return respuestaReintento;
        }

        // =============================================
        // 9. COMPROBAR IDENTIDAD
        // =============================================

        private async Task<bool>
            ComprobarIdentidadCompartidaAsync()
        {
            try
            {
                await _browserCoordinator
                    .InicializarAsync();

                return await _browserCoordinator
                    .ComprobarGeneracionAsync();
            }
            catch (JSException)
            {
                _sessionState.LimpiarSesion(
                    EstadoSesionCliente.ConexionNoDisponible);

                return false;
            }
        }

        private async Task<bool> ComprobarRespuestaAsync(
            HttpResponseMessage respuesta,
            AuthSessionSnapshot sesionOriginal)
        {
            var valida = false;

            try
            {
                valida = await ComprobarIdentidadCompartidaAsync() &&
                         EsMismaSesion(sesionOriginal);

                return valida;
            }
            finally
            {
                if (!valida)
                {
                    respuesta.Dispose();
                }
            }
        }

        private bool EsMismaSesion(
            AuthSessionSnapshot sesionOriginal)
        {
            var actual = _sessionState.Sesion;

            return actual != null &&
                   actual.SesionId ==
                       sesionOriginal.SesionId &&
                   actual.UsuarioId ==
                       sesionOriginal.UsuarioId;
        }

        // =============================================
        // 10. POLÍTICA DE REINTENTOS
        // =============================================

        private static bool PuedeReintentarse(
            HttpRequestMessage request)
        {
            return request.Content == null &&
                (
                    request.Method == HttpMethod.Get ||
                    request.Method == HttpMethod.Head
                );
        }

        private static HttpRequestMessage
            ClonarPeticionLectura(
                HttpRequestMessage original)
        {
            var clon = new HttpRequestMessage(
                original.Method,
                original.RequestUri)
            {
                Version = original.Version,

                VersionPolicy = original.VersionPolicy
            };

            foreach (var header in original.Headers)
            {
                clon.Headers.TryAddWithoutValidation(
                    header.Key,
                    header.Value);
            }

            foreach (var opcion in original.Options)
            {
                clon.Options.Set(
                    new HttpRequestOptionsKey<object?>(
                        opcion.Key),
                    opcion.Value);
            }

            return clon;
        }

        // =============================================
        // 11. RESPUESTAS LOCALES CONTROLADAS
        // =============================================

        private static HttpResponseMessage
            CrearRespuestaRenovacionFallida(
                HttpRequestMessage request,
                ResultadoRenovacionSesion resultado)
        {
            var status = resultado.Estado switch
            {
                EstadoRenovacionSesion.SesionInvalida =>
                    HttpStatusCode.Unauthorized,

                EstadoRenovacionSesion.OperacionObsoleta =>
                    HttpStatusCode.Unauthorized,

                EstadoRenovacionSesion.LimiteSolicitudes =>
                    HttpStatusCode.TooManyRequests,

                EstadoRenovacionSesion.ConflictoConcurrencia =>
                    HttpStatusCode.Conflict,

                EstadoRenovacionSesion.AccesoDenegado =>
                    HttpStatusCode.Forbidden,

                _ => HttpStatusCode.ServiceUnavailable
            };

            var respuesta = CrearRespuestaLocal(
                request,
                status,
                "CLIENTE_RENOVACION_NO_DISPONIBLE",
                resultado.Mensaje);

            if (resultado.ReintentarEnSegundos.HasValue)
            {
                respuesta.Headers.RetryAfter =
                    new RetryConditionHeaderValue(
                        TimeSpan.FromSeconds(
                            resultado.ReintentarEnSegundos.Value));
            }

            return respuesta;
        }

        private static HttpResponseMessage
            CrearRespuestaLocal(
                HttpRequestMessage request,
                HttpStatusCode status,
                string codigo,
                string mensaje)
        {
            return new HttpResponseMessage(status)
            {
                RequestMessage = request,

                Content = JsonContent.Create(new
                {
                    Status = (int)status,

                    Codigo = codigo,

                    Mensaje = mensaje
                })
            };
        }
    }
}
