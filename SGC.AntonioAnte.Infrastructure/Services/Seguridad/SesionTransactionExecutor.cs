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

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad
{
    public class SesionTransactionExecutor :
        ISesionTransactionExecutor,
        ISecurityTransactionExecutor
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly SessionSettings _settings;

        public SesionTransactionExecutor(
            IServiceScopeFactory scopeFactory,
            IOptions<SessionSettings> settings)
        {
            _scopeFactory = scopeFactory;
            _settings = settings.Value;
        }

        // =====================================================
        // 1. CONTRATO EXISTENTE DE SESIONES
        // =====================================================

        public Task<T> ExecuteAsync<T>(
            Guid usuarioId,
            Func<ApplicationDbContext,
                 CancellationToken,
                 Task<T>> operacion,
            CancellationToken cancellationToken)
        {
            return EjecutarInternamenteAsync(
                usuarioId,
                (context, provider, ct) =>
                    operacion(context, ct),
                cancellationToken);
        }

        // =====================================================
        // 2. CONTRATO DE OPERACIONES DE SEGURIDAD
        // =====================================================

        Task<T> ISecurityTransactionExecutor.ExecuteAsync<T>(
            Guid usuarioId,
            Func<
                IApplicationDbContext,
                UserManager<Usuario>,
                CancellationToken,
                Task<T>> operacion,
            CancellationToken cancellationToken)
        {
            return EjecutarInternamenteAsync(
                usuarioId,
                (context, provider, ct) =>
                {
                    var userManager = provider
                        .GetRequiredService<UserManager<Usuario>>();

                    return operacion(
                        context,
                        userManager,
                        ct);
                },
                cancellationToken);
        }

        // =====================================================
        // 3. EJECUCIÓN TRANSACCIONAL COMPARTIDA
        // =====================================================

        private async Task<T> EjecutarInternamenteAsync<T>(
            Guid usuarioId,
            Func<
                ApplicationDbContext,
                IServiceProvider,
                CancellationToken,
                Task<T>> operacion,
            CancellationToken cancellationToken)
        {
            await using var strategyScope =
                _scopeFactory.CreateAsyncScope();

            var strategyContext =
                strategyScope.ServiceProvider
                    .GetRequiredService<ApplicationDbContext>();

            var strategy =
                strategyContext.Database
                    .CreateExecutionStrategy();

            return await strategy.ExecuteAsync(
                async () =>
                {
                    cancellationToken
                        .ThrowIfCancellationRequested();

                    await using var scope =
                        _scopeFactory.CreateAsyncScope();

                    var provider = scope.ServiceProvider;

                    var context = provider
                        .GetRequiredService<ApplicationDbContext>();

                    await using var transaction =
                        await context.Database
                            .BeginTransactionAsync(
                                IsolationLevel.ReadCommitted,
                                cancellationToken);

                    await AdquirirBloqueoAsync(
                        context,
                        usuarioId,
                        cancellationToken);

                    var resultado = await operacion(
                        context,
                        provider,
                        cancellationToken);

                    await context.SaveChangesAsync(
                        cancellationToken);

                    await transaction.CommitAsync(
                        cancellationToken);

                    return resultado;
                });
        }

        // =====================================================
        // 4. BLOQUEO TRANSACCIONAL POR USUARIO
        // =====================================================

        private async Task AdquirirBloqueoAsync(
            ApplicationDbContext context,
            Guid usuarioId,
            CancellationToken cancellationToken)
        {
            var connection =
                context.Database.GetDbConnection();

            await using var command =
                connection.CreateCommand();

            command.Transaction = context.Database
                .CurrentTransaction!
                .GetDbTransaction();

            command.CommandText = @"
                DECLARE @Resultado INT;

                EXEC @Resultado = sp_getapplock
                    @Resource = @Recurso,
                    @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction',
                    @LockTimeout = @TiempoEspera;

                SELECT @Resultado;";

            var recurso = command.CreateParameter();

            recurso.ParameterName = "@Recurso";

            recurso.Value =
                $"SGC:SESSION:{usuarioId:D}";

            command.Parameters.Add(recurso);

            var timeout = command.CreateParameter();

            timeout.ParameterName = "@TiempoEspera";

            timeout.Value =
                _settings.TransactionLockTimeoutSeconds
                * 1000;

            command.Parameters.Add(timeout);

            command.CommandTimeout =
                _settings.TransactionLockTimeoutSeconds
                + 5;

            var resultado =
                await command.ExecuteScalarAsync(
                    cancellationToken);

            if (resultado == null ||
                resultado == DBNull.Value ||
                Convert.ToInt32(resultado) < 0)
            {
                throw new AuthException(
                    AuthErrorCodes.ConflictoConcurrencia,
                    "No se pudo completar la operación de seguridad. " +
                    "Intente nuevamente.",
                    409);
            }
        }
    }
}