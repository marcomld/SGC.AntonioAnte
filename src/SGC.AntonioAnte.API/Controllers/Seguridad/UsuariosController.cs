using SGC.AntonioAnte.Shared.Constants;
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
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class UsuariosController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly IAuthorizationService _authorization;
        public UsuariosController(IMediator mediator, IAuthorizationService authorization)
        {
            _mediator = mediator;
            _authorization = authorization;
        }
        [HttpGet]
        [Authorize(Policy = Permissions.Usuarios.Lectura)]
        public async Task<IActionResult> ObtenerPaginado([FromQuery] string? busqueda, [FromQuery] bool? estadoActivo,
            [FromQuery] Guid? departamentoId, [FromQuery] int pagina = 1, [FromQuery] int registrosPorPagina = 10,
            CancellationToken cancellationToken = default)
        {
            if (busqueda?.Length > 256) return BadRequest(new { mensaje = "La búsqueda es demasiado extensa." });
            return Ok(await _mediator.Send(new GetUsuariosQuery(busqueda, estadoActivo, departamentoId, pagina, registrosPorPagina), cancellationToken));
        }
        [HttpGet("{id:guid}")]
        [Authorize(Policy = Permissions.Usuarios.Lectura)]
        public async Task<IActionResult> ObtenerDetalle(Guid id, CancellationToken ct)
        {
            var resultado = await _mediator.Send(new GetUsuarioDetalleQuery(id), ct);
            if (resultado == null) return NotFound(new { mensaje = "Funcionario no encontrado." });
            return Ok(resultado);
        }
        [HttpPost]
        [Authorize(Policy = Permissions.Usuarios.Creacion)]
        public async Task<IActionResult> Registrar([FromBody] CreateUsuarioDto dto, CancellationToken ct)
            => Responder(await _mediator.Send(new CreateUsuarioCommand(dto.Identificacion, dto.Nombres, dto.Apellidos, dto.Email, dto.DepartamentoId, dto.RolAsignado, dto.NombreUsuario), ct));
        [HttpPut("{id:guid}")]
        [Authorize(Policy = Permissions.Usuarios.Edicion)]
        public async Task<IActionResult> Actualizar(Guid id, [FromBody] UpdateUsuarioDto dto, CancellationToken ct)
            => Responder(await _mediator.Send(new UpdateUsuarioCommand(id, dto.Nombres, dto.Apellidos, dto.DepartamentoId), ct));
        [HttpPut("{id:guid}/correo-pendiente")]
        [Authorize(Roles = "SuperAdmin")]
        [Authorize(Policy = Permissions.Usuarios.CambiarCorreo)]
        [EnableRateLimiting("PasswordRecovery")]
        public async Task<IActionResult> CorregirCorreoPendiente(Guid id, [FromBody] CorregirCorreoPendienteDto dto, CancellationToken ct)
            => Responder(await _mediator.Send(new CorregirCorreoPendienteCommand(
                id, dto.CorreoEsperado, dto.NuevoCorreo, dto.Motivo), ct));

        [HttpPut("{id:guid}/cambiar-estado")]
        public async Task<IActionResult> CambiarEstado(Guid id, [FromBody] CambiarEstadoUsuarioDto dto, CancellationToken ct)
        {
            if (!dto.EstadoActivo.HasValue) return BadRequest(new { mensaje = "Debe indicar el estado solicitado." });
            var permiso = dto.EstadoActivo.Value
                ? Permissions.Usuarios.Activacion
                : Permissions.Usuarios.Desactivacion;

            var autorizado = await _authorization.AuthorizeAsync(User, permiso);
            if (!autorizado.Succeeded) return Forbid("Bearer");

            return Responder(await _mediator.Send(new CambiarEstadoUsuarioCommand(id, dto.EstadoActivo.Value), ct));
        }
        [HttpPost("{id:guid}/activacion")]
        [EnableRateLimiting("PasswordRecovery")]
        [Authorize(Policy = Permissions.Usuarios.ReenviarActivacion)]
        public async Task<IActionResult> SolicitarActivacion(Guid id, CancellationToken ct)
            => Responder(await _mediator.Send(new SolicitarActivacionUsuarioCommand(id), ct));
        [Authorize(Roles = "SuperAdmin")]
        [HttpPost("{id:guid}/permisos")]
        [Authorize(Policy = Permissions.Usuarios.AsignarPermisos)]
        public async Task<IActionResult> AsignarPermiso(Guid id, [FromBody] UserPermissionDto dto, CancellationToken ct)
            => Responder(await _mediator.Send(new AsignarPermisoUsuarioCommand(id, dto.TipoClaim, dto.ValorClaim), ct));
        private IActionResult Responder(OperacionResultadoDto resultado)
        {
            if (!resultado.Exitoso) return BadRequest(new { mensaje = resultado.Mensaje });
            return Ok(resultado);
        }
    }
}
