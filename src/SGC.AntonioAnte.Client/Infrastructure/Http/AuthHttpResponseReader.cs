using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Client.Infrastructure.Http
{
    internal static class AuthHttpResponseReader
    {
        public static async Task<ErrorAutenticacionHttp>
            LeerErrorAsync(
                HttpResponseMessage respuesta,
                CancellationToken cancellationToken)
        {
            var status = (int)respuesta.StatusCode;

            var codigo = string.Empty;

            var mensaje = ObtenerMensajePredeterminado(status);

            var segundosRestantes = 0;

            int? reintentarEnSegundos = null;

            var retryAfter = respuesta.Headers.RetryAfter;

            if (retryAfter?.Delta != null)
            {
                reintentarEnSegundos = NormalizarSegundos(
                    retryAfter.Delta.Value.TotalSeconds);
            }
            else if (retryAfter?.Date != null)
            {
                reintentarEnSegundos = NormalizarSegundos(
                    (retryAfter.Date.Value -
                        DateTimeOffset.UtcNow).TotalSeconds);
            }

            try
            {
                using var stream =
                    await respuesta.Content.ReadAsStreamAsync(
                        cancellationToken);

                using var documento =
                    await JsonDocument.ParseAsync(
                        stream,
                        cancellationToken: cancellationToken);

                var root = documento.RootElement;

                if (TryGetProp(
                        root,
                        "codigo",
                        out var codigoJson) &&
                    codigoJson.ValueKind ==
                        JsonValueKind.String)
                {
                    codigo = codigoJson.GetString()
                        ?? string.Empty;
                }

                // Nunca mostrar detalles internos
                // de errores del servidor.

                if (status >= 400 && status < 500)
                {
                    if (TryGetProp(
                            root,
                            "mensaje",
                            out var mensajeJson) &&
                        mensajeJson.ValueKind ==
                            JsonValueKind.String)
                    {
                        var texto = mensajeJson.GetString();

                        if (!string.IsNullOrWhiteSpace(texto) &&
                            texto.Length <= 500)
                        {
                            mensaje = texto;
                        }
                    }
                }

                if (TryGetProp(
                        root,
                        "segundosRestantes",
                        out var segundosJson) &&
                    segundosJson.ValueKind ==
                        JsonValueKind.Number &&
                    segundosJson.TryGetInt32(
                        out var segundos))
                {
                    segundosRestantes =
                        Math.Max(0, segundos);
                }
            }
            catch (JsonException)
            {
                // Conservar mensaje predeterminado.
                // No devolver contenido HTML ni texto crudo.
            }

            return new ErrorAutenticacionHttp
            {
                StatusCode = status,

                Codigo = codigo,

                Mensaje = mensaje,

                SegundosRestantes = segundosRestantes,

                ReintentarEnSegundos =
                    reintentarEnSegundos
            };
        }

        private static bool TryGetProp(
            JsonElement elemento,
            string nombre,
            out JsonElement valor)
        {
            if (elemento.ValueKind ==
                JsonValueKind.Object)
            {
                foreach (var propiedad in
                    elemento.EnumerateObject())
                {
                    if (string.Equals(
                            propiedad.Name,
                            nombre,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        valor = propiedad.Value;

                        return true;
                    }
                }
            }

            valor = default;

            return false;
        }

        private static int NormalizarSegundos(
            double segundos)
        {
            return (int)Math.Clamp(
                Math.Ceiling(segundos),
                0,
                int.MaxValue);
        }

        private static string
            ObtenerMensajePredeterminado(int status)
        {
            return status switch
            {
                400 => "La solicitud no es válida.",

                401 => "Las credenciales no son válidas.",

                403 => "No posee autorización para esta operación.",

                409 => "Existe una operación concurrente. " +
                       "Intente nuevamente.",

                423 => "La cuenta se encuentra bloqueada temporalmente.",

                429 => "Se alcanzó el límite de solicitudes. " +
                       "Intente más tarde.",

                >= 500 => "El servicio no se encuentra " +
                          "disponible temporalmente.",

                _ => "No se pudo completar la solicitud."
            };
        }
    }
}