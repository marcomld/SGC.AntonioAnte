using System;
using System.ComponentModel.DataAnnotations;

namespace SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;

public sealed class SolicitarEnlaceActivacionDto
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;
}

public sealed class CompletarActivacionDto
{
    [Required]
    public Guid UsuarioId { get; set; }
    [Required, StringLength(64, MinimumLength = 64)]
    [RegularExpression("^[0-9A-Fa-f]{64}$")]
    public string Token { get; set; } = string.Empty;
    [Required, StringLength(256, MinimumLength = 8)]
    public string NuevaPassword { get; set; } = string.Empty;
}
