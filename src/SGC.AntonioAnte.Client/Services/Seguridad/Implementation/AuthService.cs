using SGC.AntonioAnte.Client.Infrastructure.Http;
using SGC.AntonioAnte.Client.Infrastructure.Security;
using SGC.AntonioAnte.Client.Services.Seguridad.Contracts;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;
using Microsoft.JSInterop;
using System.Net.Http.Headers;
using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Client.Services.Seguridad.Implementation
{
    public sealed class AuthService : IAuthService
    {
        private const string RutaBase =
            "api/v1/seguridad/auth/";

        private readonly IHttpClientFactory _httpClientFactory;

        private readonly AuthSessionState _sessionState;

        private readonly AuthOperationCoordinator _coordinator;

        private readonly JsonSerializerOptions _jsonOptions =
            new(JsonSerializerDefaults.Web);

        private readonly LogoutPendingState _logoutPending;

        private readonly BrowserAuthCoordinator _browserCoordinator;

        private readonly ApiEndpointSettings _apiSettings;
        // Solo memoria de esta instancia/pestaña. Nunca guardar en Web Storage.
        private MfaDesafioDto? _mfa;
        private long _mfaVersion;
        private string? _mfaGeneracion;

        public void DescartarMfaLocal()
        {
            _mfa = null;
            _mfaGeneracion = null;
            _mfaVersion = -1;
        }

        public AuthService(
            IHttpClientFactory httpClientFactory,
            AuthSessionState sessionState,
            AuthOperationCoordinator coordinator,
            LogoutPendingState logoutPending,
            BrowserAuthCoordinator browserCoordinator,
            ApiEndpointSettings apiSettings)
        {
            _httpClientFactory = httpClientFactory;

            _sessionState = sessionState;

            _coordinator = coordinator;

            _logoutPending = logoutPending;

            _browserCoordinator = browserCoordinator;

            _apiSettings = apiSettings;
        }

        // =====================================================
        // 1. LOGIN
        // =====================================================

        private async Task<LoginResultadoDto>
           LoginInternamenteAsync(
                LoginDto credenciales,
                CancellationToken cancellationToken)
        {
            await _coordinator.Semaphore
                .WaitAsync(cancellationToken);

            try
            {
                // Un login explícito representa una nueva
                // operación de establecimiento de identidad.

                DescartarMfaLocal();
                _sessionState.LimpiarSesion(
                    EstadoSesionCliente.NoAutenticada);

                // Impedir restauraciones involuntarias si la
                // solicitud se interrumpe antes de confirmarse.

                await _logoutPending.MarcarAsync();

                var version = _sessionState.Version;

                using var client =
                    CrearClienteAutenticacion();

                using var respuesta =
                    await client.PostAsJsonAsync(
                        RutaBase + "login",
                        credenciales,
                        cancellationToken);

                if (!respuesta.IsSuccessStatusCode)
                {
                    var error = await AuthHttpResponseReader
                        .LeerErrorAsync(
                            respuesta,
                            cancellationToken);

                    return new LoginResultadoDto
                    {
                        Exitoso = false,

                        StatusCode = error.StatusCode,

                        Codigo = error.Codigo,

                        Mensaje = error.Mensaje,

                        CuentaBloqueada =
                            respuesta.StatusCode ==
                                HttpStatusCode.Locked,

                        SegundosRestantes =
                            error.SegundosRestantes
                    };
                }

                if (respuesta.StatusCode != HttpStatusCode.Accepted)
                    return LoginFallido("La respuesta no corresponde al protocolo MFA.");
                var resultado = await respuesta.Content.ReadFromJsonAsync<RespuestaApi<MfaDesafioDto>>(
                    _jsonOptions, cancellationToken);
                var desafio = resultado?.Data;
                if (desafio == null || desafio.Credencial?.Length != 76 ||
                    desafio.ExpiraUtc <= DateTimeOffset.UtcNow ||
                    !_sessionState.EsVersionActual(version) ||
                    !await _browserCoordinator.ComprobarGeneracionAsync())
                    return LoginFallido("El proceso de autenticación no pudo confirmarse.");
                cancellationToken.ThrowIfCancellationRequested();

                _mfa = desafio;
                _mfaVersion = version;
                _mfaGeneracion = _browserCoordinator.Generation;
                return PendienteMfa("Complete la autenticación de doble factor.");

            }
            catch (JSException)
            {
                _sessionState.LimpiarSesion(
                    EstadoSesionCliente.RevocacionPendiente);

                return LoginFallido(
                    "No se pudo comprobar el almacenamiento " +
                    "de seguridad del navegador.");
            }
            catch (HttpRequestException)
            {
                return LoginFallido(
                    "No se pudo establecer comunicación " +
                    "con el servidor.");
            }
            catch (OperationCanceledException)
                when (!cancellationToken.IsCancellationRequested)
            {
                return LoginFallido(
                    "El servidor tardó demasiado en responder.");
            }
            catch (JsonException)
            {
                return LoginFallido(
                    "La respuesta del servidor no es válida.");
            }
            finally
            {
                _coordinator.Semaphore.Release();
            }
        }

        public async Task<LoginResultadoDto> LoginAsync(
            LoginDto credenciales,
            CancellationToken cancellationToken = default)
        {
            try
            {
                return await _browserCoordinator.EjecutarAsync(
                    async () =>
                    {
                        cancellationToken
                            .ThrowIfCancellationRequested();

                        await _browserCoordinator
                            .IniciarCambioIdentidadAsync();

                        var resultado =
                            await LoginInternamenteAsync(
                                credenciales,
                                cancellationToken);

                        if (resultado.Exitoso)
                        {
                            await _browserCoordinator
                                .FinalizarCambioIdentidadAsync();
                        }

                        return resultado;
                    });
            }
            catch (JSException)
            {
                _sessionState.LimpiarSesion(
                    EstadoSesionCliente.ConexionNoDisponible);

                return LoginFallido(
                    "No se pudo establecer la coordinación " +
                    "segura del navegador.");
            }
        }

        private LoginResultadoDto PendienteMfa(string mensaje, string codigo = "", int status = 202,
            MfaConfiguracionDto? configuracion = null) => new()
        {
            Exitoso = false, MfaRequerido = _mfa != null,
            RequiereEnrolamiento = _mfa?.RequiereEnrolamiento == true,
            MfaExpiraUtc = _mfa?.ExpiraUtc, ConfiguracionMfa = configuracion,
            Mensaje = mensaje, Codigo = codigo, StatusCode = status
        };

        public Task<LoginResultadoDto> PrepararRecuperacionExcepcionalMfaAsync(string autorizacion, CancellationToken ct = default) =>
            EjecutarMfaAsync(true, string.Empty, ct, autorizacionExcepcional: autorizacion);

        public Task<LoginResultadoDto> PrepararMfaAsync(CancellationToken ct = default) =>
            EjecutarMfaAsync(true, string.Empty, ct);

        public Task<LoginResultadoDto> VerificarMfaAsync(string codigo, CancellationToken ct = default, bool usarCodigoRecuperacion = false) =>
            EjecutarMfaAsync(false, codigo, ct, usarCodigoRecuperacion);

        public async Task<bool> CancelarMfaAsync(CancellationToken ct = default)
        {
            var observado = _mfa;
            var generacion = _mfaGeneracion;
            if (observado == null) return true;
            // Descartar inmediatamente en memoria, incluso sin conexión.
            DescartarMfaLocal();
            try
            {
                return await _browserCoordinator.EjecutarAsync(async () =>
                {
                    await _coordinator.Semaphore.WaitAsync(ct);
                    try
                    {
                        if (generacion != _browserCoordinator.Generation ||
                            !await _browserCoordinator.ComprobarGeneracionAsync()) return false;
                        using var client = CrearClienteAutenticacion();
                        using var res = await client.PostAsJsonAsync(RutaBase + "mfa/cancelar",
                            new MfaSolicitudDto { Credencial = observado.Credencial }, ct);
                        return res.IsSuccessStatusCode;
                    }
                    finally { _coordinator.Semaphore.Release(); }
                });
            }
            catch (Exception ex) when (ex is JSException or HttpRequestException or OperationCanceledException)
            { return false; }
        }

        private async Task<LoginResultadoDto> EjecutarMfaAsync(bool preparar, string codigo, CancellationToken ct, bool usarCodigoRecuperacion = false, string? autorizacionExcepcional = null)
        {
            var observado = _mfa;
            if (observado == null) return LoginFallido("Inicie sesión nuevamente.");
            try
            {
                return await _browserCoordinator.EjecutarAsync(async () =>
                {
                    await _coordinator.Semaphore.WaitAsync(ct);
                    try
                    {
                        if (!ReferenceEquals(observado, _mfa) ||
                            observado.ExpiraUtc <= DateTimeOffset.UtcNow ||
                            _mfaGeneracion != _browserCoordinator.Generation ||
                            !_sessionState.EsVersionActual(_mfaVersion) ||
                            !await _browserCoordinator.ComprobarGeneracionAsync())
                        {
                            if (ReferenceEquals(observado, _mfa)) DescartarMfaLocal();
                            return LoginFallido("El proceso de inicio de sesión cambió o expiró. Inicie nuevamente.");
                        }
                        if (preparar && !observado.RequiereEnrolamiento && autorizacionExcepcional == null)
                            return PendienteMfa("El autenticador ya está configurado.");

                        using var client = CrearClienteAutenticacion();
                        using var res = preparar
                            ? await client.PostAsJsonAsync(RutaBase + "mfa/configurar",
                                new MfaSolicitudDto { Credencial = observado.Credencial, AutorizacionExcepcional = autorizacionExcepcional }, ct)
                            : await client.PostAsJsonAsync(RutaBase + "mfa/verificar",
                                new MfaCodigoDto { Credencial = observado.Credencial, Codigo = codigo,
                                    UsarCodigoRecuperacion = usarCodigoRecuperacion }, ct);

                        if (!res.IsSuccessStatusCode)
                        {
                            var error = await AuthHttpResponseReader.LeerErrorAsync(res, ct);
                            if (error.Codigo == "MFA_CODIGO_INVALIDO" ||
                                error.Codigo == AuthErrorCodes.LimiteSolicitudes)
                                return PendienteMfa(error.Mensaje, error.Codigo, error.StatusCode);
                            DescartarMfaLocal();
                            return new LoginResultadoDto { Mensaje = error.Mensaje,
                                Codigo = error.Codigo, StatusCode = error.StatusCode };
                        }

                        if (preparar)
                        {
                            var data = (await res.Content.ReadFromJsonAsync<RespuestaApi<MfaConfiguracionDto>>(
                                _jsonOptions, ct))?.Data;
                            if (data == null || data.ClaveManual.Length != 32 ||
                                string.IsNullOrWhiteSpace(data.QrPngBase64) ||
                                data.ExpiraUtc <= DateTimeOffset.UtcNow ||
                                !ReferenceEquals(observado, _mfa) ||
                                !_sessionState.EsVersionActual(_mfaVersion))
                            {
                                DescartarMfaLocal();
                                return LoginFallido("No se pudo confirmar la configuración del autenticador.");
                            }
                            if (autorizacionExcepcional != null) observado.RequiereEnrolamiento = true;
                            return PendienteMfa("Escanee el código QR y confirme.", configuracion: data);
                        }

                        var tokens = (await res.Content.ReadFromJsonAsync<RespuestaApi<TokenResponseDto>>(
                            _jsonOptions, ct))?.Data;
                        // El servidor pudo haber confirmado la sesión; si no podemos
                        // comprobar esta respuesta, mantener el bloqueo de restauración.
                        if (tokens == null || !ReferenceEquals(observado, _mfa) ||
                            !Guid.TryParseExact(observado.Credencial.Substring(0, 32), "N", out var usuarioEsperado) ||
                            !await _browserCoordinator.ComprobarGeneracionAsync() ||
                            !_sessionState.IntentarEstablecerSesion(tokens, _mfaVersion, usuarioEsperado))
                        {
                            DescartarMfaLocal();
                            return LoginFallido("No se pudo confirmar la sesión. Inicie nuevamente.");
                        }

                        var codigos = tokens.CodigosRecuperacion;
                        tokens.CodigosRecuperacion = null;
                        DescartarMfaLocal();
                        await _browserCoordinator.FinalizarCambioIdentidadAsync();
                        await _logoutPending.LimpiarAsync();
                        _coordinator.Restablecer();
                        return new LoginResultadoDto
                        {
                            Exitoso = true, Tokens = tokens, CodigosRecuperacion = codigos, StatusCode = (int)res.StatusCode,
                            Mensaje = "Inicio de sesión exitoso."
                        };
                    }
                    finally { _coordinator.Semaphore.Release(); }
                });
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                if (ReferenceEquals(observado, _mfa)) DescartarMfaLocal();
                throw;
            }
            catch (Exception ex) when (ex is JSException or HttpRequestException or
                OperationCanceledException or JsonException)
            {
                // No repetir automáticamente una verificación cuyo commit pudo confirmarse.
                if (ReferenceEquals(observado, _mfa)) DescartarMfaLocal();
                if (_sessionState.TieneSesion)
                    _sessionState.LimpiarSesion(EstadoSesionCliente.RevocacionPendiente);
                return LoginFallido("No se pudo confirmar la operación. Inicie sesión nuevamente.");
            }
        }

        // =====================================================
        // 2. RENOVAR SESIÓN
        // =====================================================

        private async Task<ResultadoRenovacionSesion>
            RenovarInternamenteAsync(
                string? accessTokenObservado,
                CancellationToken cancellationToken)
        {
            // Capturar la sesión antes de esperar el semáforo.
            // Así podremos detectar un cambio de identidad.

            var sesionObservada = _sessionState.Sesion;

            await _coordinator.Semaphore
                .WaitAsync(cancellationToken);

            try
            {
                if (_sessionState.Estado ==
                        EstadoSesionCliente.Cerrando ||
                    _sessionState.Estado ==
                        EstadoSesionCliente.RevocacionPendiente ||
                    _sessionState.Estado ==
                        EstadoSesionCliente.NoAutenticada)
                {
                    return CrearResultadoRenovacion(
                        EstadoRenovacionSesion.OperacionObsoleta,
                        "La sesión local se encuentra cerrada.");
                }

                try
                {
                    if (await _logoutPending.ExisteAsync())
                    {
                        _sessionState.LimpiarSesion(
                            EstadoSesionCliente.RevocacionPendiente);

                        return CrearResultadoRenovacion(
                            EstadoRenovacionSesion.OperacionObsoleta,
                            "Existe un cierre de sesión pendiente.");
                    }
                }
                catch (JSException)
                {
                    _sessionState.LimpiarSesion(
                        EstadoSesionCliente.ConexionNoDisponible);

                    return CrearResultadoRenovacion(
                        EstadoRenovacionSesion.ErrorTemporal,
                        "No se pudo comprobar el estado de seguridad.");
                }

                var sesionAnterior = _sessionState.Sesion;

                // No permitir que una solicitud pendiente
                // renueve las credenciales de otro funcionario.

                if (sesionObservada != null &&
                    (
                        sesionAnterior == null ||
                        sesionAnterior.SesionId !=
                            sesionObservada.SesionId ||
                        sesionAnterior.UsuarioId !=
                            sesionObservada.UsuarioId
                    ))
                {
                    return CrearResultadoRenovacion(
                        EstadoRenovacionSesion.OperacionObsoleta,
                        "La sesión cambió durante la operación.");
                }

                // Comprobar expiración absoluta.

                if (sesionAnterior != null &&
                    !sesionAnterior.EsSesionVigente(
                        DateTimeOffset.UtcNow))
                {
                    _sessionState.LimpiarSesion();

                    return CrearResultadoRenovacion(
                        EstadoRenovacionSesion.SesionInvalida,
                        "La sesión ha expirado.");
                }

                // Otra solicitud pudo haber renovado
                // el Access Token mientras esperábamos.

                if (sesionAnterior != null &&
                    _sessionState.TieneAccessTokenVigente &&
                    (
                        (
                            accessTokenObservado != null &&
                            sesionAnterior.AccessToken !=
                                accessTokenObservado
                        )
                        ||
                        (
                            sesionObservada == null &&
                            accessTokenObservado == null
                        )
                    ))
                {
                    return CrearResultadoRenovacion(
                        EstadoRenovacionSesion.Exitosa,
                        "La sesión ya fue renovada.");
                }

                // No repetir una renovación cuyo resultado
                // no pudo confirmarse.

                if (_coordinator.RenovacionIncierta)
                {
                    return CrearResultadoRenovacion(
                        EstadoRenovacionSesion.ErrorTemporal,
                        "No se pudo confirmar la renovación anterior. " +
                        "Inicie sesión nuevamente.");
                }

                var espera = _coordinator
                    .ObtenerSegundosDeEspera();

                if (espera.HasValue)
                {
                    return new ResultadoRenovacionSesion
                    {
                        Estado =
                            EstadoRenovacionSesion.LimiteSolicitudes,

                        StatusCode = 429,

                        Mensaje =
                            "La renovación está temporalmente suspendida.",

                        ReintentarEnSegundos = espera
                    };
                }

                var version = _sessionState.CambiarEstado(
                    sesionAnterior == null
                        ? EstadoSesionCliente.Restaurando
                        : EstadoSesionCliente.Renovando);

                try
                {
                    using var client =
                        CrearClienteAutenticacion();

                    // El navegador administra la cookie.
                    // No enviamos ningún token en el cuerpo.

                    using var respuesta =
                        await client.PostAsync(
                            RutaBase + "refresh-token",
                            null,
                            cancellationToken);

                    if (!_sessionState.EsVersionActual(version))
                    {
                        return CrearResultadoRenovacion(
                            EstadoRenovacionSesion.OperacionObsoleta,
                            "La sesión cambió durante la renovación.");
                    }

                    if (!respuesta.IsSuccessStatusCode)
                    {
                        var error =
                            await AuthHttpResponseReader
                                .LeerErrorAsync(
                                    respuesta,
                                    cancellationToken);

                        if (!_sessionState.EsVersionActual(version))
                        {
                            return CrearResultadoRenovacion(
                                EstadoRenovacionSesion.OperacionObsoleta,
                                "La sesión cambió durante la renovación.");
                        }

                        return ProcesarErrorRenovacion(error);
                    }

                    var resultado = await respuesta.Content
                        .ReadFromJsonAsync<
                            RespuestaApi<TokenResponseDto>>(
                                _jsonOptions,
                                cancellationToken);

                    if (!_sessionState.EsVersionActual(version))
                    {
                        return CrearResultadoRenovacion(
                            EstadoRenovacionSesion.OperacionObsoleta,
                            "La sesión cambió durante la renovación.");
                    }

                    if (resultado?.Data == null)
                    {
                        _coordinator.MarcarRenovacionIncierta();

                        _sessionState.CambiarEstado(
                            EstadoSesionCliente.ConexionNoDisponible);

                        return CrearResultadoRenovacion(
                            EstadoRenovacionSesion.RespuestaInvalida,
                            "No se recibió una sesión válida.");
                    }

                    // Comprobar identidad antes de instalar
                    // la sesión y notificar a Blazor.

                    if (!_sessionState.IntentarEstablecerSesion(
                            resultado.Data,
                            version,
                            sesionAnterior?.UsuarioId,
                            sesionAnterior?.SesionId))
                    {
                        if (_sessionState.EsVersionActual(version))
                        {
                            _coordinator.MarcarRenovacionIncierta();

                            _sessionState.LimpiarSesion(
                                EstadoSesionCliente.ConexionNoDisponible);
                        }

                        return CrearResultadoRenovacion(
                            EstadoRenovacionSesion.RespuestaInvalida,
                            "La sesión renovada no coincide " +
                            "con la identidad esperada.");
                    }

                    _coordinator.Restablecer();

                    return CrearResultadoRenovacion(
                        EstadoRenovacionSesion.Exitosa,
                        "Sesión renovada correctamente.",
                        200);
                }
                catch (HttpRequestException)
                {
                    return GestionarErrorTemporal(version);
                }
                catch (OperationCanceledException)
                {
                    var resultado =
                        GestionarErrorTemporal(version);

                    if (cancellationToken.IsCancellationRequested)
                        throw;

                    return resultado;
                }
                catch (JsonException)
                {
                    if (_sessionState.EsVersionActual(version))
                    {
                        _coordinator.MarcarRenovacionIncierta();

                        _sessionState.CambiarEstado(
                            EstadoSesionCliente.ConexionNoDisponible);
                    }

                    return CrearResultadoRenovacion(
                        EstadoRenovacionSesion.RespuestaInvalida,
                        "El servidor devolvió una respuesta inválida.");
                }
            }
            finally
            {
                _coordinator.Semaphore.Release();
            }
        }

        public async Task<ResultadoRenovacionSesion>
            RenovarSesionAsync(
                string? accessTokenObservado = null,
                CancellationToken cancellationToken = default)
        {
            var sesionObservada =
                _sessionState.Sesion;

            try
            {
                return await _browserCoordinator.EjecutarAsync(
                    async () =>
                    {
                        cancellationToken
                            .ThrowIfCancellationRequested();

                        // =====================================
                        // 1. COMPROBAR CAMBIO DE IDENTIDAD
                        // =====================================

                        if (!await _browserCoordinator
                            .ComprobarGeneracionAsync())
                        {
                            return CrearResultadoRenovacion(
                                EstadoRenovacionSesion
                                    .OperacionObsoleta,
                                "La identidad cambió en otra pestaña.");
                        }

                        var actual = _sessionState.Sesion;

                        if (sesionObservada != null &&
                            (
                                actual == null ||
                                actual.SesionId !=
                                    sesionObservada.SesionId ||
                                actual.UsuarioId !=
                                    sesionObservada.UsuarioId
                            ))
                        {
                            return CrearResultadoRenovacion(
                                EstadoRenovacionSesion
                                    .OperacionObsoleta,
                                "La sesión cambió mientras " +
                                "se esperaba la renovación.");
                        }

                        if (_sessionState.Estado ==
                                EstadoSesionCliente.NoAutenticada ||
                            _sessionState.Estado ==
                                EstadoSesionCliente.Cerrando ||
                            _sessionState.Estado ==
                                EstadoSesionCliente.RevocacionPendiente)
                        {
                            return CrearResultadoRenovacion(
                                EstadoRenovacionSesion
                                    .OperacionObsoleta,
                                "La sesión se encuentra cerrada.");
                        }

                        // =====================================
                        // 2. EVITAR RENOVACIONES REPETIDAS
                        // =====================================

                        if (actual != null &&
                            accessTokenObservado != null &&
                            actual.AccessToken !=
                                accessTokenObservado &&
                            _sessionState.TieneAccessTokenVigente)
                        {
                            return CrearResultadoRenovacion(
                                EstadoRenovacionSesion.Exitosa,
                                "La sesión ya fue renovada.");
                        }

                        // =====================================
                        // 3. COMPROBAR ESTADO PERSISTIDO
                        // =====================================

                        var estado = await _browserCoordinator
                            .ObtenerEstadoAsync();

                        if (estado.Pending)
                        {
                            _coordinator
                                .MarcarRenovacionIncierta();

                            _sessionState.CambiarEstado(
                                EstadoSesionCliente
                                    .ConexionNoDisponible);

                            return CrearResultadoRenovacion(
                                EstadoRenovacionSesion.ErrorTemporal,
                                "Existe una operación de autenticación " +
                                "sin confirmar. Inicie sesión nuevamente.");
                        }

                        var ahora = DateTimeOffset.UtcNow
                            .ToUnixTimeMilliseconds();

                        if (estado.RetryAfter > ahora)
                        {
                            var segundos = Math.Ceiling(
                                (estado.RetryAfter - ahora) /
                                1000.0);

                            return new ResultadoRenovacionSesion
                            {
                                Estado =
                                    EstadoRenovacionSesion
                                        .LimiteSolicitudes,

                                StatusCode = 429,

                                Mensaje =
                                    "La renovación está " +
                                    "temporalmente suspendida.",

                                ReintentarEnSegundos =
                                    (int)Math.Min(
                                        segundos,
                                        int.MaxValue)
                            };
                        }

                        // =====================================
                        // 4. MARCAR ROTACIÓN PENDIENTE
                        // =====================================

                        if (!await _browserCoordinator
                            .IniciarRenovacionAsync())
                        {
                            return CrearResultadoRenovacion(
                                EstadoRenovacionSesion
                                    .ConflictoConcurrencia,
                                "No se pudo iniciar la renovación.",
                                409);
                        }

                        // =====================================
                        // 5. EJECUTAR RENOVACIÓN EXISTENTE
                        // =====================================

                        var resultado =
                            await RenovarInternamenteAsync(
                                accessTokenObservado,
                                cancellationToken);

                        // =====================================
                        // 6. CONFIRMAR RESULTADO
                        // =====================================

                        switch (resultado.Estado)
                        {
                            case EstadoRenovacionSesion.Exitosa:

                            case EstadoRenovacionSesion.SesionInvalida:

                            case EstadoRenovacionSesion.OperacionObsoleta:

                                await _browserCoordinator
                                    .FinalizarRenovacionAsync();

                                break;

                            case EstadoRenovacionSesion.LimiteSolicitudes:

                                await _browserCoordinator
                                    .FinalizarRenovacionAsync(
                                        resultado.ReintentarEnSegundos
                                            ?? _apiSettings.DefaultRetryAfterSeconds);

                                break;

                            default:

                                // Mantener pendiente persistido.
                                //
                                // No conocemos con certeza si
                                // el servidor consumió la cookie.

                                _coordinator
                                    .MarcarRenovacionIncierta();

                                break;
                        }

                        return resultado;
                    });
            }
            catch (JSException)
            {
                _coordinator.MarcarRenovacionIncierta();

                _sessionState.CambiarEstado(
                    EstadoSesionCliente.ConexionNoDisponible);

                return CrearResultadoRenovacion(
                    EstadoRenovacionSesion.ErrorTemporal,
                    "No se pudo coordinar la renovación segura.");
            }
        }

        // =====================================================
        // 3. LOGOUT
        // =====================================================

        private async Task<ResultadoLogout>
            LogoutInternamenteAsync(
                CancellationToken cancellationToken)
        {
            await _coordinator.Semaphore
                .WaitAsync(cancellationToken);

            try
            {
                // Capturar JWT para la solicitud de logout
                // antes de eliminarlo del estado local.

                var accessToken =
                    _sessionState.ObtenerAccessToken();

                _sessionState.LimpiarSesion(
                    EstadoSesionCliente.Cerrando);

                var indicadorPersistido = false;

                try
                {
                    await _logoutPending.MarcarAsync();

                    indicadorPersistido = true;
                }
                catch (JSException)
                {
                    // Intentar igualmente revocar la sesión
                    // en el servidor.
                }

                using var client =
                    CrearClienteAutenticacion();

                using var peticion = new HttpRequestMessage(
                    HttpMethod.Post,
                    RutaBase + "logout");

                if (!string.IsNullOrWhiteSpace(accessToken))
                {
                    peticion.Headers.Authorization =
                        new AuthenticationHeaderValue(
                            "Bearer",
                            accessToken);
                }

                using var respuesta = await client.SendAsync(
                    peticion,
                    cancellationToken);

                if (respuesta.IsSuccessStatusCode)
                {
                    var resultado = await respuesta.Content
                        .ReadFromJsonAsync<RespuestaApi<bool>>(
                            _jsonOptions,
                            cancellationToken);

                    if (resultado?.Data == true)
                    {
                        _sessionState.LimpiarSesion();

                        _coordinator.Restablecer();

                        try
                        {
                            await _logoutPending.LimpiarAsync();
                        }
                        catch (JSException)
                        {
                            // El servidor confirmó el cierre.
                            // El indicador residual solo impedirá
                            // una restauración automática.
                        }

                        return new ResultadoLogout
                        {
                            CierreLocalCompletado = true,

                            RevocacionConfirmada = true,

                            StatusCode = (int)respuesta.StatusCode,

                            Mensaje =
                                "Sesión cerrada correctamente."
                        };
                    }

                    return LogoutPendiente(
                        "No se pudo confirmar el cierre de sesión.");
                }

                var error = await AuthHttpResponseReader
                    .LeerErrorAsync(
                        respuesta,
                        cancellationToken);

                return LogoutPendiente(
                    indicadorPersistido
                        ? error.Mensaje
                        : "No se confirmó el cierre remoto ni " +
                          "se pudo guardar el indicador de seguridad.",
                    error.StatusCode,
                    error.Codigo);
            }
            catch (HttpRequestException)
            {
                return LogoutPendiente(
                    "Se cerró el acceso local, pero no se pudo " +
                    "confirmar la revocación en el servidor.");
            }
            catch (OperationCanceledException)
            {
                return LogoutPendiente(
                    "No se pudo confirmar el cierre de sesión.");
            }
            catch (JsonException)
            {
                return LogoutPendiente(
                    "La confirmación del cierre de sesión no fue válida.");
            }
            finally
            {
                _coordinator.Semaphore.Release();
            }
        }

        public async Task<ResultadoLogout> LogoutAsync(
            CancellationToken cancellationToken = default)
        {
            DescartarMfaLocal();
            try
            {
                return await _browserCoordinator.EjecutarAsync(
                    async () =>
                    {
                        cancellationToken
                            .ThrowIfCancellationRequested();

                        if (!await _browserCoordinator
                            .ComprobarGeneracionAsync())
                        {
                            // Una pestaña antigua no debe cerrar
                            // la sesión de una identidad nueva.

                            return new ResultadoLogout
                            {
                                CierreLocalCompletado = true,

                                RevocacionConfirmada = false,

                                Mensaje =
                                    "La identidad cambió en otra pestaña. " +
                                    "El acceso local fue cerrado."
                            };
                        }

                        await _browserCoordinator
                            .IniciarCambioIdentidadAsync();

                        var resultado =
                            await LogoutInternamenteAsync(
                                cancellationToken);

                        if (resultado.RevocacionConfirmada)
                        {
                            await _browserCoordinator
                                .FinalizarCambioIdentidadAsync();
                        }

                        return resultado;
                    });
            }
            catch (JSException)
            {
                return LogoutPendiente(
                    "Se cerró el acceso local, pero no se pudo " +
                    "coordinar el cierre de sesión.");
            }
        }

        // =====================================================
        // 4. SOLICITAR RECUPERACIÓN
        // =====================================================

        public async Task<OperacionResultadoDto>
            SolicitarRecuperacionAsync(
                ForgotPasswordDto correoDto,
                CancellationToken cancellationToken = default)
        {
            return await EjecutarOperacionAsync(
                "solicitar-recuperacion",
                correoDto,
                "Si el correo está registrado y habilitado, " +
                "recibirá un código de recuperación.",
                cancellationToken);
        }

        // =====================================================
        // 5. VALIDAR OTP
        // =====================================================

        public async Task<ValidarOtpResultadoDto>
            ValidarOtpAsync(
                ValidarOtpDto codigoDto,
                CancellationToken cancellationToken = default)
        {
            try
            {
                using var client =
                    CrearClienteAutenticacion();

                using var respuesta =
                    await client.PostAsJsonAsync(
                        RutaBase + "validar-otp",
                        codigoDto,
                        cancellationToken);

                if (!respuesta.IsSuccessStatusCode)
                {
                    var error =
                        await AuthHttpResponseReader
                            .LeerErrorAsync(
                                respuesta,
                                cancellationToken);

                    return new ValidarOtpResultadoDto
                    {
                        Exitoso = false,

                        Mensaje = error.Mensaje
                    };
                }

                var resultado = await respuesta.Content
                    .ReadFromJsonAsync<
                        RespuestaApi<ValidarOtpResultadoDto>>(
                            _jsonOptions,
                            cancellationToken);

                if (resultado?.Data != null &&
                    resultado.Data.Exitoso &&
                    !string.IsNullOrWhiteSpace(
                        resultado.Data.ResetToken) &&
                    resultado.Data.ExpiraEnSegundos > 0)
                {
                    return resultado.Data;
                }

                return new ValidarOtpResultadoDto
                {
                    Exitoso = false,

                    Mensaje = "No se recibió una autorización " +
                              "de recuperación válida."
                };
            }
            catch (HttpRequestException)
            {
                return new ValidarOtpResultadoDto
                {
                    Mensaje = "No se pudo establecer comunicación " +
                              "con el servidor."
                };
            }
            catch (OperationCanceledException)
                when (!cancellationToken.IsCancellationRequested)
            {
                return new ValidarOtpResultadoDto
                {
                    Mensaje = "El servidor tardó demasiado en responder."
                };
            }
            catch (JsonException)
            {
                return new ValidarOtpResultadoDto
                {
                    Mensaje = "La respuesta del servidor no es válida."
                };
            }
        }

        // =====================================================
        // 6. RESTABLECER CONTRASEÑA
        // =====================================================

        public Task<OperacionResultadoDto>
            RestablecerPasswordAsync(
                ResetPasswordDto restablecerDto,
                CancellationToken cancellationToken = default)
        {
            return EjecutarOperacionAsync(
                "restablecer-password",
                restablecerDto,
                "Contraseña restablecida exitosamente.",
                cancellationToken);
        }

        // =====================================================
        // 7. OPERACIONES COMUNES
        // =====================================================

        private async Task<OperacionResultadoDto>
            EjecutarOperacionAsync<T>(
                string endpoint,
                T dto,
                string mensajeExito,
                CancellationToken cancellationToken)
        {
            try
            {
                using var client =
                    CrearClienteAutenticacion();

                using var respuesta =
                    await client.PostAsJsonAsync(
                        RutaBase + endpoint,
                        dto,
                        cancellationToken);

                if (respuesta.IsSuccessStatusCode)
                {
                    return OperacionResultadoDto.Exito(
                        mensajeExito);
                }

                var error =
                    await AuthHttpResponseReader.LeerErrorAsync(
                        respuesta,
                        cancellationToken);

                return OperacionResultadoDto.Fallo(
                    error.Mensaje);
            }
            catch (HttpRequestException)
            {
                return OperacionResultadoDto.Fallo(
                    "No se pudo establecer comunicación " +
                    "con el servidor.");
            }
            catch (OperationCanceledException)
                when (!cancellationToken.IsCancellationRequested)
            {
                return OperacionResultadoDto.Fallo(
                    "El servidor tardó demasiado en responder.");
            }
            catch (JsonException)
            {
                return OperacionResultadoDto.Fallo(
                    "La respuesta del servidor no es válida.");
            }
        }

        // =====================================================
        // 8. CLASIFICACIÓN DE ERRORES DE RENOVACIÓN
        // =====================================================

        private ResultadoRenovacionSesion
            ProcesarErrorRenovacion(
                ErrorAutenticacionHttp error)
        {
            EstadoRenovacionSesion estado;

            switch (error.StatusCode)
            {
                case 401:

                    _sessionState.LimpiarSesion();

                    _coordinator.Restablecer();

                    estado =
                        EstadoRenovacionSesion.SesionInvalida;

                    break;

                case 403:

                    _sessionState.CambiarEstado(
                        EstadoSesionCliente.ConexionNoDisponible);

                    _coordinator.MarcarRenovacionIncierta();

                    estado =
                        EstadoRenovacionSesion.AccesoDenegado;

                    break;

                case 409:

                    _sessionState.CambiarEstado(
                        EstadoSesionCliente.ConexionNoDisponible);

                    // No repetir automáticamente una rotación
                    // cuya situación puede ser desconocida.

                    _coordinator.MarcarRenovacionIncierta();

                    estado =
                        EstadoRenovacionSesion.ConflictoConcurrencia;

                    break;

                case 429:

                    _sessionState.CambiarEstado(
                        EstadoSesionCliente.ConexionNoDisponible);

                    _coordinator.SuspenderRenovacion(
                        TimeSpan.FromSeconds(
                            Math.Max(
                                1,
                                error.ReintentarEnSegundos ??
                                    _apiSettings.DefaultRetryAfterSeconds)));

                    estado =
                        EstadoRenovacionSesion.LimiteSolicitudes;

                    break;

                default:

                    _sessionState.CambiarEstado(
                        EstadoSesionCliente.ConexionNoDisponible);

                    _coordinator.MarcarRenovacionIncierta();

                    estado =
                        EstadoRenovacionSesion.ErrorTemporal;

                    break;
            }

            return new ResultadoRenovacionSesion
            {
                Estado = estado,

                StatusCode = error.StatusCode,

                Codigo = error.Codigo,

                Mensaje = error.Mensaje,

                ReintentarEnSegundos =
                    _coordinator.ObtenerSegundosDeEspera()
            };
        }

        private ResultadoRenovacionSesion
            GestionarErrorTemporal(long version)
        {
            if (!_sessionState.EsVersionActual(version))
            {
                return CrearResultadoRenovacion(
                    EstadoRenovacionSesion.OperacionObsoleta,
                    "La sesión cambió durante la operación.");
            }

            _coordinator.MarcarRenovacionIncierta();

            _sessionState.CambiarEstado(
                EstadoSesionCliente.ConexionNoDisponible);

            return CrearResultadoRenovacion(
                EstadoRenovacionSesion.ErrorTemporal,
                "No se pudo confirmar la renovación de la sesión.");
        }

        // =====================================================
        // 9. MÉTODOS AUXILIARES
        // =====================================================

        private HttpClient CrearClienteAutenticacion()
        {
            return _httpClientFactory.CreateClient(
                "AuthClient");
        }

        private static LoginResultadoDto LoginFallido(
            string mensaje)
        {
            return new LoginResultadoDto
            {
                Exitoso = false,

                Mensaje = mensaje
            };
        }

        private ResultadoLogout LogoutPendiente(
            string mensaje,
            int statusCode = 0,
            string codigo = "")
        {
            _sessionState.LimpiarSesion(
                EstadoSesionCliente.RevocacionPendiente);

            return new ResultadoLogout
            {
                CierreLocalCompletado = true,

                RevocacionConfirmada = false,

                StatusCode = statusCode,

                Codigo = codigo,

                Mensaje = mensaje
            };
        }

        private static ResultadoRenovacionSesion
            CrearResultadoRenovacion(
                EstadoRenovacionSesion estado,
                string mensaje,
                int statusCode = 0)
        {
            return new ResultadoRenovacionSesion
            {
                Estado = estado,

                Mensaje = mensaje,

                StatusCode = statusCode
            };
        }
    }
}