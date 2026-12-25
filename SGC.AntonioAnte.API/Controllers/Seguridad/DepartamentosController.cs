using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SGC.AntonioAnte.Application.Seguridad.Departamentos.Commands;
using SGC.AntonioAnte.Application.Seguridad.Departamentos.Queries;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Departamentos;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.API.Controllers.Seguridad
{
    [Authorize]
    [ApiController]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [Route("api/v1/seguridad/departamentos")]
    public class DepartamentosController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly IAuthorizationService _authorization;
        public DepartamentosController(IMediator mediator, IAuthorizationService authorization)
        {
            _mediator = mediator;
            _authorization = authorization;
        }

        [HttpGet]
        [Authorize(Policy = Permissions.Departamentos.Lectura)]
        public async Task<IActionResult> ObtenerPaginado(
            [FromQuery] string? busqueda,
            [FromQuery] bool? estadoActivo,
            [FromQuery] int pagina = 1,
            [FromQuery] int registrosPorPagina = 10,
            CancellationToken ct = default)
        {
            var query = new GetDepartamentosQuery(busqueda, estadoActivo, pagina, registrosPorPagina);
            return Ok(await _mediator.Send(query, ct));
        }

        [HttpPost]
        [Authorize(Roles = "AdminSistemas,SuperAdmin")]
        [Authorize(Policy = Permissions.Departamentos.Creacion)]
        public async Task<IActionResult> Crear([FromBody] CreateDepartamentoDto dto, CancellationToken ct)
        {
            var resultado = await _mediator.Send(new CreateDepartamentoCommand(dto.Nombre, dto.Descripcion), ct);
            if (!resultado.Exitoso) return BadRequest(new { mensaje = resultado.Mensaje });
            return Ok(resultado);
        }

        [HttpPut("{id:guid}")]
        [Authorize(Roles = "AdminSistemas,SuperAdmin")]
        [Authorize(Policy = Permissions.Departamentos.Edicion)]
        public async Task<IActionResult> Actualizar([FromRoute] Guid id, [FromBody] CreateDepartamentoDto dto, CancellationToken ct)
        {
            var resultado = await _mediator.Send(new UpdateDepartamentoCommand(id, dto.Nombre, dto.Descripcion, dto.Version ?? string.Empty), ct);
            if (!resultado.Exitoso) return BadRequest(new { mensaje = resultado.Mensaje });
            return Ok(resultado);
        }

        // Estado objetivo explícito y autorización específica según la transición.
        [HttpPut("{id:guid}/cambiar-estado")]
        [Authorize(Roles = "AdminSistemas,SuperAdmin")]
        public async Task<IActionResult> CambiarEstado([FromRoute] Guid id, [FromBody] CambiarEstadoDepartamentoDto dto, CancellationToken ct)
        {
            if (!dto.EstadoActivo.HasValue)
                return BadRequest(new { mensaje = "Debe indicar el estado solicitado." });
            var permiso = dto.EstadoActivo.Value
                ? Permissions.Departamentos.Activacion : Permissions.Departamentos.Desactivacion;
            if (!(await _authorization.AuthorizeAsync(User, permiso)).Succeeded)
                return Forbid("Bearer");
            var resultado = await _mediator.Send(
                new CambiarEstadoDepartamentoCommand(id, dto.EstadoActivo.Value, dto.Version), ct);
            if (!resultado.Exitoso) return BadRequest(new { mensaje = resultado.Mensaje });
            return Ok(resultado);
        }

        // La clave histórica Departamentos.Eliminacion significa desactivación.
        // No se expone eliminación física en la operación ordinaria.
        [HttpDelete("{id:guid}")]
        [Authorize(Roles = "SuperAdmin")]
        [Authorize(Policy = Permissions.Departamentos.Desactivacion)]
        public IActionResult Eliminar([FromRoute] Guid id)
        {
            return StatusCode(403, new
            {
                mensaje = "La eliminación física de departamentos está restringida. Utilice la desactivación."
            });
        }
    }
}
