using System;
using System.ComponentModel.DataAnnotations;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios
{
    public class CreateUsuarioDto
    {
        [Required(ErrorMessage = "La identificación es obligatoria.")]
        [RegularExpression(@"^[0-9]{10}$", ErrorMessage = "La cédula debe contener exactamente 10 dígitos.")]
        public string Identificacion { get; set; } = string.Empty;
        [Required(ErrorMessage = "El nombre de usuario es obligatorio.")]
        [StringLength(40, MinimumLength = 4, ErrorMessage = "El nombre de usuario debe contener entre 4 y 40 caracteres.")]
        public string NombreUsuario { get; set; } = string.Empty;
        [Required(ErrorMessage = "El correo institucional es obligatorio.")]
        [EmailAddress(ErrorMessage = "Ingrese un correo electrónico válido.")]
        [StringLength(256, ErrorMessage = "El correo no puede exceder 256 caracteres.")]
        public string Email { get; set; } = string.Empty;
        [Required(ErrorMessage = "Los nombres son obligatorios.")]
        [StringLength(150, ErrorMessage = "Los nombres no pueden exceder 150 caracteres.")]
        public string Nombres { get; set; } = string.Empty;
        [Required(ErrorMessage = "Los apellidos son obligatorios.")]
        [StringLength(150, ErrorMessage = "Los apellidos no pueden exceder 150 caracteres.")]
        public string Apellidos { get; set; } = string.Empty;
        [Required(ErrorMessage = "El departamento municipal es obligatorio.")]
        public Guid? DepartamentoId { get; set; }
        [Required(ErrorMessage = "El rol base es obligatorio.")]
        [StringLength(256)]
        public string RolAsignado { get; set; } = string.Empty;
    }
}
