using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Models
{
    public record ResultadoAccessToken(
        string Token,
        DateTime FechaExpiracion
    );
}
