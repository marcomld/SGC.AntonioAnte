using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using SGC.AntonioAnte.Shared.Constants;

namespace SGC.AntonioAnte.Client.Infrastructure.Security.Authorization;

public static class AutorizacionClienteExtensions
{
    public static IServiceCollection AddSgcClientAuthorization(this IServiceCollection services)
    {
        services.AddAuthorizationCore(options =>
        {
            foreach (var permiso in Permissions.ObtenerCatalogoMaestro())
            {
                options.AddPolicy(permiso.ValorClaim, policy =>
                {
                    policy.RequireAuthenticatedUser();
                    policy.AddRequirements(new PermisoClienteRequirement(permiso.ValorClaim));
                });
            }
        });

        services.AddScoped<PermisosCliente>();
        services.AddScoped<IAuthorizationHandler, PermisoClienteHandler>();
        return services;
    }
}
