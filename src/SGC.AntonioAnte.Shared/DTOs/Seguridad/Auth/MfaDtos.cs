using System;
using System.ComponentModel.DataAnnotations;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;

public sealed class MfaDesafioDto
{
    public string Credencial { get; set; } = string.Empty;
    public DateTimeOffset ExpiraUtc { get; set; }
    public bool RequiereEnrolamiento { get; set; }
}
public sealed class MfaSolicitudDto
{
    // Solo en mfa/configurar. No acredita una sesión ni un código de respaldo.
    [StringLength(43)]
    public string? AutorizacionExcepcional { get; set; }

    [Required, StringLength(76, MinimumLength = 76)]
    public string Credencial { get; set; } = string.Empty;
}
public sealed class MfaCodigoDto
{
    [Required, StringLength(76, MinimumLength = 76)]
    public string Credencial { get; set; } = string.Empty;
    [StringLength(64)]
    public string Codigo { get; set; } = string.Empty;
    public bool UsarCodigoRecuperacion { get; set; }
}
public sealed class MfaConfiguracionDto
{
    public string ClaveManual { get; set; } = string.Empty;
    public string QrPngBase64 { get; set; } = string.Empty;
    public DateTimeOffset ExpiraUtc { get; set; }
}
