using System.ComponentModel.DataAnnotations;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios
{
    public static class MotivosCorreccionCorreo
    {
        public const string ErrorDigitacion = "ERROR_DIGITACION";
        public const string BuzonIncorrecto = "BUZON_INSTITUCIONAL_INCORRECTO";

        public static bool EsValido(string? motivo) =>
            motivo == ErrorDigitacion || motivo == BuzonIncorrecto;
    }

    public sealed class CorregirCorreoPendienteDto
    {
        // Valor observado en el listado. Nunca se confía en él como identidad.
        [StringLength(256)]
        public string? CorreoEsperado { get; set; }

        [Required(ErrorMessage = "Ingrese el nuevo correo institucional.")]
        [EmailAddress(ErrorMessage = "Formato de correo no válido.")]
        [StringLength(256, ErrorMessage = "El correo no puede exceder 256 caracteres.")]
        public string NuevoCorreo { get; set; } = string.Empty;

        [Required(ErrorMessage = "Seleccione el motivo de la corrección.")]
        [RegularExpression("^(ERROR_DIGITACION|BUZON_INSTITUCIONAL_INCORRECTO)$",
            ErrorMessage = "Seleccione un motivo válido.")]
        public string Motivo { get; set; } = string.Empty;
    }
}
