using System;

namespace SGC.AntonioAnte.Client.Infrastructure.Http
{
    public sealed class ApiEndpointSettings
    {
        public const string SectionName = "ApiSettings";

        public Uri BaseAddress { get; }

        public int AuthTimeoutSeconds { get; }

        public int RequestTimeoutSeconds { get; }

        public int InitializationTimeoutSeconds { get; }

        public int RefreshMarginSeconds { get; }

        public int DefaultRetryAfterSeconds { get; }

        public ApiEndpointSettings(
            string baseAddress,
            int authTimeoutSeconds = 60,
            int requestTimeoutSeconds = 100,
            int initializationTimeoutSeconds = 15,
            int refreshMarginSeconds = 60,
            int defaultRetryAfterSeconds = 60)
        {
            if (!Uri.TryCreate(
                    baseAddress,
                    UriKind.Absolute,
                    out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps ||
                !string.IsNullOrEmpty(uri.UserInfo) ||
                !string.IsNullOrEmpty(uri.Query) ||
                !string.IsNullOrEmpty(uri.Fragment) ||
                uri.AbsolutePath != "/")
            {
                throw new ArgumentException(
                    "La dirección base de la API debe " +
                    "corresponder a un origen HTTPS válido.");
            }

            ValidarRango(
                authTimeoutSeconds,
                5,
                180,
                nameof(authTimeoutSeconds));

            ValidarRango(
                requestTimeoutSeconds,
                5,
                300,
                nameof(requestTimeoutSeconds));

            ValidarRango(
                initializationTimeoutSeconds,
                1,
                60,
                nameof(initializationTimeoutSeconds));

            ValidarRango(
                refreshMarginSeconds,
                5,
                120,
                nameof(refreshMarginSeconds));

            ValidarRango(
                defaultRetryAfterSeconds,
                1,
                600,
                nameof(defaultRetryAfterSeconds));

            BaseAddress = uri;

            AuthTimeoutSeconds = authTimeoutSeconds;

            RequestTimeoutSeconds = requestTimeoutSeconds;

            InitializationTimeoutSeconds =
                initializationTimeoutSeconds;

            RefreshMarginSeconds = refreshMarginSeconds;

            DefaultRetryAfterSeconds =
                defaultRetryAfterSeconds;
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

        private static void ValidarRango(
            int valor,
            int minimo,
            int maximo,
            string propiedad)
        {
            if (valor < minimo || valor > maximo)
            {
                throw new ArgumentOutOfRangeException(
                    propiedad,
                    $"El valor debe estar entre " +
                    $"{minimo} y {maximo}.");
            }
        }
    }
}