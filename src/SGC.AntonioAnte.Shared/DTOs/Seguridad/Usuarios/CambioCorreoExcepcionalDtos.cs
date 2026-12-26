using System;
using System.ComponentModel.DataAnnotations;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios;

public sealed class SolicitarCambioCorreoExcepcionalDto
{
    [Required(ErrorMessage = "El correo actual es obligatorio."), EmailAddress(ErrorMessage = "Correo actual no válido."), StringLength(256)]
    public string CorreoEsperado { get; set; } = string.Empty;
    [Required(ErrorMessage = "Ingresa el nuevo correo."), EmailAddress(ErrorMessage = "El correo no es válido."), StringLength(256, ErrorMessage = "El correo no puede exceder 256 caracteres.")]
    public string NuevoCorreo { get; set; } = string.Empty;
    [Required(ErrorMessage = "Selecciona el motivo."), RegularExpression("BUZON_INACCESIBLE|CAMBIO_INSTITUCIONAL|CORRECCION_ACTIVADA", ErrorMessage = "Selecciona un motivo válido.")]
    public string Motivo { get; set; } = string.Empty;
    [Required(ErrorMessage = "Ingresa la referencia del expediente."), RegularExpression(@"[A-Za-z0-9][A-Za-z0-9/_-]{3,39}", ErrorMessage = "La referencia debe contener de 4 a 40 caracteres válidos.")]
    public string Referencia { get; set; } = string.Empty;
    public bool IdentidadVerificada { get; set; }
    [Required(ErrorMessage = "Ingresa tu contraseña."), StringLength(256)]
    public string Password { get; set; } = string.Empty;
    [Required(ErrorMessage = "Ingresa el código de tu autenticador."), RegularExpression("[0-9]{6}", ErrorMessage = "El código debe contener seis dígitos.")]
    public string CodigoTotp { get; set; } = string.Empty;
}

public sealed class ConfirmarCambioCorreoExcepcionalDto
{
    [Required(ErrorMessage = "Ingresa el código recibido por correo."), StringLength(43, MinimumLength = 43, ErrorMessage = "La autorización no es válida.")]
    public string Autorizacion { get; set; } = string.Empty;
    [Required(ErrorMessage = "Ingresa tu contraseña."), StringLength(256)]
    public string Password { get; set; } = string.Empty;
    [Required(ErrorMessage = "Ingresa el código de tu autenticador."), RegularExpression("[0-9]{6}", ErrorMessage = "El código debe contener seis dígitos.")]
    public string CodigoTotp { get; set; } = string.Empty;
}

public sealed class CambioCorreoPendienteDto
{
    public bool Pendiente { get; set; }
    public string? NuevoCorreo { get; set; }
    public DateTimeOffset? ExpiraUtc { get; set; }
}

public sealed class EmisionCambioCorreoDto
{
    public bool EnvioNuevoAceptado { get; set; }
    public bool AvisoAnteriorAceptado { get; set; }
}
