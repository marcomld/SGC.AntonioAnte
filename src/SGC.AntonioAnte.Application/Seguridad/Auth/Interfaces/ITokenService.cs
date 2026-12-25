using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces
{
    public interface ITokenService
    {
        ResultadoAccessToken GenerarAccessToken(
            Usuario usuario,
            Guid sesionId,
            IEnumerable<string> roles,
            DateTime fechaExpiracionSesion);

        string GenerarRefreshToken();

        string CalcularHashRefreshToken(
            string refreshToken);

        bool CompararHashes(
            string hashEsperado,
            string hashRecibido);
    }
}
