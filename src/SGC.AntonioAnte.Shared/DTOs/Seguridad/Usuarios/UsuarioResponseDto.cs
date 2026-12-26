using System;
using System.Collections.Generic;
namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios
{
    public class UsuarioResponseDto
    {
        public Guid Id { get; set; }
        public string NombreUsuario { get; set; } = string.Empty;
        public string Identificacion { get; set; } = string.Empty;
        public string Nombres { get; set; } = string.Empty;
        public string Apellidos { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public Guid? DepartamentoId { get; set; }
        public string NombreDepartamento { get; set; } = string.Empty;
        public bool EstadoActivo { get; set; }
        public bool EmailConfirmed { get; set; }
        public bool TienePassword { get; set; }
        // Solo se informa en la consulta de detalle; nunca se expone la clave TOTP.
        public bool? MfaConfigurado { get; set; }
        public DateTime FechaCreacion { get; set; }
        public List<string> Roles { get; set; } = new();
    }
}
