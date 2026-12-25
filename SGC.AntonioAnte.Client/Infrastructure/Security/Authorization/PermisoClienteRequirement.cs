using Microsoft.AspNetCore.Authorization;

namespace SGC.AntonioAnte.Client.Infrastructure.Security.Authorization;

public sealed class PermisoClienteRequirement : IAuthorizationRequirement
{
    public string Permiso { get; }
    public PermisoClienteRequirement(string permiso) => Permiso = permiso;
}
