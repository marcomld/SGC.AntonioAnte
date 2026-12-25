using System;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Models
{
    public class ResultadoSolicitudOtp
    {
        public Guid UsuarioId { get; init; }

        public string Email { get; init; } = string.Empty;

        public string NombreCompleto { get; init; } = string.Empty;

        public string CodigoOtp { get; init; } = string.Empty;

        public string CodigoOtpProtegido { get; init; } = string.Empty;

        public string SecurityStamp { get; init; } = string.Empty;

        public DateTime FechaExpiracion { get; init; }
    }
}