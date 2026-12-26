using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Usuarios.Queries
{
    public record GetUsuariosQuery(string? Busqueda = null, bool? EstadoActivo = null, Guid? DepartamentoId = null,
        int Pagina = 1, int RegistrosPorPagina = 10) : IRequest<ResultadoPaginadoDto<UsuarioResponseDto>>;
    public class GetUsuariosQueryHandler : IRequestHandler<GetUsuariosQuery, ResultadoPaginadoDto<UsuarioResponseDto>>
    {
        private readonly UserManager<Usuario> _manager;
        public GetUsuariosQueryHandler(UserManager<Usuario> userManager) => _manager = userManager;
        public async Task<ResultadoPaginadoDto<UsuarioResponseDto>> Handle(GetUsuariosQuery request, CancellationToken cancellationToken)
        {
            var query = _manager.Users.AsNoTracking().Include(u => u.Departamento).AsQueryable();
            if (!string.IsNullOrWhiteSpace(request.Busqueda))
            {
                var filtro = request.Busqueda.Trim().ToLowerInvariant();
                query = query.Where(u => u.Identificacion.Contains(filtro) || (u.UserName != null && u.UserName.ToLower().Contains(filtro)) || u.Nombres.ToLower().Contains(filtro) ||
                    u.Apellidos.ToLower().Contains(filtro) || (u.Email != null && u.Email.ToLower().Contains(filtro)));
            }
            if (request.EstadoActivo.HasValue) query = query.Where(u => u.EstadoActivo == request.EstadoActivo.Value);
            if (request.DepartamentoId.HasValue && request.DepartamentoId != Guid.Empty) query = query.Where(u => u.DepartamentoId == request.DepartamentoId.Value);
            var total = await query.CountAsync(cancellationToken);
            var cantidad = Math.Clamp(request.RegistrosPorPagina <= 0 ? 10 : request.RegistrosPorPagina, 1, 100);
            var maxPagina = Math.Max(1, (int)Math.Ceiling(total / (double)cantidad));
            var pagina = Math.Clamp(request.Pagina, 1, maxPagina);
            var usuarios = await query.OrderBy(u => u.Nombres).ThenBy(u => u.Apellidos).ThenBy(u => u.Id)
                .Skip((pagina - 1) * cantidad).Take(cantidad).ToListAsync(cancellationToken);
            var lista = new List<UsuarioResponseDto>();
            foreach (var u in usuarios) lista.Add(await UsuarioDtoMapper.MapearAsync(_manager, u));
            return ResultadoPaginadoDto<UsuarioResponseDto>.Crear(lista, total, pagina, cantidad);
        }
    }
    public record GetUsuarioDetalleQuery(Guid Id) : IRequest<UsuarioResponseDto?>;
    public class GetUsuarioDetalleQueryHandler : IRequestHandler<GetUsuarioDetalleQuery, UsuarioResponseDto?>
    {
        private readonly UserManager<Usuario> _manager;
        public GetUsuarioDetalleQueryHandler(UserManager<Usuario> manager) => _manager = manager;
        public async Task<UsuarioResponseDto?> Handle(GetUsuarioDetalleQuery request, CancellationToken cancellationToken)
        {
            var u = await _manager.Users.AsNoTracking().Include(x => x.Departamento).SingleOrDefaultAsync(x => x.Id == request.Id, cancellationToken);
            if (u == null) return null;
            var resultado = await UsuarioDtoMapper.MapearAsync(_manager, u);
            // Indicador administrativo de configuración, no prueba de que el factor sea utilizable.
            resultado.MfaConfigurado = u.TwoFactorEnabled;
            return resultado;
        }
    }
    internal static class UsuarioDtoMapper
    {
        public static async Task<UsuarioResponseDto> MapearAsync(UserManager<Usuario> manager, Usuario u) => new()
        {
            Id = u.Id, NombreUsuario = u.UserName ?? string.Empty, Identificacion = u.Identificacion, Nombres = u.Nombres, Apellidos = u.Apellidos,
            Email = u.Email ?? string.Empty, DepartamentoId = u.DepartamentoId,
            NombreDepartamento = u.Departamento?.Nombre ?? "Sin Departamento Asignado", EstadoActivo = u.EstadoActivo,
            EmailConfirmed = u.EmailConfirmed, TienePassword = !string.IsNullOrEmpty(u.PasswordHash),
            FechaCreacion = u.FechaCreacion, Roles = (await manager.GetRolesAsync(u)).ToList()
        };
    }
}
