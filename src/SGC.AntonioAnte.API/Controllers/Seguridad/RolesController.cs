using SGC.AntonioAnte.Shared.Constants;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SGC.AntonioAnte.Application.Seguridad.Roles.Commands;
using SGC.AntonioAnte.Application.Seguridad.Roles.Queries;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.API.Controllers.Seguridad;

[ApiController]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/v1/seguridad/roles")]
[Authorize(Roles = "AdminSistemas,SuperAdmin")]
public class RolesController : ControllerBase
{
    private readonly IMediator _mediator;
    public RolesController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    [Authorize(Policy = Permissions.Roles.Lectura)]
    public async Task<IActionResult> GetRoles(CancellationToken ct)
        => Ok(new { data = await _mediator.Send(new GetRolesQuery(), ct), mensaje = "Catálogo de roles recuperado." });

    [HttpGet("{id:guid}/permisos")]
    [Authorize(Policy = Permissions.Roles.ConsultarPermisos)]
    public async Task<IActionResult> ObtenerPermisosRol(Guid id, CancellationToken ct)
        => Ok(new { data = await _mediator.Send(new GetPermisosRolQuery(id), ct), mensaje = "Matriz del rol recuperada." });

    [HttpGet("usuarios/{id:guid}/permisos")]
    [Authorize(Policy = Permissions.Usuarios.ConsultarPermisos)]
    public async Task<IActionResult> ObtenerPermisosUsuario(Guid id, CancellationToken ct)
        => Ok(new { data = await _mediator.Send(new GetPermisosUsuarioQuery(id), ct), mensaje = "Matriz del funcionario recuperada." });

    [HttpPost]
    [Authorize(Roles = "SuperAdmin")]
    [Authorize(Policy = Permissions.Roles.Creacion)]
    public async Task<IActionResult> Crear([FromBody] CreateRoleDto dto, CancellationToken ct)
    {
        return Responder(await _mediator.Send(new CreateRolCommand(dto.Nombre, dto.Descripcion), ct));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "SuperAdmin")]
    [Authorize(Policy = Permissions.Roles.Edicion)]
    public async Task<IActionResult> Actualizar(Guid id, [FromBody] CreateRoleDto dto, CancellationToken ct)
    {
        return Responder(await _mediator.Send(new UpdateRolCommand(id, dto.Nombre, dto.Descripcion), ct));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "SuperAdmin")]
    [Authorize(Policy = Permissions.Roles.Eliminacion)]
    public async Task<IActionResult> Eliminar(Guid id, CancellationToken ct)
    {
        return Responder(await _mediator.Send(new DeleteRolCommand(id), ct));
    }

    [HttpPost("asignar-usuario")]
    [Authorize(Roles = "SuperAdmin")]
    [Authorize(Policy = Permissions.Roles.Asignacion)]
    public async Task<IActionResult> AsignarRolUsuario([FromBody] AssignRoleDto dto, CancellationToken ct)
    {
        if (dto.UsuarioId == Guid.Empty) return BadRequest(new { mensaje = "Identificador inválido." });
        return Responder(await _mediator.Send(new AsignarRolUsuarioCommand(dto.UsuarioId, dto.NombreRol), ct));
    }

    [HttpPost("desasignar-usuario")]
    [Authorize(Roles = "SuperAdmin")]
    [Authorize(Policy = Permissions.Roles.Desasignacion)]
    public async Task<IActionResult> DesasignarRolUsuario([FromBody] AssignRoleDto dto, CancellationToken ct)
    {
        if (dto.UsuarioId == Guid.Empty) return BadRequest(new { mensaje = "Identificador inválido." });
        return Responder(await _mediator.Send(new DesasignarRolUsuarioCommand(dto.UsuarioId, dto.NombreRol), ct));
    }

    [HttpPost("permisos")]
    [Authorize(Roles = "SuperAdmin")]
    [Authorize(Policy = Permissions.Roles.AsignarPermisos)]
    public async Task<IActionResult> AsignarPermisosRol([FromBody] RolePermissionDto dto, CancellationToken ct)
    {
        if (dto.RolId == Guid.Empty) return BadRequest(new { mensaje = "Identificador inválido." });
        return Responder(await _mediator.Send(new AsignarPermisosRolCommand(dto.RolId, dto.Permisos, dto.VersionMatriz), ct));
    }

    [HttpPost("usuarios/permisos")]
    [Authorize(Roles = "SuperAdmin")]
    [Authorize(Policy = Permissions.Usuarios.AsignarPermisos)]
    public async Task<IActionResult> AsignarPermisosUsuario([FromBody] PermisosDirectosDto dto, CancellationToken ct)
    {
        if (dto.UsuarioId == Guid.Empty) return BadRequest(new { mensaje = "Identificador inválido." });
        return Responder(await _mediator.Send(new AsignarPermisosGranularesCommand(dto.UsuarioId, dto.Permisos, dto.VersionMatriz), ct));
    }

    private IActionResult Responder(OperacionResultadoDto resultado)
    {
        if (!resultado.Exitoso) return BadRequest(new { mensaje = resultado.Mensaje });
        return Ok(resultado);
    }
}
