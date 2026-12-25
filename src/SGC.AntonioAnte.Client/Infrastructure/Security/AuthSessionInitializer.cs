using System;
using Microsoft.JSInterop;
using SGC.AntonioAnte.Client.Services.Seguridad.Contracts;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public sealed class AuthSessionInitializer
    {
        private readonly AuthSessionState _sessionState;

        private readonly IAuthService _authService;

        private readonly LogoutPendingState _logoutPending;

        private readonly BrowserAuthCoordinator _browserCoordinator;

        private Task? _inicializacion;

        public AuthSessionInitializer(
            AuthSessionState sessionState,
            IAuthService authService,
            LogoutPendingState logoutPending,
            BrowserAuthCoordinator browserCoordinator)
        {
            _sessionState = sessionState;

            _authService = authService;

            _logoutPending = logoutPending;

            _browserCoordinator = browserCoordinator;
        }

        public Task InicializarAsync(
            CancellationToken cancellationToken = default)
        {
            // Ejecutar una sola inicialización
            // por instancia de la aplicación.

            return _inicializacion ??=
                InicializarInternamenteAsync(
                    cancellationToken);
        }

        private async Task InicializarInternamenteAsync(
            CancellationToken cancellationToken)
        {
            if (_sessionState.Estado !=
                EstadoSesionCliente.NoInicializada)
            {
                return;
            }

            try
            {
                await _browserCoordinator.InicializarAsync();
                // =====================================
                // 1. VERIFICAR CIERRE PENDIENTE
                // =====================================

                if (await _logoutPending.ExisteAsync())
                {
                    _sessionState.LimpiarSesion(
                        EstadoSesionCliente.RevocacionPendiente);

                    return;
                }

                // =====================================
                // 2. RESTAURAR MEDIANTE COOKIE HTTPONLY
                // =====================================

                await _authService.RenovarSesionAsync(
                    accessTokenObservado: null,
                    cancellationToken: cancellationToken);

                // AuthService administra el estado final:
                //
                // - Autenticada.
                // - NoAutenticada.
                // - ConexionNoDisponible.
                // - RevocacionPendiente.
            }
            catch (JSException)
            {
                // Si no podemos comprobar el indicador,
                // no restaurar automáticamente la sesión.

                _sessionState.LimpiarSesion(
                    EstadoSesionCliente.ConexionNoDisponible);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                _sessionState.CambiarEstado(
                    EstadoSesionCliente.ConexionNoDisponible);

                throw;
            }
        }
    }
}