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
        ISecurityTransactionExecutor,
        IAuthorizationTransactionExecutor
    {
        private const string AuthorizationLock =
            "SGC:AUTHORIZATION";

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
        // 1. OPERACIONES DE SESIONES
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
                false,
                (context, provider, ct) =>
                    operacion(context, ct),
                cancellationToken);
        }

        // =====================================================
        // 2. OPERACIONES DE SEGURIDAD POR USUARIO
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
                false,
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
        // 3. OPERACIONES ADMINISTRATIVAS DE AUTORIZACIÓN
        // =====================================================

        Task<T> IAuthorizationTransactionExecutor.ExecuteAsync<T>(
            Func<
                IApplicationDbContext,
                UserManager<Usuario>,
                RoleManager<Rol>,
                CancellationToken,
                Task<T>> operacion,
            CancellationToken cancellationToken)
        {
            return EjecutarInternamenteAsync(
                null,
                true,
                (context, provider, ct) =>
                {
                    var userManager = provider
                        .GetRequiredService<UserManager<Usuario>>();

                    var roleManager = provider
                        .GetRequiredService<RoleManager<Rol>>();

                    return operacion(
                        context,
                        userManager,
                        roleManager,
                        ct);
                },
                cancellationToken);
        }

        // =====================================================
        // 4. EJECUCIÓN TRANSACCIONAL COMPARTIDA
        // =====================================================

        private async Task<T> EjecutarInternamenteAsync<T>(
            Guid? usuarioId,
            bool autorizacionExclusiva,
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

            return await strategy.ExecuteAsync(async () =>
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

                // PRIMERO: bloqueo general de autorización.

                await AdquirirBloqueoAsync(
                    context,
                    AuthorizationLock,
                    autorizacionExclusiva
                        ? "Exclusive"
                        : "Shared",
                    cancellationToken);

                // SEGUNDO: bloqueo individual, si corresponde.

                if (usuarioId.HasValue)
                {
                    await AdquirirBloqueoAsync(
                        context,
                        $"SGC:SESSION:{usuarioId.Value:D}",
                        "Exclusive",
                        cancellationToken);
                }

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
        // 5. BLOQUEOS SQL SERVER
        // =====================================================

        private async Task AdquirirBloqueoAsync(
            ApplicationDbContext context,
            string recurso,
            string modo,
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
                    @LockMode = @Modo,
                    @LockOwner = 'Transaction',
                    @LockTimeout = @TiempoEspera;

                SELECT @Resultado;";

            var parametroRecurso =
                command.CreateParameter();

            parametroRecurso.ParameterName =
                "@Recurso";

            parametroRecurso.Value = recurso;

            command.Parameters.Add(
                parametroRecurso);

            var parametroModo =
                command.CreateParameter();

            parametroModo.ParameterName = "@Modo";

            parametroModo.Value = modo;

            command.Parameters.Add(parametroModo);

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