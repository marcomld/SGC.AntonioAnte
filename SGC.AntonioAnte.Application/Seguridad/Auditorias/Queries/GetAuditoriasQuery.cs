using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Auditorias;

namespace SGC.AntonioAnte.Application.Seguridad.Auditorias.Queries;

public record GetAuditoriasQuery(DateTime? FechaDesde = null, DateTime? FechaHasta = null,
    Guid? UsuarioId = null, string? Accion = null, string? Entidad = null, string? Busqueda = null,
    int Pagina = 1, int RegistrosPorPagina = 15) : IRequest<ResultadoPaginadoDto<AuditLogResponseDto>>;

public sealed class GetAuditoriasQueryHandler : IRequestHandler<GetAuditoriasQuery, ResultadoPaginadoDto<AuditLogResponseDto>>
{
    private readonly IApplicationDbContext _context;
    public GetAuditoriasQueryHandler(IApplicationDbContext context) => _context = context;

    public async Task<ResultadoPaginadoDto<AuditLogResponseDto>> Handle(GetAuditoriasQuery request, CancellationToken ct)
    {
        if (request.Busqueda?.Length > 150 || request.Accion?.Length > 100 || request.Entidad?.Length > 100)
            throw Invalido("Los filtros exceden la longitud permitida.");
        if (request.FechaDesde is { } d && (d.Year < 1900 || d.Year > 9998) ||
            request.FechaHasta is { } h && (h.Year < 1900 || h.Year > 9998) ||
            request.FechaDesde.HasValue && request.FechaHasta.HasValue && request.FechaDesde.Value.Date > request.FechaHasta.Value.Date)
            throw Invalido("El intervalo de fechas no es válido.");

        var query = _context.Auditorias.AsNoTracking();
        if (request.FechaDesde.HasValue)
        {
            var desde = AuditCalendar.InicioUtc(request.FechaDesde.Value);
            query = query.Where(a => a.FechaCreacion >= desde);
        }
        if (request.FechaHasta.HasValue)
        {
            var hastaExclusiva = AuditCalendar.InicioUtc(request.FechaHasta.Value.Date.AddDays(1));
            query = query.Where(a => a.FechaCreacion < hastaExclusiva);
        }

        if (request.UsuarioId.HasValue) query = query.Where(a => a.UsuarioId == request.UsuarioId.Value);
        if (!string.IsNullOrWhiteSpace(request.Accion))
        {
            var accion = request.Accion.Trim().ToUpperInvariant();
            query = query.Where(a => a.Accion.ToUpper().Contains(accion));
        }
        if (!string.IsNullOrWhiteSpace(request.Entidad))
        {
            var entidad = request.Entidad.Trim().ToUpperInvariant();
            query = query.Where(a => a.Entidad.ToUpper().Contains(entidad));
        }
        if (!string.IsNullOrWhiteSpace(request.Busqueda))
        {
            var texto = request.Busqueda.Trim().ToUpperInvariant();
            query = query.Where(a => a.Accion.ToUpper().Contains(texto) ||
                a.Entidad.ToUpper().Contains(texto) ||
                (a.EntidadId != null && a.EntidadId.ToUpper().Contains(texto)) ||
                (a.DireccionIp != null && a.DireccionIp.ToUpper().Contains(texto)) ||
                (a.Usuario != null && (a.Usuario.Nombres.ToUpper().Contains(texto) ||
                a.Usuario.Apellidos.ToUpper().Contains(texto) || a.Usuario.Identificacion.Contains(texto) ||
                (a.Usuario.Email != null && a.Usuario.Email.ToUpper().Contains(texto)))));
        }
        var total = await query.CountAsync(ct);
        var pagina = Math.Max(1, request.Pagina);
        var cantidad = request.RegistrosPorPagina < 1 ? 15 : Math.Min(request.RegistrosPorPagina, 100);
        var salto = (long)(pagina - 1) * cantidad;
        if (salto >= total)
            return ResultadoPaginadoDto<AuditLogResponseDto>.Crear(new List<AuditLogResponseDto>(), total, pagina, cantidad);

        var items = await query.OrderByDescending(a => a.FechaCreacion).ThenByDescending(a => a.Id)
            .Skip((int)salto).Take(cantidad)
            .Select(a => new AuditLogResponseDto
            {
                Id = a.Id, UsuarioId = a.UsuarioId,
                NombreUsuario = a.Usuario != null ? a.Usuario.Nombres + " " + a.Usuario.Apellidos :
                    a.UsuarioId == null ? "Sin actor autenticado" : "Actor histórico",
                IdentificacionUsuario = a.Usuario != null ? a.Usuario.Identificacion : "",
                EmailUsuario = a.Usuario != null ? a.Usuario.Email ?? "" : "",
                Accion = a.Accion, Entidad = a.Entidad, EntidadId = a.EntidadId ?? "",
                DatosAdicionales = a.DatosAdicionales == null || a.DatosAdicionales == "" ? "" :
                    a.DatosAdicionales.StartsWith(AuditDetail.Prefijo) &&
                    a.DatosAdicionales.Length <= 12050 ? a.DatosAdicionales :
                    "Detalle reservado hasta concluir la revisión de su origen.",
                DireccionIp = a.DireccionIp ?? "", Navegador = a.Navegador ?? "",
                FechaCreacion = a.FechaCreacion
            }).ToListAsync(ct);

        foreach (var item in items)
        {
            item.FechaCreacion = DateTime.SpecifyKind(item.FechaCreacion, DateTimeKind.Utc);
            // SQL puede aplicar collation no binaria. Exigir coincidencia ordinal antes de publicar.
            if (item.DatosAdicionales.StartsWith(AuditDetail.Prefijo, StringComparison.Ordinal))
                item.DatosAdicionales = item.DatosAdicionales.Substring(AuditDetail.Prefijo.Length);
            else if (!string.IsNullOrEmpty(item.DatosAdicionales))
                item.DatosAdicionales = "Detalle reservado hasta concluir la revisión de su origen.";
        }
        return ResultadoPaginadoDto<AuditLogResponseDto>.Crear(items, total, pagina, cantidad);
    }

    private static AuthException Invalido(string mensaje) =>
        new(AuthErrorCodes.ValidacionFallida, mensaje, 400);
}
