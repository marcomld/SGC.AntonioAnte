using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth
{
    public class LoginResultadoDto
    {
        public bool Exitoso { get; set; }
        public bool MfaRequerido { get; set; }
        public bool RequiereEnrolamiento { get; set; }
        public DateTimeOffset? MfaExpiraUtc { get; set; }
        public MfaConfiguracionDto? ConfiguracionMfa { get; set; }

        public TokenResponseDto? Tokens { get; set; }
        public string[]? CodigosRecuperacion { get; set; }

        public int StatusCode { get; set; }

        public string Codigo { get; set; } = string.Empty;

        public string Mensaje { get; set; } = string.Empty;

        public bool CuentaBloqueada { get; set; }

        public int SegundosRestantes { get; set; }
    }
}
