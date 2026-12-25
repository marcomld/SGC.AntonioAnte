using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Usuarios.Policies
{
    internal static class AdministracionFuncionarioPolicy
    {
        public static async Task<Usuario> ExigirActorAsync(IApplicationDbContext context,
            UserManager<Usuario> manager, ICurrentUserService current, CancellationToken ct)
        {
            var id = current.UsuarioIdGuid;
            var sid = current.SesionId;
            if (!id.HasValue || !sid.HasValue)
                throw new AuthException(AuthErrorCodes.TokenInvalido, "No existe una identidad autenticada.", 401);
            var actor = await manager.FindByIdAsync(id.Value.ToString());
            if (actor == null || !actor.EstadoActivo || !actor.EmailConfirmed ||
                string.IsNullOrWhiteSpace(actor.Email) || string.IsNullOrWhiteSpace(actor.SecurityStamp) ||
                !await manager.HasPasswordAsync(actor) || await manager.IsLockedOutAsync(actor))
                throw new AuthException(AuthErrorCodes.AccesoDenegado, "La cuenta administrativa no está autorizada.", 403);
            var ahora = DateTime.UtcNow;
            if (!await context.SesionesUsuario.AsNoTracking().AnyAsync(s => s.Id == sid.Value &&
                s.UsuarioId == id.Value && s.FechaRevocacion == null && s.FechaExpiracion > ahora &&
                s.SecurityStamp == actor.SecurityStamp, ct))
                throw new AuthException(AuthErrorCodes.SesionRevocada, "La sesión administrativa no es válida.", 401);
            if (!await manager.IsInRoleAsync(actor, "SuperAdmin") && !await manager.IsInRoleAsync(actor, "AdminSistemas"))
                throw new AuthException(AuthErrorCodes.AccesoDenegado, "No posee autorización para administrar funcionarios.", 403);
            return actor;
        }
        // Evalúa los permisos administrativos con la membresía actual en Identity.
        public static async Task ExigirPermisosAsync(UserManager<Usuario> manager, Usuario actor,
            params string[] permisos)
        {
            var principal = await manager.IsInRoleAsync(actor, "SuperAdmin");
            var operativo = await manager.IsInRoleAsync(actor, "AdminSistemas");

            foreach (var permiso in permisos)
            {
                if (!PermisosAdministrativos.Concede(principal, operativo, permiso))
                    throw new AuthException(AuthErrorCodes.AccesoDenegado,
                        "No posee autorización para realizar esta operación administrativa.", 403);
            }
        }
    }
}
