using System;
using System.Collections.Generic;
using System.Linq;
using P = SGC.AntonioAnte.Shared.Constants.Permissions;

namespace SGC.AntonioAnte.Shared.Constants
{
    // Única matriz reservada, utilizada en API y en operaciones transaccionales.
    public static class PermisosAdministrativos
    {
        public static IEnumerable<string> Obtener(bool esPrincipal, bool esOperativo)
        {
            if (esPrincipal || esOperativo)
                foreach (var permiso in Operativos) yield return permiso;
            if (esPrincipal)
                foreach (var permiso in Principales) yield return permiso;
        }

        public static bool Concede(bool esPrincipal, bool esOperativo, string permiso) =>
            Obtener(esPrincipal, esOperativo).Contains(permiso, StringComparer.Ordinal);

        // Matriz de funciones ya aprobada en las fases 12 y 13.2.
        private static readonly string[] Operativos =
        {
            P.Usuarios.Lectura, P.Usuarios.Creacion, P.Usuarios.Edicion,
            P.Usuarios.CambiarDepartamento, P.Usuarios.Activacion, P.Usuarios.Desactivacion,
            P.Usuarios.ReenviarActivacion, P.Usuarios.SolicitarVerificacion,
            P.Usuarios.ConsultarPermisos, P.Roles.Lectura, P.Roles.ConsultarPermisos,
            P.Departamentos.Lectura, P.Departamentos.Creacion, P.Departamentos.Edicion,
            P.Departamentos.Activacion, P.Departamentos.Desactivacion
        };

        private static readonly string[] Principales =
        {
            P.Usuarios.CambiarCorreo, P.Usuarios.RecuperacionAdministrativa,
            P.Usuarios.AsignarPermisos, P.Roles.Creacion, P.Roles.Edicion,
            P.Roles.Eliminacion, P.Roles.Asignacion, P.Roles.Desasignacion,
            P.Roles.AsignarPermisos, P.Auditoria.Lectura
        };
    }
}
