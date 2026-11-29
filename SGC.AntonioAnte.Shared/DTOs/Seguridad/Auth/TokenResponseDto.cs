using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth
{
    public class TokenResponseDto
    {
        public string AccessToken { get; set; } = string.Empty;

        public Guid SesionId { get; set; }

        public DateTime FechaExpiracionAccessToken { get; set; }

        public DateTime FechaExpiracionSesion { get; set; }

        public bool Recordarme { get; set; }

        public bool SesionAnteriorRevocada { get; set; }

        // Compatibilidad temporal con el cliente anterior.
        // Nunca se enviará ni recibirá mediante JSON.
        [JsonIgnore]
        public string RefreshToken { get; set; } = string.Empty;
    }
}
