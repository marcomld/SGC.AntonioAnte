using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using SGC.AntonioAnte.Shared.Constants;

namespace SGC.AntonioAnte.API.Infrastructure.Security.Authorization
{
    public static class AuthorizationExtensions
    {
        public static IServiceCollection
            AddSgcAuthorization(
                this IServiceCollection services)
        {
            services.AddScoped<
                IAuthorizationHandler,
                PermissionHandler>();

            services.AddAuthorization(options =>
            {
                var catalogo =
                    Permissions.ObtenerCatalogoMaestro();

                foreach (var permiso in catalogo)
                {
                    options.AddPolicy(
                        permiso.ValorClaim,
                        policy =>
                        {
                            policy.AddAuthenticationSchemes(
                                JwtBearerDefaults
                                    .AuthenticationScheme);

                            policy.RequireAuthenticatedUser();

                            policy.AddRequirements(
                                new PermissionRequirement(
                                    permiso.ValorClaim));
                        });
                }
            });

            return services;
        }
    }
}