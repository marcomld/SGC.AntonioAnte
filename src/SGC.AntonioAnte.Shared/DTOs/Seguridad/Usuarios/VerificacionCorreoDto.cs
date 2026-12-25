using System.ComponentModel.DataAnnotations;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios
{
    public sealed class EstadoCorreoDto
    {
        public string Email { get; set; } = string.Empty;
        public bool EmailConfirmed { get; set; }
    }

    public sealed class VerificacionCorreoDto
    {
        [Required(ErrorMessage = "Ingrese el código recibido.")]
        [RegularExpression(@"\A[0-9]{6}\z", ErrorMessage = "El código debe tener seis dígitos.")]
        public string Codigo { get; set; } = string.Empty;

        public override string ToString() => nameof(VerificacionCorreoDto);
    }
}
