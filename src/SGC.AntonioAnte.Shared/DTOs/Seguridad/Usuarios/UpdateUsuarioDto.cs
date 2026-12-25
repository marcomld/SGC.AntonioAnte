using System;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios
{
    // Rechaza también clientes antiguos que intenten incluir Email en la edición.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public class UpdateUsuarioDto
    {
        [Required(ErrorMessage = "Los nombres son obligatorios.")]
        [StringLength(150, ErrorMessage = "Los nombres no pueden exceder 150 caracteres.")]
        public string Nombres { get; set; } = string.Empty;

        [Required(ErrorMessage = "Los apellidos son obligatorios.")]
        [StringLength(150, ErrorMessage = "Los apellidos no pueden exceder 150 caracteres.")]
        public string Apellidos { get; set; } = string.Empty;

        [Required(ErrorMessage = "El departamento es obligatorio.")]
        public Guid? DepartamentoId { get; set; }
    }
}
