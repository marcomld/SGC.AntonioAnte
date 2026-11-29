using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.API.Infrastructure
{
    public class GlobalExceptionHandler : IExceptionHandler
    {
        private readonly ILogger<GlobalExceptionHandler> _logger;

        public GlobalExceptionHandler(
            ILogger<GlobalExceptionHandler> logger)
        {
            _logger = logger;
        }

        public async ValueTask<bool> TryHandleAsync(
            HttpContext httpContext,
            Exception exception,
            CancellationToken cancellationToken)
        {
            if (httpContext.Response.HasStarted)
                return false;

            if (exception is OperationCanceledException &&
                httpContext.RequestAborted.IsCancellationRequested)
            {
                return false;
            }

            ErrorApiDto respuesta;

            switch (exception)
            {
                // =========================================
                // 423 - CUENTA BLOQUEADA
                // =========================================

                case LoginBloqueadoException bloqueo:

                    respuesta = new ErrorApiDto
                    {
                        Status = 423,

                        Codigo =
                            AuthErrorCodes.CuentaBloqueada,

                        Mensaje = bloqueo.Message,

                        CuentaBloqueada = true,

                        SegundosRestantes =
                            bloqueo.SegundosRestantes
                    };

                    httpContext.Response.Headers[
                        "Retry-After"] =
                            Math.Max(
                                1,
                                bloqueo.SegundosRestantes)
                            .ToString();

                    break;

                // =========================================
                // ERRORES CONTROLADOS DE AUTENTICACIÓN
                // =========================================

                case AuthException auth:

                    respuesta = new ErrorApiDto
                    {
                        Status = auth.StatusCode,

                        Codigo = auth.Codigo,

                        Mensaje = auth.Message
                    };

                    break;

                // =========================================
                // 400 - VALIDACIÓN
                // =========================================

                case ValidationException validacion:

                    var errores = validacion.Errors
                        .GroupBy(x => x.PropertyName)
                        .ToDictionary(
                            grupo => grupo.Key,
                            grupo => grupo
                                .Select(x => x.ErrorMessage)
                                .Distinct()
                                .ToArray());

                    respuesta = new ErrorApiDto
                    {
                        Status = 400,

                        Codigo =
                            AuthErrorCodes.ValidacionFallida,

                        Mensaje = validacion.Errors
                            .FirstOrDefault()?.ErrorMessage
                            ?? "Los datos proporcionados no son válidos.",

                        Errores = errores
                    };

                    break;

                // =========================================
                // 409 - CONCURRENCIA
                // =========================================

                case DbUpdateConcurrencyException:

                    respuesta = new ErrorApiDto
                    {
                        Status = 409,

                        Codigo =
                            AuthErrorCodes.ConflictoConcurrencia,

                        Mensaje =
                            "Otra operación modificó los datos. " +
                            "Intente nuevamente."
                    };

                    break;

                // =========================================
                // 500 - ERROR NO CONTROLADO
                // =========================================

                default:

                    respuesta = new ErrorApiDto
                    {
                        Status = 500,

                        Codigo =
                            AuthErrorCodes.ErrorInterno,

                        Mensaje =
                            "Ocurrió un error inesperado en el sistema."
                    };

                    break;
            }

            respuesta.TraceId =
                httpContext.TraceIdentifier;

            if (respuesta.Status >= 500)
            {
                _logger.LogError(
                    exception,
                    "Error interno del sistema. TraceId: {TraceId}",
                    respuesta.TraceId);
            }
            else
            {
                _logger.LogWarning(
                    "Solicitud rechazada. Status: {Status}, " +
                    "Codigo: {Codigo}, TraceId: {TraceId}",
                    respuesta.Status,
                    respuesta.Codigo,
                    respuesta.TraceId);
            }

            httpContext.Response.StatusCode =
                respuesta.Status;

            httpContext.Response.Headers[
                "Cache-Control"] = "no-store";

            if (respuesta.Status == 401)
            {
                httpContext.Response.Headers[
                    "WWW-Authenticate"] = "Bearer";
            }

            await httpContext.Response.WriteAsJsonAsync(
                respuesta,
                cancellationToken);

            return true;
        }
    }
}