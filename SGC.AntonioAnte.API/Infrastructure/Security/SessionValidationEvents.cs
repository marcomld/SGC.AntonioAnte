using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.API.Infrastructure.Security
{
    public class SessionValidationEvents : JwtBearerEvents
    {
        private readonly ISesionService _sesionService;

        private const string ErrorContextKey =
            "SGC_AUTH_ERROR_CODE";

        public SessionValidationEvents(
            ISesionService sesionService)
        {
            _sesionService = sesionService;
        }

        public override async Task TokenValidated(
            TokenValidatedContext context)
        {
            var principal = context.Principal;

            var usuarioId =
                principal?.FindFirstValue("sub")
                ?? principal?.FindFirstValue(
                    ClaimTypes.NameIdentifier);

            var sesionId =
                principal?.FindFirstValue("sid");

            if (!Guid.TryParse(
                    usuarioId,
                    out var usuarioGuid) ||
                !Guid.TryParse(
                    sesionId,
                    out var sesionGuid))
            {
                context.HttpContext.Items[
                    ErrorContextKey] =
                        AuthErrorCodes.TokenInvalido;

                context.Fail(
                    "El token no contiene una sesión válida.");

                return;
            }

            var sesionValida =
                await _sesionService.ValidarSesionAsync(
                    usuarioGuid,
                    sesionGuid,
                    context.HttpContext.RequestAborted);

            if (!sesionValida)
            {
                context.HttpContext.Items[
                    ErrorContextKey] =
                        AuthErrorCodes.SesionRevocada;

                context.Fail(
                    "La sesión no se encuentra autorizada.");
            }
        }

        public override async Task Challenge(
            JwtBearerChallengeContext context)
        {
            context.HandleResponse();

            if (context.Response.HasStarted)
                return;

            var codigo =
                context.HttpContext.Items.TryGetValue(
                    ErrorContextKey,
                    out var valor)
                    ? valor?.ToString()
                    : AuthErrorCodes.TokenInvalido;

            context.Response.StatusCode = 401;

            context.Response.Headers["WWW-Authenticate"] =
                "Bearer";

            context.Response.Headers["Cache-Control"] =
                "no-store";

            await context.Response.WriteAsJsonAsync(
                new ErrorApiDto
                {
                    Status = 401,

                    Codigo = codigo
                        ?? AuthErrorCodes.TokenInvalido,

                    Mensaje =
                        "La sesión no es válida o ha expirado.",

                    TraceId =
                        context.HttpContext.TraceIdentifier
                },
                context.HttpContext.RequestAborted);
        }

        public override async Task Forbidden(
            ForbiddenContext context)
        {
            if (context.Response.HasStarted)
                return;

            context.Response.StatusCode = 403;

            context.Response.Headers["Cache-Control"] =
                "no-store";

            await context.Response.WriteAsJsonAsync(
                new ErrorApiDto
                {
                    Status = 403,

                    Codigo =
                        AuthErrorCodes.AccesoDenegado,

                    Mensaje =
                        "No posee los permisos necesarios para realizar esta operación.",

                    TraceId =
                        context.HttpContext.TraceIdentifier
                },
                context.HttpContext.RequestAborted);
        }
    }
}