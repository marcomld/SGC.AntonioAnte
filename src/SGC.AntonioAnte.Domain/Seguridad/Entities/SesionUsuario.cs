using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Domain.Seguridad.Entities
{
    public class SesionUsuario
    {
        // Identificación de la sesión.
        public Guid Id { get; set; } = Guid.NewGuid();

        // Usuario propietario de la sesión.
        public Guid UsuarioId { get; set; }

        public virtual Usuario Usuario { get; set; } = null!;

        // Hash SHA-256 del Refresh Token vigente.
        public string RefreshTokenHash { get; set; } = string.Empty;

        // Ciclo de vida de la sesión.
        public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;

        public DateTime FechaExpiracion { get; set; }

        public DateTime? FechaUltimaRenovacion { get; set; }

        // Revocación de la sesión.
        public DateTime? FechaRevocacion { get; set; }

        public string? MotivoRevocacion { get; set; }

        // Información del dispositivo y origen.
        public string DireccionIp { get; set; } = string.Empty;

        public string Navegador { get; set; } = string.Empty;

        // Persistencia seleccionada por el usuario.
        public bool Recordarme { get; set; }

        // Versión de seguridad del usuario al iniciar sesión.
        public string SecurityStamp { get; set; } = string.Empty;

        // Control de concurrencia optimista.
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        // Historial de Refresh Tokens consumidos.
        public virtual ICollection<RefreshTokenUtilizado>
            RefreshTokensUtilizados
        { get; set; }
                = new List<RefreshTokenUtilizado>();

        // Comprueba el estado temporal de la sesión.
        public bool EstaVigente(DateTime fechaActualUtc)
        {
            return FechaRevocacion == null &&
                   FechaExpiracion > fechaActualUtc;
        }

        // Revocación idempotente de la sesión.
        public void Revocar(
            string motivo,
            DateTime fechaActualUtc)
        {
            if (FechaRevocacion.HasValue)
                return;

            FechaRevocacion = fechaActualUtc;
            MotivoRevocacion = motivo;
        }
    }
}
