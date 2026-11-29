using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System;
using System.Linq;

namespace SGC.AntonioAnte.API.Infrastructure.Security
{
    [AttributeUsage(
        AttributeTargets.Method |
        AttributeTargets.Class)]
    public class RequireTrustedAuthRequestAttribute
        : Attribute, IAuthorizationFilter
    {
        public const string HeaderName =
            "X-SGC-Auth";

        public void OnAuthorization(
            AuthorizationFilterContext context)
        {
            var request =
                context.HttpContext.Request;

            var settings =
                context.HttpContext.RequestServices
                    .GetRequiredService<
                        IOptions<AuthRequestSecuritySettings>>()
                    .Value;

            var tieneHeader =
                request.Headers.TryGetValue(
                    HeaderName,
                    out var header)
                && header.Count == 1
                && header[0] == "1";

            if (!tieneHeader)
            {
                Rechazar(context);
                return;
            }

            var tieneOrigen =
                request.Headers.TryGetValue(
                    "Origin",
                    out var origin)
                && origin.Count == 1;

            if (!tieneOrigen)
            {
                Rechazar(context);
                return;
            }

            var origen = origin.ToString();

            var origenPermitido =
                settings.AllowedOrigins.Any(x =>
                    string.Equals(
                        x,
                        origen,
                        StringComparison.OrdinalIgnoreCase));

            if (!origenPermitido)
            {
                Rechazar(context);
            }
        }

        private static void Rechazar(
            AuthorizationFilterContext context)
        {
            context.Result = new ObjectResult(
                new ErrorApiDto
                {
                    Status = 403,

                    Codigo =
                        AuthErrorCodes.SolicitudNoConfiable,

                    Mensaje =
                        "El origen de la solicitud no está autorizado.",

                    TraceId =
                        context.HttpContext.TraceIdentifier
                })
            {
                StatusCode = 403
            };
        }
    }
}