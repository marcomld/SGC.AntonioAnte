using System;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth
{
    public class TokenResponseDto
    {
        public string AccessToken { get; set; } =
            string.Empty;

        // Solo se entrega una vez en la respuesta de MFA; nunca en refresh.
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string[]? CodigosRecuperacion { get; set; }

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