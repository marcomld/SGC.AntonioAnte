using System;

namespace SGC.AntonioAnte.Client.Infrastructure.Http
{
    public sealed class ApiEndpointSettings
    {
        public Uri BaseAddress { get; }

        public ApiEndpointSettings(string baseAddress)
        {
            if (!Uri.TryCreate(
                    baseAddress,
                    UriKind.Absolute,
                    out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps ||
                !string.IsNullOrEmpty(uri.UserInfo))
            {
                throw new ArgumentException(
                    "La dirección de la API debe utilizar HTTPS.");
            }

            BaseAddress = uri;
        }

        public bool EsDestinoPermitido(Uri? destino)
        {
            if (destino == null ||
                !destino.IsAbsoluteUri ||
                !string.IsNullOrEmpty(destino.UserInfo))
            {
                return false;
            }

            return string.Equals(
                       destino.Scheme,
                       BaseAddress.Scheme,
                       StringComparison.OrdinalIgnoreCase)
                && string.Equals(
                       destino.IdnHost,
                       BaseAddress.IdnHost,
                       StringComparison.OrdinalIgnoreCase)
                && destino.Port == BaseAddress.Port;
        }
    }
}