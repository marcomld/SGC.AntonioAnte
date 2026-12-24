using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Infrastructure.Persistence;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad
{
    public sealed class PermisosEfectivosService
        : IPermisosEfectivosService
    {
        private readonly ApplicationDbContext _context;

        // Caché limitada al alcance de la solicitud HTTP.
        private readonly Dictionary<Guid, IReadOnlySet<string>>
            _permisosPorUsuario = new();

        public PermisosEfectivosService(
            ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<IReadOnlySet<string>> ObtenerPermisosAsync(
            Guid usuarioId,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (usuarioId == Guid.Empty)
            {
                return new HashSet<string>(
                    StringComparer.Ordinal);
            }

            // 1. Reutilizar permisos consultados
            // durante la misma solicitud.

            if (_permisosPorUsuario.TryGetValue(
                    usuarioId,
                    out var permisosExistentes))
            {
                return permisosExistentes;
            }

            // 2. Permisos asignados directamente al funcionario.

            var permisosDirectos =
                from usuario in _context.Users.AsNoTracking()

                join claim in _context.UserClaims.AsNoTracking()
                    on usuario.Id equals claim.UserId

                where usuario.Id == usuarioId
                    && usuario.EstadoActivo
                    && claim.ClaimType == Permissions.ClaimType

                select new
                {
                    Tipo = claim.ClaimType,
                    Valor = claim.ClaimValue
                };

            // 3. Permisos heredados de los roles asignados.

            var permisosHeredados =
                from usuario in _context.Users.AsNoTracking()

                join usuarioRol in
                    _context.UserRoles.AsNoTracking()
                    on usuario.Id equals usuarioRol.UserId

                join claim in _context.RoleClaims.AsNoTracking()
                    on usuarioRol.RoleId equals claim.RoleId

                where usuario.Id == usuarioId
                    && usuario.EstadoActivo
                    && claim.ClaimType == Permissions.ClaimType

                select new
                {
                    Tipo = claim.ClaimType,
                    Valor = claim.ClaimValue
                };

            // 4. Obtener las concesiones en una consulta SQL.

            var concesiones = await permisosDirectos
                .Concat(permisosHeredados)
                .ToListAsync(cancellationToken);

            // 5. Validar contra el catálogo maestro.
            // La comparación final es exacta y distingue
            // mayúsculas de minúsculas.

            var permisosEfectivos = concesiones
                .Where(x => Permissions.EsValido(
                    x.Tipo,
                    x.Valor))
                .Select(x => x.Valor!)
                .ToHashSet(StringComparer.Ordinal);

            // 6. Conservar el resultado durante la solicitud.

            _permisosPorUsuario[usuarioId] =
                permisosEfectivos;

            return permisosEfectivos;
        }

        public async Task<bool> TienePermisoAsync(
            Guid usuarioId,
            string permiso,
            CancellationToken cancellationToken)
        {
            if (!Permissions.EsValido(
                    Permissions.ClaimType,
                    permiso))
            {
                return false;
            }

            var permisos = await ObtenerPermisosAsync(
                usuarioId,
                cancellationToken);

            return permisos.Contains(permiso);
        }
    }
}