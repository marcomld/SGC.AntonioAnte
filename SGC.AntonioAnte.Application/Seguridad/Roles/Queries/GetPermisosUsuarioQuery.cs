using SGC.AntonioAnte.Application.Seguridad.Roles.Policies;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles;

namespace SGC.AntonioAnte.Application.Seguridad.Roles.Queries;

public record GetPermisosUsuarioQuery(Guid Id) : IRequest<List<PermissionDto>>;

public class GetPermisosUsuarioQueryHandler : IRequestHandler<GetPermisosUsuarioQuery, List<PermissionDto>>
{
    private readonly RoleManager<Rol> _roles;
    private readonly UserManager<Usuario> _usuarios;
    private readonly IPermisosEfectivosService _efectivos;

    public GetPermisosUsuarioQueryHandler(UserManager<Usuario> userManager, RoleManager<Rol> roleManager,
        IPermisosEfectivosService efectivos)
    {
        _usuarios = userManager;
        _roles = roleManager;
        _efectivos = efectivos;
    }

    public async Task<List<PermissionDto>> Handle(GetPermisosUsuarioQuery request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var usuario = await _usuarios.FindByIdAsync(request.Id.ToString());
        if (usuario == null) return new List<PermissionDto>();

        var roles = new List<Rol>();
        foreach (var nombre in (await _usuarios.GetRolesAsync(usuario))
            .Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rol = await _roles.FindByNameAsync(nombre);
            if (rol?.Name == null) return new List<PermissionDto>();
            roles.Add(rol);
        }

        var principal = roles.Any(r => r.Name == "SuperAdmin");
        var operativo = roles.Any(r => r.Name == "AdminSistemas");
        var matriz = Permissions.ObtenerCatalogoMaestro();
        var indice = matriz.ToDictionary(p => p.ValorClaim, StringComparer.Ordinal);

        foreach (var c in await _usuarios.GetClaimsAsync(usuario))
        {
            if (!Permissions.EsValido(c.Type, c.Value)) continue;
            if (PermisosDelegables.EsAplicableAUsuario(c.Value, principal, operativo))
                indice[c.Value].EsDirecto = true;
            else
                indice[c.Value].TieneConcesionNoAplicada = true;
        }

        foreach (var rol in roles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fijo = PermisosDelegables.EsRolFijo(rol.Name) ||
                       PermisosDelegables.EsRolFijo(rol.NormalizedName);
            foreach (var valor in PermisosAdministrativos.Obtener(
                rol.Name == "SuperAdmin", rol.Name == "AdminSistemas"))
                indice[valor].RolesOrigen.Add(rol.Name!);

            foreach (var valor in (await _roles.GetClaimsAsync(rol))
                .Where(c => Permissions.EsValido(c.Type, c.Value))
                .Select(c => c.Value).Distinct(StringComparer.Ordinal))
            {
                if (!fijo && PermisosDelegables.EsAplicableAUsuario(valor, principal, operativo))
                    indice[valor].RolesOrigen.Add(rol.Name!);
                else
                    indice[valor].TieneConcesionNoAplicada = true;
            }
        }

        var efectivos = await _efectivos.ObtenerPermisosAsync(request.Id, cancellationToken);
        foreach (var p in matriz)
        {
            p.EsHeredadoDeRol = p.RolesOrigen.Count > 0;
            p.NombreRolOrigen = p.EsHeredadoDeRol ? string.Join(", ", p.RolesOrigen) : null;
            p.EstaActivo = p.EsDirecto || p.EsHeredadoDeRol;
            p.EsEfectivo = efectivos.Contains(p.ValorClaim);
        }
        // Ante una lectura concurrente incoherente, no presentar una matriz editable.
        if (matriz.Any(p => p.EsEfectivo && !p.EstaActivo))
            return new List<PermissionDto>();
        var version = VersionMatriz.Calcular(usuario.Id, usuario.ConcurrencyStamp,
            matriz.Where(p => p.EsDirecto).Select(p => p.ValorClaim),
            matriz.Where(p => p.EsHeredadoDeRol).Select(p => p.ValorClaim));
        foreach (var fila in matriz) fila.VersionMatriz = version;
        return matriz;
    }
}
