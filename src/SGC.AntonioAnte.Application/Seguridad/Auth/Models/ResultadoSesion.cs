using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Models
{
    public class ResultadoSesion
    {
        public Guid SesionId { get; init; }

        public Guid UsuarioId { get; init; }

        public string AccessToken { get; init; } = string.Empty;

        public string RefreshToken { get; init; } = string.Empty;

        public DateTime FechaExpiracionAccessToken { get; init; }

        public DateTime FechaExpiracionSesion { get; init; }

        public bool Recordarme { get; init; }

        public bool SesionAnteriorRevocada { get; init; }
    }
}
