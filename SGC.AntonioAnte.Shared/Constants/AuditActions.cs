using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Shared.Constants
{
    public static class AuditActions
    {
        // =====================================================
        // MÓDULO 1: SEGURIDAD
        // =====================================================

        // Autenticación.
        public const string LoginExitoso = "LOGIN_EXITOSO";

        public const string LoginFallido = "LOGIN_FALLIDO";

        public const string Logout = "LOGOUT";

        public const string CuentaBloqueada =
            "CUENTA_BLOQUEADA";

        public const string CuentaBloqueadaConsulta =
            "CUENTA_BLOQUEADA_CONSULTA";

        public const string CuentaInactiva =
            "CUENTA_INACTIVA";

        // Gestión de sesiones.
        public const string SesionCreada =
            "SESION_CREADA";

        public const string SesionRevocada =
            "SESION_REVOCADA";

        public const string SesionesRevocadas =
            "SESIONES_REVOCADAS";

        public const string SesionRevocadaPorLimite =
            "SESION_REVOCADA_POR_LIMITE";

        public const string RefreshRechazado =
            "REFRESH_RECHAZADO";

        public const string RefreshTokenReutilizado =
            "REFRESH_TOKEN_REUTILIZADO";

        // Recuperación y gestión de contraseñas.
        public const string SolicitarRecuperacionPassword =
            "SOLICITAR_RECUPERACION_PASSWORD";

        public const string ValidarOtpRecuperacion =
            "VALIDAR_OTP_RECUPERACION";

        public const string RestablecerPassword =
            "RESTABLECER_PASSWORD";

        public const string CambiarPassword =
            "CAMBIAR_PASSWORD";

        public const string CambioPasswordFallido =
            "CAMBIO_PASSWORD_FALLIDO";

        public const string RestablecerPasswordAdmin =
            "RESTABLECER_PASSWORD_ADMIN";

        public const string InvalidarRecuperacionPassword =
            "INVALIDAR_RECUPERACION_PASSWORD";

        // Gestión de usuarios.
        public const string CrearUsuario =
            "CREAR_USUARIO";

        public const string ActualizarUsuario =
            "ACTUALIZAR_USUARIO";

        public const string ActivarUsuario =
            "ACTIVAR_USUARIO";

        public const string DesactivarUsuario =
            "DESACTIVAR_USUARIO";

        // Gestión de roles y permisos.
        public const string CrearRol =
            "CREAR_ROL";

        public const string EliminarRol =
            "ELIMINAR_ROL";

        public const string AsignarRolUsuario =
            "ASIGNAR_ROL_USUARIO";

        public const string DesasignarRolUsuario =
            "DESASIGNAR_ROL_USUARIO";

        public const string AsignarPermisosRol =
            "ASIGNAR_PERMISOS_ROL";

        public const string AsignarClaimsUsuario =
            "ASIGNAR_CLAIMS_USUARIO";

        // Catálogo de departamentos.
        public const string CrearDepartamento =
            "CREAR_DEPARTAMENTO";

        public const string ActualizarDepartamento =
            "ACTUALIZAR_DEPARTAMENTO";

        public const string ActivarDepartamento =
            "ACTIVAR_DEPARTAMENTO";

        public const string DesactivarDepartamento =
            "DESACTIVAR_DEPARTAMENTO";

        public const string EliminarDepartamento =
            "ELIMINAR_DEPARTAMENTO";

        // =====================================================
        // MÓDULO 2: CATASTRO Y FICHA PREDIAL
        // =====================================================

        public const string RegistrarPredio =
            "REGISTRAR_PREDIO";

        public const string ActualizarPredio =
            "ACTUALIZAR_PREDIO";

        public const string ActualizarFichaCatastral =
            "ACTUALIZAR_FICHA_CATASTRAL";

        public const string EliminarPredio =
            "ELIMINAR_PREDIO";

        public const string ActualizarRol =
            "ACTUALIZAR_ROL";

        public const string ActualizarPermisosRol =
            "ACTUALIZAR_PERMISOS_ROL";

        public const string ActualizarPermisosDirectosUsuario =
            "ACTUALIZAR_PERMISOS_DIRECTOS_USUARIO";

        public const string AsignarPermisoUsuario =
            "ASIGNAR_PERMISO_USUARIO";

        public const string OtpIntentosAgotados =
            "OTP_INTENTOS_AGOTADOS";

        public const string OtpCorreoEnviado =
            "OTP_CORREO_ENVIADO";

        public const string OtpEnvioFallido =
            "OTP_ENVIO_FALLIDO";
        public const string MantenimientoSeguridad =
            "MANTENIMIENTO_SEGURIDAD";

        public const string EliminarCredencialesLegacy =
            "ELIMINAR_CREDENCIALES_LEGACY";
    }
}
