using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Departamentos;

public class CambiarEstadoDepartamentoDto
{
    [JsonRequired, Required(ErrorMessage = "Debe indicar el estado solicitado.")]
    public bool? EstadoActivo { get; set; }

    [JsonRequired, Required, StringLength(64, MinimumLength = 64)]
    public string Version { get; set; } = string.Empty;
}
