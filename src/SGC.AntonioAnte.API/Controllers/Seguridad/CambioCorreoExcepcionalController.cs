using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios;

namespace SGC.AntonioAnte.API.Controllers.Seguridad;

[ApiController]
[Authorize]
[Route("api/v1/seguridad/usuarios")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CambioCorreoExcepcionalController : ControllerBase
{
    private readonly IMediator _mediator;
    public CambioCorreoExcepcionalController(IMediator mediator) => _mediator = mediator;

    [HttpPost("{id:guid}/cambio-correo-excepcional")]
    [Authorize(Roles = "SuperAdmin")]
    [Authorize(Policy = Permissions.Usuarios.CambiarCorreo)]
    [EnableRateLimiting("AuthMfa")]
    public async Task<IActionResult> Solicitar(Guid id, [FromBody] SolicitarCambioCorreoExcepcionalDto dto, CancellationToken ct)
        => Ok(await _mediator.Send(new SolicitarCambioCorreoExcepcionalCommand(id, dto.CorreoEsperado,
            dto.NuevoCorreo, dto.Motivo, dto.Referencia, dto.IdentidadVerificada, dto.Password, dto.CodigoTotp), ct));

    [HttpGet("mi-correo/cambio-excepcional")]
    public async Task<IActionResult> Consultar(CancellationToken ct)
        => Ok(await _mediator.Send(new ConsultarCambioCorreoExcepcionalQuery(), ct));

    [HttpPost("mi-correo/cambio-excepcional/confirmar")]
    [EnableRateLimiting("AuthMfa")]
    public async Task<IActionResult> Confirmar([FromBody] ConfirmarCambioCorreoExcepcionalDto dto, CancellationToken ct)
        => Ok(await _mediator.Send(new ConfirmarCambioCorreoExcepcionalCommand(dto.Autorizacion, dto.Password, dto.CodigoTotp), ct));

    [HttpDelete("mi-correo/cambio-excepcional")]
    [EnableRateLimiting("AuthMfa")]
    public async Task<IActionResult> Cancelar(CancellationToken ct)
        => Ok(await _mediator.Send(new CancelarCambioCorreoExcepcionalCommand(), ct));
}
