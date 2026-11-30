using Microsoft.AspNetCore.Components.WebAssembly.Http;
using SGC.AntonioAnte.Client.Infrastructure.Security;
using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Client.Infrastructure.Http
{
    public sealed class IdentityHandler : DelegatingHandler
    {
        private readonly AuthSessionState _sessionState;

        public IdentityHandler(
            AuthSessionState sessionState)
        {
            _sessionState = sessionState;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            // Los recursos protegidos utilizan Bearer.
            // No necesitan recibir la cookie de renovación.

            request.SetBrowserRequestCredentials(
                BrowserRequestCredentials.Omit);

            var token =
                _sessionState.ObtenerAccessToken();

            request.Headers.Authorization = null;

            if (!string.IsNullOrWhiteSpace(token))
            {
                request.Headers.Authorization =
                    new AuthenticationHeaderValue(
                        "Bearer",
                        token);
            }

            return base.SendAsync(
                request,
                cancellationToken);
        }
    }
}