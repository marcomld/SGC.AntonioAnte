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

public record GetPermisosUsuarioQuery(Guid Id) : IRequest<List<PermissionDto>>;

public class GetPermisosUsuarioQueryHandler : IRequestHandler<GetPermisosUsuarioQuery, List<PermissionDto>>
{
    private readonly RoleManager<Rol> _roles;
    private readonly UserManager<Usuario> _usuarios;
    public GetPermisosUsuarioQueryHandler(UserManager<Usuario> userManager, RoleManager<Rol> roleManager)
    {
        _usuarios = userManager;
        _roles = roleManager;
    }

    public async Task<List<PermissionDto>> Handle(GetPermisosUsuarioQuery request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var usuario = await _usuarios.FindByIdAsync(request.Id.ToString());
        if (usuario == null) return new List<PermissionDto>();

        var matriz = Permissions.ObtenerCatalogoMaestro();
        var indice = matriz.ToDictionary(p => p.ValorClaim, StringComparer.Ordinal);
        foreach (var c in await _usuarios.GetClaimsAsync(usuario))
            if (Permissions.EsValido(c.Type, c.Value)) indice[c.Value].EsDirecto = true;

        var nombres = await _usuarios.GetRolesAsync(usuario);
        foreach (var nombre in nombres.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rol = await _roles.FindByNameAsync(nombre);
            if (rol == null) return new List<PermissionDto>();
            foreach (var valor in (await _roles.GetClaimsAsync(rol))
                .Where(c => Permissions.EsValido(c.Type, c.Value))
                .Select(c => c.Value).Distinct(StringComparer.Ordinal))
                indice[valor].RolesOrigen.Add(nombre);
        }

        foreach (var p in matriz)
        {
            p.EsHeredadoDeRol = p.RolesOrigen.Count > 0;
            p.NombreRolOrigen = p.EsHeredadoDeRol ? string.Join(", ", p.RolesOrigen) : null;
            p.EstaActivo = p.EsDirecto || p.EsHeredadoDeRol;
        }
        return matriz;
    }
}
