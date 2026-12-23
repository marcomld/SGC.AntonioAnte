using System;
using System.Collections.Generic;
using System.Linq;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles;

namespace SGC.AntonioAnte.Shared.Constants
{
    public static class Permissions
    {
        public const string ClaimType = "Permiso";

        public static class Usuarios
        {
            public const string Lectura = "Usuarios.Lectura";
            public const string Creacion = "Usuarios.Creacion";
            public const string Edicion = "Usuarios.Edicion";
            public const string CambiarDepartamento = "Usuarios.CambiarDepartamento";
            public const string CambiarCorreo = "Usuarios.CambiarCorreo";
            public const string Activacion = "Usuarios.Activacion";
            public const string Eliminacion = "Usuarios.Eliminacion";
            public const string ReenviarActivacion = "Usuarios.ReenviarActivacion";
            public const string SolicitarVerificacion = "Usuarios.SolicitarVerificacion";
            public const string RecuperacionAdministrativa = "Usuarios.RecuperacionAdministrativa";
            public const string ConsultarPermisos = "Usuarios.ConsultarPermisos";
            public const string AsignarPermisos = "Usuarios.AsignarPermisos";
            public const string Desactivacion = Eliminacion; // Clave persistida de la fase 12.
        }

        public static class Roles
        {
            public const string Lectura = "Roles.Lectura";
            public const string Creacion = "Roles.Creacion";
            public const string Edicion = "Roles.Edicion";
            public const string Eliminacion = "Roles.Eliminacion";
            public const string Asignacion = "Roles.Asignacion";
            public const string Desasignacion = "Roles.Desasignacion";
            public const string ConsultarPermisos = "Roles.ConsultarPermisos";
            public const string AsignarPermisos = "Roles.AsignarPermisos";
        }

        public static class Departamentos
        {
            public const string Lectura = "Departamentos.Lectura";
            public const string Creacion = "Departamentos.Creacion";
            public const string Edicion = "Departamentos.Edicion";
            public const string Activacion = "Departamentos.Activacion";
            public const string Eliminacion = "Departamentos.Eliminacion";
            public const string Desactivacion = Eliminacion; // Clave persistida de la fase 12.
        }

        public static class Auditoria
        {
            public const string Lectura = "Auditoria.Lectura";
            // Compatibilidad de código. Excluidos del catálogo y de las nuevas concesiones.
            public const string Creacion = "Auditoria.Creacion";
            public const string Edicion = "Auditoria.Edicion";
            public const string Eliminacion = "Auditoria.Eliminacion";
        }

        public static class Catastro
        {
            public const string Lectura = "Catastro.Lectura";
            public const string Creacion = "Catastro.Creacion";
            public const string Edicion = "Catastro.Edicion";
            public const string Eliminacion = "Catastro.Eliminacion";
        }

        public static class VisorGIS
        {
            public const string Lectura = "VisorGIS.Lectura";
            public const string Creacion = "VisorGIS.Creacion";
            public const string Edicion = "VisorGIS.Edicion";
            public const string Eliminacion = "VisorGIS.Eliminacion";
        }

        public static class Avaluos
        {
            public const string Lectura = "Avaluos.Lectura";
            public const string Calculo = "Avaluos.Calculo";
            public const string ConsultarParametros = "Avaluos.ConsultarParametros";
            public const string EditarParametros = "Avaluos.EditarParametros";
        }

        private static readonly (string Modulo, string Valor, string Accion, string Descripcion)[] Definiciones =
        {
            ("Usuarios", Usuarios.Lectura, "Consultar", "Consultar la nómina y el detalle de funcionarios."),
            ("Usuarios", Usuarios.Creacion, "Registrar", "Registrar un funcionario con su rol inicial."),
            ("Usuarios", Usuarios.Edicion, "Editar", "Actualizar nombres y apellidos."),
            ("Usuarios", Usuarios.CambiarDepartamento, "Cambiar departamento", "Trasladar a un funcionario a otra dependencia."),
            ("Usuarios", Usuarios.CambiarCorreo, "Cambiar correo", "Modificar el buzón institucional y reiniciar la verificación."),
            ("Usuarios", Usuarios.Activacion, "Habilitar", "Restaurar el acceso administrativo."),
            ("Usuarios", Usuarios.Eliminacion, "Desactivar", "Deshabilitar el acceso y revocar sesiones."),
            ("Usuarios", Usuarios.ReenviarActivacion, "Reenviar activación", "Solicitar el código de primer acceso."),
            ("Usuarios", Usuarios.SolicitarVerificacion, "Solicitar verificación", "Enviar un código para que el titular verifique el correo."),
            ("Usuarios", Usuarios.RecuperacionAdministrativa, "Recuperar acceso", "Solicitar recuperación para una cuenta con correo verificado."),
            ("Usuarios", Usuarios.ConsultarPermisos, "Consultar permisos", "Consultar permisos directos y heredados."),
            ("Usuarios", Usuarios.AsignarPermisos, "Gestionar permisos directos", "Conceder o retirar excepciones individuales."),
            ("Roles", Roles.Lectura, "Consultar", "Ver el catálogo de perfiles."),
            ("Roles", Roles.Creacion, "Crear", "Registrar un rol personalizado."),
            ("Roles", Roles.Edicion, "Editar", "Actualizar el nombre o la descripción de un rol."),
            ("Roles", Roles.Eliminacion, "Eliminar", "Eliminar un rol personalizado sin integrantes."),
            ("Roles", Roles.Asignacion, "Asignar", "Vincular un rol a un funcionario."),
            ("Roles", Roles.Desasignacion, "Desasignar", "Retirar un rol de un funcionario."),
            ("Roles", Roles.ConsultarPermisos, "Consultar permisos", "Consultar la matriz de un rol."),
            ("Roles", Roles.AsignarPermisos, "Gestionar permisos", "Modificar las concesiones de un rol."),
            ("Departamentos", Departamentos.Lectura, "Consultar", "Consultar dependencias municipales."),
            ("Departamentos", Departamentos.Creacion, "Crear", "Registrar una dependencia."),
            ("Departamentos", Departamentos.Edicion, "Editar", "Modificar una dependencia."),
            ("Departamentos", Departamentos.Activacion, "Habilitar", "Reactivar una dependencia."),
            ("Departamentos", Departamentos.Eliminacion, "Desactivar", "Desactivar una dependencia."),
            ("Auditoría", Auditoria.Lectura, "Consultar", "Consultar la bitácora de eventos."),
            ("Catastro", Catastro.Lectura, "Consultar", "Ver fichas e informes catastrales."),
            ("Catastro", Catastro.Creacion, "Crear", "Registrar predios."),
            ("Catastro", Catastro.Edicion, "Editar", "Actualizar datos del predio."),
            ("Catastro", Catastro.Eliminacion, "Anular", "Dar de baja fichas catastrales."),
            ("Visor GIS", VisorGIS.Lectura, "Consultar", "Navegar por el mapa del cantón."),
            ("Visor GIS", VisorGIS.Creacion, "Crear", "Trazar capas y polígonos."),
            ("Visor GIS", VisorGIS.Edicion, "Editar", "Editar geometrías de predios."),
            ("Visor GIS", VisorGIS.Eliminacion, "Eliminar", "Retirar capas cartográficas."),
            ("Avalúos", Avaluos.Lectura, "Consultar", "Consultar avalúos."),
            ("Avalúos", Avaluos.Calculo, "Calcular", "Ejecutar el cálculo de un avalúo."),
            ("Avalúos", Avaluos.ConsultarParametros, "Consultar parámetros", "Ver parámetros económicos."),
            ("Avalúos", Avaluos.EditarParametros, "Editar parámetros", "Modificar parámetros económicos."),
        };

        private static readonly HashSet<string> Valores =
            Definiciones.Select(x => x.Valor).ToHashSet(StringComparer.Ordinal);

        static Permissions()
        {
            if (Valores.Count != Definiciones.Length)
                throw new InvalidOperationException("Existen permisos duplicados en el catálogo.");
        }

        public static bool EsValido(string? tipo, string? valor) =>
            tipo == ClaimType && valor != null && Valores.Contains(valor);

        public static List<PermissionDto> ObtenerCatalogoMaestro() =>
            Definiciones.Select(x => new PermissionDto
            {
                Modulo = x.Modulo, TipoClaim = ClaimType, ValorClaim = x.Valor,
                Accion = x.Accion, Descripcion = x.Descripcion
            }).ToList();
    }
}
