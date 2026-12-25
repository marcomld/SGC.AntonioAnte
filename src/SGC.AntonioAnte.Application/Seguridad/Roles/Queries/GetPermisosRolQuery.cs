using SGC.AntonioAnte.Application.Seguridad.Roles.Policies;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles;

namespace SGC.AntonioAnte.Application.Seguridad.Roles.Queries;

public record GetPermisosRolQuery(Guid Id) : IRequest<List<PermissionDto>>;

public class GetPermisosRolQueryHandler : IRequestHandler<GetPermisosRolQuery, List<PermissionDto>>
{
    private readonly RoleManager<Rol> _roles;
    public GetPermisosRolQueryHandler(RoleManager<Rol> roleManager) => _roles = roleManager;

    public async Task<List<PermissionDto>> Handle(GetPermisosRolQuery request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var rol = await _roles.FindByIdAsync(request.Id.ToString());
        if (rol == null) return new List<PermissionDto>();

        var fijo = PermisosDelegables.EsRolFijo(rol.Name) ||
                   PermisosDelegables.EsRolFijo(rol.NormalizedName);
        var valores = (await _roles.GetClaimsAsync(rol))
            .Where(c => Permissions.EsValido(c.Type, c.Value))
            .Select(c => c.Value).ToHashSet(StringComparer.Ordinal);
        var institucionales = PermisosAdministrativos.Obtener(
            rol.Name == "SuperAdmin", rol.Name == "AdminSistemas")
            .ToHashSet(StringComparer.Ordinal);

        var matriz = Permissions.ObtenerCatalogoMaestro();
        foreach (var p in matriz)
        {
            var persistido = valores.Contains(p.ValorClaim);
            p.EsDirecto = persistido && !fijo && PermisosDelegables.EsDelegable(p.ValorClaim);
            p.TieneConcesionNoAplicada = persistido && !p.EsDirecto;
            p.EstaActivo = p.EsDirecto || institucionales.Contains(p.ValorClaim);
            // Contribución del rol; no representa una sesión individual.
            p.EsEfectivo = p.EstaActivo;
        }
        var version = VersionMatriz.Calcular(rol.Id, rol.ConcurrencyStamp, valores);
        foreach (var fila in matriz) fila.VersionMatriz = version;
        return matriz;
    }
}
