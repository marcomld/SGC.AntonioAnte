using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SGC.AntonioAnte.Application.Seguridad.Auth.Commands;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;

namespace SGC.AntonioAnte.API.Controllers.Seguridad;

[ApiController]
[Route("api/v1/seguridad/usuarios/{id:guid}/recuperacion-mfa")]
[Authorize(Roles = "SuperAdmin")]
[Authorize(Policy = Permissions.Usuarios.RecuperacionAdministrativa)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class RecuperacionExcepcionalMfaController : ControllerBase
{
    private readonly IMediator _mediator;
    public RecuperacionExcepcionalMfaController(IMediator mediator) => _mediator = mediator;

    [HttpPost]
    [EnableRateLimiting("AuthMfa")]
    public async Task<IActionResult> Solicitar(Guid id, [FromBody] MfaRecuperacionExcepcionalDto dto, CancellationToken ct) =>
        Ok(await _mediator.Send(new SolicitarRecuperacionExcepcionalMfaCommand(id, dto.CorreoEsperado,
            dto.Motivo, dto.Referencia, dto.IdentidadVerificada, dto.Password, dto.Codigo), ct));
}
