using System;
using System.ComponentModel.DataAnnotations;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;

public sealed class MiPerfilDto
{
    public string NombreUsuario { get; set; } = "";
    public string Identificacion { get; set; } = "";
    public string Nombres { get; set; } = "";
    public string Apellidos { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Departamento { get; set; }
    public string[] Roles { get; set; } = Array.Empty<string>();
    public bool CorreoConfirmado { get; set; }
    public bool MfaActivo { get; set; }
    public int CodigosDisponibles { get; set; }
    public int CodigosTotales { get; set; }
}

public sealed class MfaReautenticarDto
{
    [Required, StringLength(256)]
    public string Password { get; set; } = "";
    [Required, StringLength(64)]
    public string Codigo { get; set; } = "";
    public bool UsarCodigoRecuperacion { get; set; }
}

public sealed class MfaCambioConfiguracionDto
{
    public Guid CambioId { get; set; }
    public string ClaveManual { get; set; } = "";
    public string QrPngBase64 { get; set; } = "";
    public DateTimeOffset ExpiraUtc { get; set; }
}

public sealed class MfaConfirmarCambioDto
{
    public Guid CambioId { get; set; }
    [Required, StringLength(6, MinimumLength = 6)]
    public string Codigo { get; set; } = "";
}

public sealed class MfaCancelarCambioDto
{
    public Guid CambioId { get; set; }
}

public sealed class MfaCambioResultadoDto
{
    public bool NotificacionConfirmada { get; set; }
}
