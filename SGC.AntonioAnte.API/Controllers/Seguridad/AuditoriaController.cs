using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SGC.AntonioAnte.Application.Seguridad.Auditorias.Queries;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.API.Controllers.Seguridad
{
    [ApiController]
    [Authorize(Policy = Permissions.Auditoria.Lectura)]
    [Route("api/v1/seguridad/auditoria")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class AuditoriaController : ControllerBase
    {
        private readonly IMediator _mediator;
        public AuditoriaController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        public async Task<IActionResult> GetAuditorias(
            [FromQuery] DateTime? fechaDesde,
            [FromQuery] DateTime? fechaHasta,
            [FromQuery] Guid? usuarioId,
            [FromQuery] string? accion,
            [FromQuery] string? entidad,
            [FromQuery] string? busqueda,
            [FromQuery] int pagina = 1,
            [FromQuery] int registrosPorPagina = 15,
            CancellationToken ct = default)
        {
            var query = new GetAuditoriasQuery(fechaDesde, fechaHasta, usuarioId, accion, entidad, busqueda, pagina, registrosPorPagina);
            return Ok(await _mediator.Send(query, ct));
        }
    }
}
