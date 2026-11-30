using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Settings;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.API.Infrastructure.BackgroundServices
{
    public class SeguridadMaintenanceWorker
        : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;

        private readonly ILogger<SeguridadMaintenanceWorker>
            _logger;

        private readonly SeguridadMaintenanceSettings
            _settings;

        public SeguridadMaintenanceWorker(
            IServiceScopeFactory scopeFactory,
            ILogger<SeguridadMaintenanceWorker> logger,
            IOptions<SeguridadMaintenanceSettings> settings)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
            _settings = settings.Value;
        }

        protected override async Task ExecuteAsync(
            CancellationToken stoppingToken)
        {
            if (!_settings.Enabled)
            {
                _logger.LogInformation(
                    "Mantenimiento de seguridad deshabilitado.");

                return;
            }

            _logger.LogInformation(
                "Servicio de mantenimiento de seguridad iniciado. " +
                "Intervalo: {Intervalo} minutos.",
                _settings.IntervalMinutes);

            try
            {
                using var timer = new PeriodicTimer(
                    TimeSpan.FromMinutes(
                        _settings.IntervalMinutes));

                // Ejecutar una primera limpieza
                // después de iniciar la API.

                await EjecutarMantenimientoAsync(
                    stoppingToken);

                // Continuar con las ejecuciones periódicas.

                while (await timer.WaitForNextTickAsync(
                    stoppingToken))
                {
                    await EjecutarMantenimientoAsync(
                        stoppingToken);
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                // Apagado normal de la aplicación.
            }
            finally
            {
                _logger.LogInformation(
                    "Servicio de mantenimiento de seguridad detenido.");
            }
        }

        private async Task EjecutarMantenimientoAsync(
            CancellationToken cancellationToken)
        {
            try
            {
                await using var scope =
                    _scopeFactory.CreateAsyncScope();

                var service = scope.ServiceProvider
                    .GetRequiredService<
                        ISeguridadMaintenanceService>();

                var resultado = await service.EjecutarAsync(
                    cancellationToken);

                if (!resultado.TieneCambios)
                {
                    _logger.LogDebug(
                        "Mantenimiento completado sin cambios.");

                    return;
                }

                _logger.LogInformation(
                    "Mantenimiento de seguridad completado. " +
                    "Tokens: {Tokens}. " +
                    "Sesiones: {Sesiones}. " +
                    "OTP: {Otp}. " +
                    "ResetTokens: {ResetTokens}. " +
                    "Recuperaciones: {Recuperaciones}.",

                    resultado.RefreshTokensEliminados,

                    resultado.SesionesEliminadas,

                    resultado.OtpInvalidados,

                    resultado.ResetTokensInvalidados,

                    resultado.RecuperacionesEliminadas);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                // No exponer objetos que puedan contener
                // credenciales o información sensible.

                _logger.LogError(
                    "No se pudo ejecutar el mantenimiento " +
                    "de seguridad. Se volverá a intentar " +
                    "en el siguiente intervalo.");
            }
        }
    }
}