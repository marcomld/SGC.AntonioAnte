using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components.Authorization;

namespace SGC.AntonioAnte.Client.Infrastructure.Security.Authorization;

// Snapshot para la UI; el servidor valida de nuevo cada operación.
public sealed class AccesosPagina
{
    public static AccesosPagina Vacio { get; } = new(null, false, false,
        new HashSet<string>(StringComparer.Ordinal));

    private readonly IReadOnlySet<string> _permisos;
    public Guid? UsuarioId { get; }
    public bool EsSuperAdmin { get; }
    public bool EsAdminSistemas { get; }
    public bool EsAdministrador => EsSuperAdmin || EsAdminSistemas;

    private AccesosPagina(Guid? usuarioId, bool principal, bool operativo,
        IReadOnlySet<string> permisos)
    {
        UsuarioId = usuarioId;
        EsSuperAdmin = principal;
        EsAdminSistemas = operativo;
        _permisos = permisos;
    }

    public bool Tiene(string permiso) => _permisos.Contains(permiso);
    public bool Administrar(string permiso) => EsAdministrador && Tiene(permiso);
    public bool Principal(string permiso) => EsSuperAdmin && Tiene(permiso);

    public static async Task<AccesosPagina> ConsultarAsync(
        AuthenticationStateProvider provider, PermisosCliente servicio)
    {
        var usuario = (await provider.GetAuthenticationStateAsync()).User;
        if (usuario.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(usuario.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ||
            id == Guid.Empty)
            return Vacio;
        var permisos = await servicio.ObtenerPermisosAsync(usuario);
        return new AccesosPagina(id, usuario.IsInRole("SuperAdmin"),
            usuario.IsInRole("AdminSistemas"), permisos);
    }
}
