using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Departamentos.Policies;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Departamentos;

namespace SGC.AntonioAnte.Application.Seguridad.Departamentos.Queries;

public record GetDepartamentosQuery(string? Busqueda = null, bool? EstadoActivo = null,
    int Pagina = 1, int RegistrosPorPagina = 10) : IRequest<ResultadoPaginadoDto<DepartamentoDto>>;

public sealed class GetDepartamentosQueryHandler : IRequestHandler<GetDepartamentosQuery, ResultadoPaginadoDto<DepartamentoDto>>
{
    private readonly IApplicationDbContext _context;
    public GetDepartamentosQueryHandler(IApplicationDbContext context) => _context = context;

    public async Task<ResultadoPaginadoDto<DepartamentoDto>> Handle(GetDepartamentosQuery request, CancellationToken ct)
    {
        if (request.Busqueda?.Length > 100)
            throw new AuthException(AuthErrorCodes.ValidacionFallida, "La búsqueda no puede superar 100 caracteres.", 400);

        var query = _context.Departamentos.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(request.Busqueda))
        {
            var texto = request.Busqueda.Trim().ToUpperInvariant();
            query = query.Where(d => d.Nombre.ToUpper().Contains(texto) ||
                (d.Descripcion != null && d.Descripcion.ToUpper().Contains(texto)));
        }

        if (request.EstadoActivo.HasValue)
            query = query.Where(d => d.EstadoActivo == request.EstadoActivo.Value);

        var pagina = Math.Max(1, request.Pagina);
        var cantidad = request.RegistrosPorPagina < 1 ? 10 : Math.Min(request.RegistrosPorPagina, 100);
        var total = await query.CountAsync(ct);
        var salto = (long)(pagina - 1) * cantidad;
        if (salto >= total)
            return ResultadoPaginadoDto<DepartamentoDto>.Crear(new List<DepartamentoDto>(), total, pagina, cantidad);

        var filas = await query.OrderBy(d => d.Nombre).ThenBy(d => d.Id)
            .Skip((int)salto).Take(cantidad)
            .Select(d => new
            {
                d.Id, d.Nombre, d.Descripcion, d.EstadoActivo,
                TieneFuncionariosActivos = d.Usuarios.Any(u => u.EstadoActivo)
            })
            .ToListAsync(ct);
        var items = filas.Select(d => new DepartamentoDto
        {
            Id = d.Id, Nombre = d.Nombre, Descripcion = d.Descripcion ?? string.Empty,
            EstadoActivo = d.EstadoActivo, TieneFuncionariosActivos = d.TieneFuncionariosActivos,
            Version = DepartamentoPolicy.Versionar(d.Id, d.Nombre, d.Descripcion, d.EstadoActivo)
        }).ToList();

        return ResultadoPaginadoDto<DepartamentoDto>.Crear(items, total, pagina, cantidad);
    }
}
