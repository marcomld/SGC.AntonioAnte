using System.Collections.Generic;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles
{
    public class PermissionDto
    {
        public string Modulo { get; set; } = string.Empty;
        public string TipoClaim { get; set; } = string.Empty;
        public string ValorClaim { get; set; } = string.Empty;
        public string Accion { get; set; } = string.Empty;
        public string Descripcion { get; set; } = string.Empty;
        public bool EstaActivo { get; set; }
        public bool EsHeredadoDeRol { get; set; }
        public string? NombreRolOrigen { get; set; }
        public bool EsDirecto { get; set; }
        public List<string> RolesOrigen { get; set; } = new();
    }
}
