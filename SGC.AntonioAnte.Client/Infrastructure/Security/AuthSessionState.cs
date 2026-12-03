using SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;
using System;
using System.Linq;
using System.Security.Claims;

namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public sealed class AuthSessionState
    {
        private AuthSessionSnapshot? _sesion;

        private EstadoSesionCliente _estado =
            EstadoSesionCliente.NoInicializada;

        private long _version;

        // =============================================
        // 1. ESTADO ACTUAL
        // =============================================

        public AuthSessionSnapshot? Sesion => _sesion;

        public EstadoSesionCliente Estado => _estado;

        public long Version => _version;

        public event Action? EstadoCambiado;

        public bool TieneSesion =>
            _sesion != null;

        public bool TieneAccessTokenVigente =>
            _sesion?.EsAccessTokenVigente(
                DateTimeOffset.UtcNow) == true;

        // =============================================
        // 2. TRANSICIONES DE ESTADO
        // =============================================

        public long CambiarEstado(
            EstadoSesionCliente nuevoEstado)
        {
            _estado = nuevoEstado;

            _version++;

            NotificarCambio();

            return _version;
        }

        // =============================================
        // 3. INSTALAR SESIÓN
        // =============================================

        public bool IntentarEstablecerSesion(
            TokenResponseDto tokens,
            long? versionEsperada = null,
            Guid? usuarioEsperado = null,
            Guid? sesionEsperada = null)
        {
            // Rechazar respuestas pertenecientes
            // a una operación anterior.

            if (versionEsperada.HasValue &&
                versionEsperada.Value != _version)
            {
                return false;
            }

            if (tokens == null ||
                string.IsNullOrWhiteSpace(
                    tokens.AccessToken) ||
                tokens.SesionId == Guid.Empty)
            {
                return false;
            }

            // Lectura exclusivamente estructural.
            // La firma criptográfica corresponde a la API.

            if (!JwtParser.TryParse(
                    tokens.AccessToken,
                    out var claims,
                    out var expiracionJwt))
            {
                return false;
            }

            // Comprobar identificador del funcionario.

            var usuarioClaim = claims.FirstOrDefault(
                x => x.Type == ClaimTypes.NameIdentifier);

            if (!Guid.TryParse(
                    usuarioClaim?.Value,
                    out var usuarioId) ||
                usuarioId == Guid.Empty)
            {
                return false;
            }

            // Comprobar identificador de sesión.

            var sesionClaim = claims.FirstOrDefault(
                x => x.Type == "sid");

            if (!Guid.TryParse(
                    sesionClaim?.Value,
                    out var sesionIdJwt) ||
                sesionIdJwt != tokens.SesionId)
            {
                return false;
            }

            if (usuarioEsperado.HasValue &&
                usuarioEsperado.Value != usuarioId)
            {
                return false;
            }

            if (sesionEsperada.HasValue &&
                sesionEsperada.Value != sesionIdJwt)
            {
                return false;
            }

            // Normalizar fechas devueltas por la API.

            var expiracionAccessToken =
                NormalizarFechaUtc(
                    tokens.FechaExpiracionAccessToken);

            var expiracionSesion =
                NormalizarFechaUtc(
                    tokens.FechaExpiracionSesion);

            var ahora = DateTimeOffset.UtcNow;

            // Utilizar la expiración más restrictiva
            // entre la respuesta HTTP y el JWT.

            var expiracionEfectiva =
                expiracionJwt < expiracionAccessToken
                    ? expiracionJwt
                    : expiracionAccessToken;

            if (expiracionEfectiva <= ahora ||
                expiracionSesion <= ahora ||
                expiracionEfectiva > expiracionSesion)
            {
                return false;
            }

            _sesion = new AuthSessionSnapshot(
                tokens.AccessToken,
                tokens.SesionId,
                usuarioId,
                expiracionEfectiva,
                expiracionSesion,
                tokens.Recordarme);

            _estado =
                EstadoSesionCliente.Autenticada;

            _version++;

            NotificarCambio();

            return true;
        }

        // =============================================
        // 4. OBTENER ACCESS TOKEN UTILIZABLE
        // =============================================

        public string? ObtenerAccessToken()
        {
            if (_estado !=
                    EstadoSesionCliente.Autenticada &&
                _estado !=
                    EstadoSesionCliente.Renovando &&
                _estado !=
                    EstadoSesionCliente.ConexionNoDisponible)
            {
                return null;
            }

            if (_sesion == null ||
                !_sesion.EsAccessTokenVigente(
                    DateTimeOffset.UtcNow))
            {
                return null;
            }

            return _sesion.AccessToken;
        }

        // =============================================
        // 5. COMPROBAR NECESIDAD DE RENOVACIÓN
        // =============================================

        public bool RequiereRenovacion(
            TimeSpan margen)
        {
            return _sesion?.RequiereRenovacion(
                DateTimeOffset.UtcNow,
                margen) == true;
        }

        // =============================================
        // 6. LIMPIAR SESIÓN LOCAL
        // =============================================

        public void LimpiarSesion(
            EstadoSesionCliente estadoFinal =
                EstadoSesionCliente.NoAutenticada)
        {
            _sesion = null;

            _estado = estadoFinal;

            _version++;

            NotificarCambio();
        }

        // =============================================
        // 7. COMPROBAR VERSIÓN
        // =============================================

        public bool EsVersionActual(long version)
        {
            return _version == version;
        }

        // =============================================
        // 8. NORMALIZACIÓN UTC
        // =============================================

        private static DateTimeOffset NormalizarFechaUtc(
            DateTime fecha)
        {
            var utc = fecha.Kind switch
            {
                DateTimeKind.Utc => fecha,

                DateTimeKind.Local =>
                    fecha.ToUniversalTime(),

                _ => DateTime.SpecifyKind(
                    fecha,
                    DateTimeKind.Utc)
            };

            return new DateTimeOffset(utc);
        }

        // =============================================
        // 9. NOTIFICACIONES
        // =============================================

        private void NotificarCambio()
        {
            EstadoCambiado?.Invoke();
        }
    }
}