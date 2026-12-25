using System.Collections.Generic;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles
{
    public class PermissionDto
    {
        public string VersionMatriz { get; set; } = string.Empty;

        public string Modulo { get; set; } = string.Empty;
        public string TipoClaim { get; set; } = string.Empty;
        public string ValorClaim { get; set; } = string.Empty;
        public string Accion { get; set; } = string.Empty;
        public string Descripcion { get; set; } = string.Empty;
        public bool EstaActivo { get; set; }
        public bool EsHeredadoDeRol { get; set; }
        public string? NombreRolOrigen { get; set; }
        public bool EsDirecto { get; set; }
        // Configuración reconocida y autorización efectiva son conceptos distintos.
        public bool EsEfectivo { get; set; }
        // Claim del catálogo persistido pero ignorado por la política.
        public bool TieneConcesionNoAplicada { get; set; }
        public List<string> RolesOrigen { get; set; } = new();
    }
}
