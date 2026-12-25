using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios;

namespace SGC.AntonioAnte.API.Controllers.Seguridad
{
    [ApiController]
    [Authorize]
    [Route("api/v1/seguridad/usuarios")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public sealed class VerificacionCorreoController : ControllerBase
    {
        private readonly IMediator _mediator;
        public VerificacionCorreoController(IMediator mediator) => _mediator = mediator;

        [HttpGet("mi-correo")]
        public async Task<IActionResult> MiCorreo(CancellationToken ct)
            => Ok(await _mediator.Send(new ConsultarMiCorreoQuery(), ct));

        [HttpPost("{id:guid}/verificacion-correo")]
        [Authorize(Roles = "AdminSistemas,SuperAdmin")]
        [EnableRateLimiting("PasswordRecovery")]
        [Authorize(Policy = Permissions.Usuarios.SolicitarVerificacion)]
        public async Task<IActionResult> Solicitar(Guid id, CancellationToken ct)
            => Responder(await _mediator.Send(new SolicitarVerificacionCorreoCommand(id), ct));

        [HttpPost("mi-correo/solicitar")]
        [EnableRateLimiting("PasswordRecovery")]
        public async Task<IActionResult> SolicitarPropio(CancellationToken ct)
            => Responder(await _mediator.Send(new SolicitarVerificacionCorreoCommand(null), ct));

        [HttpPost("mi-correo/confirmar")]
        [EnableRateLimiting("PasswordRecovery")]
        public async Task<IActionResult> Confirmar([FromBody] VerificacionCorreoDto dto, CancellationToken ct)
            => Responder(await _mediator.Send(new ConfirmarMiCorreoCommand(dto.Codigo), ct));

        private IActionResult Responder(OperacionResultadoDto resultado)
            => resultado.Exitoso ? Ok(resultado) : BadRequest(resultado);
    }
}
