using System.ComponentModel.DataAnnotations;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;

public sealed class MfaRecuperacionExcepcionalDto
{
    [Required(ErrorMessage = "El correo del funcionario es obligatorio."), StringLength(256, ErrorMessage = "El correo no puede exceder 256 caracteres."), EmailAddress(ErrorMessage = "El correo no tiene un formato válido.")]
    public string CorreoEsperado { get; set; } = string.Empty;
    [Required(ErrorMessage = "Selecciona un motivo."), RegularExpression("PERDIDA_DISPOSITIVO|ROBO_DISPOSITIVO|SIN_ACCESO_AUTENTICADOR", ErrorMessage = "Selecciona un motivo válido.")]
    public string Motivo { get; set; } = string.Empty;
    [Required(ErrorMessage = "La referencia del caso es obligatoria."), RegularExpression(@"[A-Za-z0-9][A-Za-z0-9/_-]{3,39}", ErrorMessage = "Ingresa una referencia de 4 a 40 caracteres: letras, números, guion, guion bajo o barra; debe comenzar con una letra o número.")]
    public string Referencia { get; set; } = string.Empty;
    public bool IdentidadVerificada { get; set; }
    [Required(ErrorMessage = "Ingresa tu contraseña actual."), StringLength(256, ErrorMessage = "La contraseña no puede exceder 256 caracteres.")]
    public string Password { get; set; } = string.Empty;
    [Required(ErrorMessage = "Ingresa el código de tu autenticador."), RegularExpression("[0-9]{6}", ErrorMessage = "El código debe contener exactamente seis dígitos.")]
    public string Codigo { get; set; } = string.Empty;
}

public sealed class MfaRecuperacionExcepcionalResultadoDto
{
    public bool CorreoConfirmado { get; set; }
}
