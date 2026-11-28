using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Shared.Constants
{
    public static class AuthErrorCodes
    {
        public const string ValidacionFallida =
            "VALIDACION_FALLIDA";

        public const string CredencialesInvalidas =
            "CREDENCIALES_INVALIDAS";

        public const string CuentaInactiva =
            "CUENTA_INACTIVA";

        public const string CuentaBloqueada =
            "CUENTA_BLOQUEADA";

        public const string TokenInvalido =
            "TOKEN_INVALIDO";

        public const string RefreshTokenInvalido =
            "REFRESH_TOKEN_INVALIDO";

        public const string RefreshTokenReutilizado =
            "REFRESH_TOKEN_REUTILIZADO";

        public const string RenovacionConcurrente =
            "RENOVACION_CONCURRENTE";

        public const string SesionExpirada =
            "SESION_EXPIRADA";

        public const string SesionRevocada =
            "SESION_REVOCADA";

        public const string SesionNoEncontrada =
            "SESION_NO_ENCONTRADA";

        public const string LimiteSesiones =
            "LIMITE_SESIONES";

        public const string AccesoDenegado =
            "ACCESO_DENEGADO";

        public const string ConflictoConcurrencia =
            "CONFLICTO_CONCURRENCIA";

        public const string LimiteSolicitudes =
            "LIMITE_SOLICITUDES";

        public const string ErrorInterno =
            "ERROR_INTERNO";

        public const string ServicioNoDisponible =
            "SERVICIO_NO_DISPONIBLE";

        public const string PasswordActualIncorrecta =
            "PASSWORD_ACTUAL_INCORRECTA";

        public const string PasswordReutilizada =
            "PASSWORD_REUTILIZADA";

        public const string SolicitudNoConfiable =
            "SOLICITUD_NO_CONFIABLE";
    }
}
