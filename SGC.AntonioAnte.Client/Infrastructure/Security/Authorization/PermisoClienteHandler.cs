using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;

namespace SGC.AntonioAnte.Client.Infrastructure.Security.Authorization;

public sealed class PermisoClienteHandler : AuthorizationHandler<PermisoClienteRequirement>
{
    private readonly PermisosCliente _permisos;
    public PermisoClienteHandler(PermisosCliente permisos) => _permisos = permisos;

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, PermisoClienteRequirement requirement)
    {
        if (await _permisos.TienePermisoAsync(context.User, requirement.Permiso))
            context.Succeed(requirement);
    }
}
