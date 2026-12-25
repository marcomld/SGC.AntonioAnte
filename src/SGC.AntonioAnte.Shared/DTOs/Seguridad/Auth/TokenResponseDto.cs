using System;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth
{
    public class TokenResponseDto
    {
        public string AccessToken { get; set; } =
            string.Empty;

        public Guid SesionId { get; set; }

        public DateTime FechaExpiracionAccessToken
        {
            get;
            set;
        }

        public DateTime FechaExpiracionSesion
        {
            get;
            set;
        }

        public bool Recordarme { get; set; }

        public bool SesionAnteriorRevocada { get; set; }
    }
}