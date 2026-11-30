using Microsoft.AspNetCore.Components.WebAssembly.Http;
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Client.Infrastructure.Http
{
    public sealed class AuthCookieHandler : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var ruta = request.RequestUri?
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

            if (requiereCookie)
            {
                request.SetBrowserRequestCredentials(
                    BrowserRequestCredentials.Include);

                request.Headers.Remove("X-SGC-Auth");

                request.Headers.TryAddWithoutValidation(
                    "X-SGC-Auth",
                    "1");
            }
            else
            {
                request.SetBrowserRequestCredentials(
                    BrowserRequestCredentials.Omit);
            }

            return base.SendAsync(
                request,
                cancellationToken);
        }
    }
}