using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;

namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public static class JwtParser
    {
        private const int MaximaLongitudToken = 65536;

        // =============================================
        // 1. COMPATIBILIDAD TEMPORAL
        // =============================================

        public static IEnumerable<Claim> ParseClaimsFromJwt(
            string token)
        {
            return TryParse(
                token,
                out var claims,
                out _)
                    ? claims
                    : Array.Empty<Claim>();
        }

        // =============================================
        // 2. LECTURA SEGURA DEL TOKEN
        // =============================================

        public static bool TryParse(
            string? token,
            out IReadOnlyList<Claim> claims,
            out DateTimeOffset fechaExpiracion)
        {
            claims = Array.Empty<Claim>();

            fechaExpiracion = default;

            if (string.IsNullOrWhiteSpace(token) ||
                token.Length > MaximaLongitudToken)
            {
                return false;
            }

            var partes = token.Split('.');

            if (partes.Length != 3 ||
                partes.Any(string.IsNullOrWhiteSpace))
            {
                return false;
            }

            if (partes.Any(x =>
                !EsBase64UrlValido(x)))
            {
                return false;
            }

            try
            {
                // Comprobar estructura básica del header.

                var headerBytes =
                    DecodificarBase64Url(partes[0]);

                using var header =
                    JsonDocument.Parse(headerBytes);

                if (header.RootElement.ValueKind !=
                    JsonValueKind.Object)
                {
                    return false;
                }

                if (!header.RootElement.TryGetProperty(
                        "alg",
                        out var algoritmo) ||
                    algoritmo.ValueKind !=
                        JsonValueKind.String ||
                    algoritmo.GetString() != "HS256")
                {
                    return false;
                }

                // Decodificar payload.

                var payloadBytes =
                    DecodificarBase64Url(partes[1]);

                using var documento =
                    JsonDocument.Parse(payloadBytes);

                var payload = documento.RootElement;

                if (payload.ValueKind !=
                    JsonValueKind.Object)
                {
                    return false;
                }

                // Evitar propiedades JSON duplicadas.

                var propiedades = new HashSet<string>(
                    StringComparer.Ordinal);

                foreach (var propiedad in
                    payload.EnumerateObject())
                {
                    if (!propiedades.Add(propiedad.Name))
                    {
                        return false;
                    }
                }

                // Comprobar expiración.

                if (!TryLeerFechaUnix(
                        payload,
                        "exp",
                        out fechaExpiracion))
                {
                    return false;
                }

                var ahora = DateTimeOffset.UtcNow;

                if (fechaExpiracion <= ahora)
                {
                    return false;
                }

                // Comprobar not-before cuando exista.

                if (payload.TryGetProperty(
                        "nbf",
                        out _))
                {
                    if (!TryLeerFechaUnix(
                            payload,
                            "nbf",
                            out var fechaInicio) ||
                        fechaInicio > ahora)
                    {
                        return false;
                    }
                }

                // =====================================
                // 3. CONSTRUIR CLAIMS
                // =====================================

                var resultado = new List<Claim>();

                foreach (var propiedad in
                    payload.EnumerateObject())
                {
                    var tipo =
                        NormalizarTipoClaim(
                            propiedad.Name);

                    AgregarClaims(
                        resultado,
                        tipo,
                        propiedad.Value);
                }

                // Eliminar duplicados exactos.

                resultado = resultado
                    .DistinctBy(x => (x.Type, x.Value))
                    .ToList();

                // Comprobar que no existan identidades
                // o sesiones contradictorias.

                var identificadoresUsuario = resultado
                    .Where(x =>
                        x.Type ==
                        ClaimTypes.NameIdentifier)
                    .Select(x => x.Value)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();

                var identificadoresSesion = resultado
                    .Where(x => x.Type == "sid")
                    .Select(x => x.Value)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();

                if (identificadoresUsuario.Length != 1 ||
                    identificadoresSesion.Length != 1)
                {
                    return false;
                }

                if (!Guid.TryParse(
                        identificadoresUsuario[0],
                        out var usuarioId) ||
                    usuarioId == Guid.Empty)
                {
                    return false;
                }

                if (!Guid.TryParse(
                        identificadoresSesion[0],
                        out var sesionId) ||
                    sesionId == Guid.Empty)
                {
                    return false;
                }

                claims = resultado.AsReadOnly();

                return true;
            }
            catch (FormatException)
            {
                return false;
            }
            catch (JsonException)
            {
                return false;
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        // =============================================
        // 4. NORMALIZACIÓN DE CLAIMS
        // =============================================

        private static string NormalizarTipoClaim(
            string tipo)
        {
            return tipo switch
            {
                "sub" => ClaimTypes.NameIdentifier,

                "nameid" => ClaimTypes.NameIdentifier,

                "name" => ClaimTypes.Name,

                "unique_name" => ClaimTypes.Name,

                "role" => ClaimTypes.Role,

                "roles" => ClaimTypes.Role,

                "email" => ClaimTypes.Email,

                _ => tipo
            };
        }

        // =============================================
        // 5. CLAIMS INDIVIDUALES Y ARREGLOS
        // =============================================

        private static void AgregarClaims(
            List<Claim> claims,
            string tipo,
            JsonElement valor)
        {
            if (valor.ValueKind == JsonValueKind.Array)
            {
                foreach (var elemento in
                    valor.EnumerateArray())
                {
                    AgregarClaimIndividual(
                        claims,
                        tipo,
                        elemento);
                }

                return;
            }

            AgregarClaimIndividual(
                claims,
                tipo,
                valor);
        }

        private static void AgregarClaimIndividual(
            List<Claim> claims,
            string tipo,
            JsonElement valor)
        {
            switch (valor.ValueKind)
            {
                case JsonValueKind.String:

                    var texto = valor.GetString();

                    if (texto != null)
                    {
                        claims.Add(
                            new Claim(tipo, texto));
                    }

                    break;

                case JsonValueKind.Number:

                    claims.Add(
                        new Claim(
                            tipo,
                            valor.GetRawText()));

                    break;

                case JsonValueKind.True:

                    claims.Add(
                        new Claim(
                            tipo,
                            "true",
                            ClaimValueTypes.Boolean));

                    break;

                case JsonValueKind.False:

                    claims.Add(
                        new Claim(
                            tipo,
                            "false",
                            ClaimValueTypes.Boolean));

                    break;

                default:

                    // Ignorar valores nulos y objetos
                    // JSON que no necesitamos como claims.

                    break;
            }
        }

        // =============================================
        // 6. FECHAS UNIX
        // =============================================

        private static bool TryLeerFechaUnix(
            JsonElement payload,
            string propiedad,
            out DateTimeOffset fecha)
        {
            fecha = default;

            if (!payload.TryGetProperty(
                    propiedad,
                    out var elemento))
            {
                return false;
            }

            if (elemento.ValueKind !=
                    JsonValueKind.Number ||
                !elemento.TryGetInt64(
                    out var segundos))
            {
                return false;
            }

            fecha =
                DateTimeOffset.FromUnixTimeSeconds(
                    segundos);

            return true;
        }

        // =============================================
        // 7. VALIDACIÓN BASE64URL
        // =============================================

        private static bool EsBase64UrlValido(
            string valor)
        {
            return valor.Length > 0 &&
                valor.All(c =>
                    (c >= 'A' && c <= 'Z') ||
                    (c >= 'a' && c <= 'z') ||
                    (c >= '0' && c <= '9') ||
                    c == '-' ||
                    c == '_');
        }

        // =============================================
        // 8. DECODIFICACIÓN BASE64URL
        // =============================================

        private static byte[] DecodificarBase64Url(
            string valor)
        {
            var base64 = valor
                .Replace('-', '+')
                .Replace('_', '/');

            base64 = (base64.Length % 4) switch
            {
                0 => base64,

                2 => base64 + "==",

                3 => base64 + "=",

                _ => throw new FormatException(
                    "Contenido Base64Url inválido.")
            };

            return Convert.FromBase64String(base64);
        }
    }
}