using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.API.Infrastructure.Security.Authorization
{
    public sealed class PermissionHandler
        : AuthorizationHandler<PermissionRequirement>
    {
        private readonly IPermisosEfectivosService
            _permisosService;

        private readonly IHttpContextAccessor
            _httpContextAccessor;

        public PermissionHandler(
            IPermisosEfectivosService permisosService,
            IHttpContextAccessor httpContextAccessor)
        {
            _permisosService = permisosService;
            _httpContextAccessor = httpContextAccessor;
        }

        protected override async Task HandleRequirementAsync(
            AuthorizationHandlerContext context,
            PermissionRequirement requirement)
        {
            // 1. Exigir una identidad autenticada.

            if (context.User.Identity?.IsAuthenticated != true)
            {
                return;
            }

            // 2. Obtener el identificador del funcionario.

            var identificador = context.User
                .FindFirst(ClaimTypes.NameIdentifier)?
                .Value;

            if (!Guid.TryParse(
                    identificador,
                    out var usuarioId) ||
                usuarioId == Guid.Empty)
            {
                context.Fail();
                return;
            }

            // 3. Obtener el token de cancelación HTTP.

            var cancellationToken =
                _httpContextAccessor.HttpContext?
                    .RequestAborted
                ?? CancellationToken.None;

            // 4. Consultar los permisos efectivos.

            var autorizado = await _permisosService
                .TienePermisoAsync(
                    usuarioId,
                    requirement.Permiso,
                    cancellationToken);

            // 5. Resolver el requisito de autorización.

            if (autorizado)
            {
                context.Succeed(requirement);
                return;
            }

            context.Fail();
        }
    }
}