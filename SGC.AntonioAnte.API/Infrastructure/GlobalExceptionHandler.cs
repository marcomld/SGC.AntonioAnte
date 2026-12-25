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

namespace SGC.AntonioAnte.API.Infrastructure;
public class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;
    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) => _logger = logger;
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (httpContext.Response.HasStarted) return false;
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested) return false;
        ErrorApiDto respuesta;
        switch (exception)
        {
            case LoginBloqueadoException bloqueo:
                respuesta = new ErrorApiDto { Status = 423, Codigo = AuthErrorCodes.CuentaBloqueada,
                    Mensaje = bloqueo.Message, CuentaBloqueada = true, SegundosRestantes = bloqueo.SegundosRestantes };
                httpContext.Response.Headers["Retry-After"] = Math.Max(1, bloqueo.SegundosRestantes).ToString();
                break;
            case AuthException auth:
                respuesta = new ErrorApiDto { Status = auth.StatusCode, Codigo = auth.Codigo, Mensaje = auth.Message };
                break;
            case ValidationException validacion:
                respuesta = new ErrorApiDto { Status = 400, Codigo = AuthErrorCodes.ValidacionFallida,
                    Mensaje = validacion.Errors.FirstOrDefault()?.ErrorMessage ?? "Los datos proporcionados no son válidos.",
                    Errores = validacion.Errors.GroupBy(x => x.PropertyName)
                        .ToDictionary(g => g.Key, g => g.Select(x => x.ErrorMessage).Distinct().ToArray()) };
                break;
            case DbUpdateConcurrencyException:
                respuesta = new ErrorApiDto { Status = 409, Codigo = AuthErrorCodes.ConflictoConcurrencia,
                    Mensaje = "Otra operación modificó los datos. Intente nuevamente." };
                break;
            default:
                respuesta = new ErrorApiDto { Status = 500, Codigo = AuthErrorCodes.ErrorInterno,
                    Mensaje = "Ocurrió un error inesperado en el sistema." };
                break;
        }
        respuesta.TraceId = httpContext.TraceIdentifier;
        // No registrar objetos de excepción, mensajes técnicos, stack traces ni datos de solicitudes.
        var nivel = respuesta.Status >= 500 ? LogLevel.Error : LogLevel.Warning;
        _logger.Log(nivel, "Solicitud no completada. Status: {Status}, Codigo: {Codigo}, Tipo: {Tipo}, TraceId: {TraceId}",
            respuesta.Status, AuditDetail.Limitar(respuesta.Codigo, 100),
            exception.GetType().Name, AuditDetail.Limitar(respuesta.TraceId, 128));
        httpContext.Response.StatusCode = respuesta.Status;
        httpContext.Response.Headers["Cache-Control"] = "no-store";
        if (respuesta.Status == 401) httpContext.Response.Headers["WWW-Authenticate"] = "Bearer";
        await httpContext.Response.WriteAsJsonAsync(respuesta, cancellationToken);
        return true;
    }
}
