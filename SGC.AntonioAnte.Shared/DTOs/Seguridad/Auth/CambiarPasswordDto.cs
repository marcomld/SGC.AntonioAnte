using System.ComponentModel.DataAnnotations;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth
{
    public sealed class CambiarPasswordDto
    {
        [Required(ErrorMessage = "Ingrese su contraseña actual.")]
        [StringLength(256, ErrorMessage = "La contraseña actual no puede superar 256 caracteres.")]
        public string PasswordActual { get; set; } = string.Empty;

        [Required(ErrorMessage = "Ingrese la nueva contraseña.")]
        [StringLength(256, MinimumLength = 8,
            ErrorMessage = "La nueva contraseña debe tener entre 8 y 256 caracteres.")]
        public string NuevaPassword { get; set; } = string.Empty;
    }
}
