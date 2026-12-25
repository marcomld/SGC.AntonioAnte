using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Settings;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Infrastructure.Persistence;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Data;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad;

public class SesionTransactionExecutor : ISesionTransactionExecutor, ISecurityTransactionExecutor, IAuthorizationTransactionExecutor
{
    private const string AuthorizationLock = "SGC:AUTHORIZATION";
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly SessionSettings _settings;
    public SesionTransactionExecutor(IServiceScopeFactory scopeFactory, IOptions<SessionSettings> settings)
    {
        _scopeFactory = scopeFactory; _settings = settings.Value;
    }

    public Task<T> ExecuteAsync<T>(Guid usuarioId, Func<ApplicationDbContext, CancellationToken, Task<T>> operacion,
        CancellationToken cancellationToken)
        => EjecutarInternamenteAsync(usuarioId, false, (context, provider, ct) => operacion(context, ct), cancellationToken);

    Task<T> ISecurityTransactionExecutor.ExecuteAsync<T>(Guid usuarioId,
        Func<IApplicationDbContext, UserManager<Usuario>, CancellationToken, Task<T>> operacion, CancellationToken cancellationToken)
        => EjecutarInternamenteAsync(usuarioId, false, (context, provider, ct) =>
            operacion(context, provider.GetRequiredService<UserManager<Usuario>>(), ct), cancellationToken);

    Task<T> IAuthorizationTransactionExecutor.ExecuteAsync<T>(
        Func<IApplicationDbContext, UserManager<Usuario>, RoleManager<Rol>, CancellationToken, Task<T>> operacion,
        CancellationToken cancellationToken)
        => EjecutarInternamenteAsync(null, true, (context, provider, ct) =>
            operacion(context, provider.GetRequiredService<UserManager<Usuario>>(),
                provider.GetRequiredService<RoleManager<Rol>>(), ct), cancellationToken);

    private async Task<T> EjecutarInternamenteAsync<T>(Guid? usuarioId, bool autorizacionExclusiva,
        Func<ApplicationDbContext, IServiceProvider, CancellationToken, Task<T>> operacion, CancellationToken cancellationToken)
    {
        await using var strategyScope = _scopeFactory.CreateAsyncScope();
        var strategy = strategyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.CreateExecutionStrategy();
        var commitIniciado = false;

        try
        {
            return await strategy.ExecuteAsync(async ct =>
            {
                // No repetir una mutación cuyo commit pudiera haber sido confirmado.
                if (commitIniciado) throw CommitNoConfirmado();
                ct.ThrowIfCancellationRequested();
                await using var scope = _scopeFactory.CreateAsyncScope();
                var provider = scope.ServiceProvider;
                var context = provider.GetRequiredService<ApplicationDbContext>();
                await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

                await AdquirirBloqueoAsync(context, AuthorizationLock, autorizacionExclusiva ? "Exclusive" : "Shared", ct);
                if (usuarioId.HasValue)
                    await AdquirirBloqueoAsync(context, $"SGC:SESSION:{usuarioId.Value:D}", "Exclusive", ct);

                var resultado = await operacion(context, provider, ct);
                await context.SaveChangesAsync(ct);
                ct.ThrowIfCancellationRequested();
                commitIniciado = true;
                await transaction.CommitAsync(ct);
                return resultado;
            }, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) when (commitIniciado) { throw CommitNoConfirmado(); }
    }

    private static AuthException CommitNoConfirmado() => new(
        "OPERACION_NO_CONFIRMADA",
        "No se pudo confirmar el resultado de la operación. Consulte el estado antes de volver a intentarlo.", 503);

    private async Task AdquirirBloqueoAsync(ApplicationDbContext context, string recurso, string modo, CancellationToken ct)
    {
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.Transaction = context.Database.CurrentTransaction!.GetDbTransaction();
        command.CommandText = @"
            DECLARE @Resultado INT;
            EXEC @Resultado = sp_getapplock
                @Resource = @Recurso,
                @LockMode = @Modo,
                @LockOwner = 'Transaction',
                @LockTimeout = @TiempoEspera;
            SELECT @Resultado;";
        void Parametro(string nombre, object valor)
        {
            var p = command.CreateParameter(); p.ParameterName = nombre; p.Value = valor; command.Parameters.Add(p);
        }
        Parametro("@Recurso", recurso);
        Parametro("@Modo", modo);
        Parametro("@TiempoEspera", checked(_settings.TransactionLockTimeoutSeconds * 1000));
        command.CommandTimeout = checked(_settings.TransactionLockTimeoutSeconds + 5);
        var resultado = await command.ExecuteScalarAsync(ct);
        ct.ThrowIfCancellationRequested();
        if (resultado == null || resultado == DBNull.Value || Convert.ToInt32(resultado) < 0)
            throw new AuthException(AuthErrorCodes.ConflictoConcurrencia,
                "No se pudo completar la operación de seguridad. Intente nuevamente.", 409);
    }
}
