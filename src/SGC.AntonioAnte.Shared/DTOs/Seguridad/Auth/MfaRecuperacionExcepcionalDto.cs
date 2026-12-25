using System.ComponentModel.DataAnnotations;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;

public sealed class MfaRecuperacionExcepcionalDto
{
    [Required, StringLength(256), EmailAddress]
    public string CorreoEsperado { get; set; } = string.Empty;
    [Required, RegularExpression("PERDIDA_DISPOSITIVO|ROBO_DISPOSITIVO|SIN_ACCESO_AUTENTICADOR")]
    public string Motivo { get; set; } = string.Empty;
    [Required, RegularExpression(@"[A-Za-z0-9][A-Za-z0-9/_-]{3,39}")]
    public string Referencia { get; set; } = string.Empty;
    public bool IdentidadVerificada { get; set; }
    [Required, StringLength(256)]
    public string Password { get; set; } = string.Empty;
    [Required, RegularExpression("[0-9]{6}")]
    public string Codigo { get; set; } = string.Empty;
}

public sealed class MfaRecuperacionExcepcionalResultadoDto
{
    public bool CorreoConfirmado { get; set; }
}
