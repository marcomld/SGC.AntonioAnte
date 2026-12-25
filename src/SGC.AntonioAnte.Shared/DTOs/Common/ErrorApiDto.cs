using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Shared.DTOs.Common
{
    public class ErrorApiDto
    {
        public int Status { get; set; }

        public string Codigo { get; set; } = string.Empty;

        public string Mensaje { get; set; } = string.Empty;

        public string? TraceId { get; set; }

        [JsonIgnore(
            Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? CuentaBloqueada { get; set; }

        [JsonIgnore(
            Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? SegundosRestantes { get; set; }

        [JsonIgnore(
            Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IDictionary<string, string[]>? Errores { get; set; }
    }
}
