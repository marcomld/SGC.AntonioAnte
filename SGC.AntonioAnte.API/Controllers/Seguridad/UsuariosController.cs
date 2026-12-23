using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Queries;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.API.Controllers.Seguridad
{
    [ApiController]
    [Route("api/v1/seguridad/usuarios")]
    [Authorize(Roles = "AdminSistemas,SuperAdmin")]
    public class UsuariosController : ControllerBase
    {
        private readonly IMediator _mediator;
        public UsuariosController(IMediator mediator) => _mediator = mediator;
        [HttpGet]
        public async Task<IActionResult> ObtenerPaginado([FromQuery] string? busqueda, [FromQuery] bool? estadoActivo,
            [FromQuery] Guid? departamentoId, [FromQuery] int pagina = 1, [FromQuery] int registrosPorPagina = 10,
            CancellationToken cancellationToken = default)
        {
            if (busqueda?.Length > 256) return BadRequest(new { mensaje = "La búsqueda es demasiado extensa." });
            return Ok(await _mediator.Send(new GetUsuariosQuery(busqueda, estadoActivo, departamentoId, pagina, registrosPorPagina), cancellationToken));
        }
        [HttpGet("{id:guid}")]
        public async Task<IActionResult> ObtenerDetalle(Guid id, CancellationToken ct)
        {
            var resultado = await _mediator.Send(new GetUsuarioDetalleQuery(id), ct);
            if (resultado == null) return NotFound(new { mensaje = "Funcionario no encontrado." });
            return Ok(resultado);
        }
        [HttpPost]
        public async Task<IActionResult> Registrar([FromBody] CreateUsuarioDto dto, CancellationToken ct)
            => Responder(await _mediator.Send(new CreateUsuarioCommand(dto.Identificacion, dto.Nombres, dto.Apellidos, dto.Email, dto.DepartamentoId, dto.RolAsignado), ct));
        [HttpPut("{id:guid}")]
        public async Task<IActionResult> Actualizar(Guid id, [FromBody] UpdateUsuarioDto dto, CancellationToken ct)
            => Responder(await _mediator.Send(new UpdateUsuarioCommand(id, dto.Nombres, dto.Apellidos, dto.Email, dto.DepartamentoId), ct));
        [HttpPut("{id:guid}/cambiar-estado")]
        public async Task<IActionResult> CambiarEstado(Guid id, [FromBody] CambiarEstadoUsuarioDto dto, CancellationToken ct)
        {
            if (!dto.EstadoActivo.HasValue) return BadRequest(new { mensaje = "Debe indicar el estado solicitado." });
            return Responder(await _mediator.Send(new CambiarEstadoUsuarioCommand(id, dto.EstadoActivo.Value), ct));
        }
        [HttpPost("{id:guid}/activacion")]
        [EnableRateLimiting("PasswordRecovery")]
        public async Task<IActionResult> SolicitarActivacion(Guid id, CancellationToken ct)
            => Responder(await _mediator.Send(new SolicitarActivacionUsuarioCommand(id), ct));
        [Authorize(Roles = "SuperAdmin")]
        [HttpPost("{id:guid}/permisos")]
        public async Task<IActionResult> AsignarPermiso(Guid id, [FromBody] UserPermissionDto dto, CancellationToken ct)
            => Responder(await _mediator.Send(new AsignarPermisoUsuarioCommand(id, dto.TipoClaim, dto.ValorClaim), ct));
        private IActionResult Responder(OperacionResultadoDto resultado)
        {
            if (!resultado.Exitoso) return BadRequest(new { mensaje = resultado.Mensaje });
            return Ok(resultado);
        }
    }
}
