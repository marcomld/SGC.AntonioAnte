using Microsoft.AspNetCore.Components.WebAssembly.Http;
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Client.Infrastructure.Http
{
    public sealed class AuthCookieHandler : DelegatingHandler
    {
        private readonly ApiEndpointSettings _settings;

        public AuthCookieHandler(
            ApiEndpointSettings settings)
        {
            _settings = settings;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (!_settings.EsDestinoPermitido(
                    request.RequestUri))
            {
                throw new InvalidOperationException(
                    "El destino HTTP no pertenece a la API autorizada.");
            }

            // Impedir redirecciones automáticas de solicitudes
            // que puedan contener credenciales.

            request.SetBrowserRequestOption(
                "redirect",
                "error");

            var ruta = request.RequestUri!
                .AbsolutePath.TrimEnd('/');

            var requiereCookie =
                request.Method == HttpMethod.Post &&
                (
                    string.Equals(
                        ruta,
                        "/api/v1/seguridad/auth/login",
                        StringComparison.OrdinalIgnoreCase)
                    ||
                    string.Equals(
                        ruta,
                        "/api/v1/seguridad/auth/refresh-token",
                        StringComparison.OrdinalIgnoreCase)
                    ||
                    string.Equals(
                        ruta,
                        "/api/v1/seguridad/auth/logout",
                        StringComparison.OrdinalIgnoreCase)
                );

            request.Headers.Remove("X-SGC-Auth");

            if (requiereCookie)
            {
                request.SetBrowserRequestCredentials(
                    BrowserRequestCredentials.Include);

                request.Headers.TryAddWithoutValidation(
                    "X-SGC-Auth",
                    "1");
            }
            else
            {
                request.SetBrowserRequestCredentials(
                    BrowserRequestCredentials.Omit);

                request.Headers.Authorization = null;
            }

            return base.SendAsync(
                request,
                cancellationToken);
        }
    }
}