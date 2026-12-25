using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Infrastructure.Persistence;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using P = SGC.AntonioAnte.Shared.Constants.Permissions;

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad
{
    public sealed class PermisosEfectivosService : IPermisosEfectivosService
    {
        private readonly ApplicationDbContext _context;
        private readonly Dictionary<Guid, IReadOnlySet<string>> _permisosPorUsuario = new();

        public PermisosEfectivosService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<IReadOnlySet<string>> ObtenerPermisosAsync(Guid usuarioId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (usuarioId == Guid.Empty)
                return Array.Empty<string>().ToFrozenSet(StringComparer.Ordinal);

            if (_permisosPorUsuario.TryGetValue(usuarioId, out var existentes))
                return existentes;

            var ahora = DateTimeOffset.UtcNow;
            var activo = await _context.Users.AsNoTracking().AnyAsync(u =>
                u.Id == usuarioId && u.EstadoActivo &&
                (!u.LockoutEnabled || u.LockoutEnd == null || u.LockoutEnd <= ahora), cancellationToken);

            if (!activo)
                return Array.Empty<string>().ToFrozenSet(StringComparer.Ordinal);

            var rolesUsuario = await (
                from ur in _context.UserRoles.AsNoTracking()
                join rol in _context.Roles.AsNoTracking() on ur.RoleId equals rol.Id
                where ur.UserId == usuarioId
                select new { rol.Id, rol.Name, rol.NormalizedName }
            ).ToListAsync(cancellationToken);

            var esPrincipal = rolesUsuario.Any(r => r.Name == "SuperAdmin");
            var esOperativo = rolesUsuario.Any(r => r.Name == "AdminSistemas");
            var permisos = new HashSet<string>(StringComparer.Ordinal);

            permisos.UnionWith(PermisosAdministrativos.Obtener(esPrincipal, esOperativo));

            // No convertir claims antiguos de administración en privilegios de sistema.
            var directos = await _context.UserClaims.AsNoTracking()
                .Where(c => c.UserId == usuarioId && c.ClaimType == P.ClaimType)
                .Select(c => new { Tipo = c.ClaimType, Valor = c.ClaimValue })
                .ToListAsync(cancellationToken);

            var heredados = await (
                from ur in _context.UserRoles.AsNoTracking()
                join rol in _context.Roles.AsNoTracking() on ur.RoleId equals rol.Id
                join claim in _context.RoleClaims.AsNoTracking() on rol.Id equals claim.RoleId
                where ur.UserId == usuarioId && claim.ClaimType == P.ClaimType
                select new { rol.Name, rol.NormalizedName, Tipo = claim.ClaimType, Valor = claim.ClaimValue }
            ).ToListAsync(cancellationToken);

            var concesiones = directos.Concat(heredados
                .Where(c => !PermisosDelegables.EsRolFijo(c.Name) && !PermisosDelegables.EsRolFijo(c.NormalizedName))
                .Select(c => new { Tipo = (string?)c.Tipo, Valor = (string?)c.Valor }));

            foreach (var claim in concesiones)
            {
                if (P.EsValido(claim.Tipo, claim.Valor) &&
                    PermisosDelegables.EsAplicableAUsuario(claim.Valor, esPrincipal, esOperativo))
                    permisos.Add(claim.Valor!);
            }

            var resultado = permisos.ToFrozenSet(StringComparer.Ordinal);
            _permisosPorUsuario[usuarioId] = resultado;
            return resultado;
        }

        public async Task<bool> TienePermisoAsync(Guid usuarioId, string permiso, CancellationToken cancellationToken)
        {
            if (!P.EsValido(P.ClaimType, permiso)) return false;
            return (await ObtenerPermisosAsync(usuarioId, cancellationToken)).Contains(permiso);
        }

    }
}
