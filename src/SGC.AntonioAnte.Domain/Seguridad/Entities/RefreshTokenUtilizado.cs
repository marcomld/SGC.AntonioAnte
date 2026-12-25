using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Domain.Seguridad.Entities
{
    public class RefreshTokenUtilizado
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        // Sesión a la que pertenecía el Refresh Token.
        public Guid SesionId { get; set; }

        public virtual SesionUsuario Sesion { get; set; } = null!;

        // Hash del Refresh Token que ya fue consumido.
        public string TokenHash { get; set; } = string.Empty;

        // Momento en que el token fue utilizado.
        public DateTime FechaUtilizacion { get; set; } = DateTime.UtcNow;

        // Fecha hasta la que debe conservarse el historial.
        public DateTime FechaExpiracion { get; set; }
    }
}
