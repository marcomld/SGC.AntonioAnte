using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SGC.AntonioAnte.Application.Seguridad.Auth.Commands;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;

namespace SGC.AntonioAnte.API.Controllers.Seguridad
{
    [ApiController]
    [Authorize]
    [Route("api/v1/seguridad")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public sealed class GestionPasswordController : ControllerBase
    {
        private readonly IMediator _mediator;
        public GestionPasswordController(IMediator mediator) => _mediator = mediator;

        [HttpPost("auth/cambiar-password")]
        [EnableRateLimiting("AuthLogin")]
        public async Task<IActionResult> CambiarPassword([FromBody] CambiarPasswordDto dto, CancellationToken ct)
        {
            var resultado = await _mediator.Send(new CambiarPasswordCommand(dto.PasswordActual, dto.NuevaPassword), ct);
            if (!resultado.Exitoso) return BadRequest(resultado);
            return Ok(resultado);
        }

        [HttpPost("usuarios/{id:guid}/restablecer-password")]
        [Authorize(Roles = "SuperAdmin")]
        [EnableRateLimiting("PasswordRecovery")]
        [Authorize(Policy = Permissions.Usuarios.RecuperacionAdministrativa)]
        public async Task<IActionResult> RestablecerPasswordAdmin(Guid id, CancellationToken ct)
        {
            var resultado = await _mediator.Send(new RestablecerPasswordAdminCommand(id), ct);
            if (!resultado.Exitoso) return BadRequest(resultado);
            return Ok(resultado);
        }
    }
}
