using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SGC.AntonioAnte.API.Infrastructure.Security;
using SGC.AntonioAnte.Application.Seguridad.Auth.Services;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.API.Controllers.Seguridad;

[ApiController]
[AllowAnonymous]
[EnableRateLimiting("PasswordRecovery")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/v1/seguridad/auth/activacion")]
public sealed class ActivacionCuentaController : ControllerBase
{
    private readonly ActivacionCuentaService _activacion;
    public ActivacionCuentaController(ActivacionCuentaService activacion) => _activacion = activacion;

    [HttpPost("solicitar")]
    [RequireTrustedAuthRequest]
    public async Task<IActionResult> Solicitar(SolicitarEnlaceActivacionDto dto, CancellationToken ct)
    {
        await _activacion.SolicitarPublicaAsync(dto.Email, ct);
        return Ok(OperacionResultadoDto.Exito(ActivacionCuentaService.MensajeSolicitud));
    }

    [HttpPost("completar")]
    [RequireTrustedAuthRequest]
    public async Task<IActionResult> Completar(CompletarActivacionDto dto, CancellationToken ct)
        => Ok(await _activacion.CompletarAsync(dto.UsuarioId, dto.Token, dto.NuevaPassword, ct));
}
