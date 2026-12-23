using System;
using System.ComponentModel.DataAnnotations;
namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios
{
    public class UpdateUsuarioDto
    {
        [Required(ErrorMessage = "Los nombres son obligatorios.")]
        [StringLength(150, ErrorMessage = "Los nombres no pueden exceder 150 caracteres.")]
        public string Nombres { get; set; } = string.Empty;
        [Required(ErrorMessage = "Los apellidos son obligatorios.")]
        [StringLength(150, ErrorMessage = "Los apellidos no pueden exceder 150 caracteres.")]
        public string Apellidos { get; set; } = string.Empty;
        [Required(ErrorMessage = "El correo electrónico es obligatorio.")]
        [EmailAddress(ErrorMessage = "Formato de correo no válido.")]
        [StringLength(256, ErrorMessage = "El correo no puede exceder 256 caracteres.")]
        public string Email { get; set; } = string.Empty;
        [Required(ErrorMessage = "El departamento es obligatorio.")]
        public Guid? DepartamentoId { get; set; }
    }
}
