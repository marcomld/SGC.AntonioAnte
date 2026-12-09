using Microsoft.AspNetCore.Components.Authorization;
using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public sealed class CustomAuthStateProvider : AuthenticationStateProvider, IDisposable
    {
        private readonly AuthSessionState _sessionState;
        private readonly AuthenticationState _estadoAnonimo = new(new ClaimsPrincipal(new ClaimsIdentity()));
        private readonly CancellationTokenSource _vida = new();
        private AuthSessionSnapshot? _snapshotConocido;
        private AuthenticationState? _estadoConocido;
        private bool _ultimoTokenVigente;
        private bool _disposed;

        public CustomAuthStateProvider(AuthSessionState sessionState)
        {
            _sessionState = sessionState;
            _sessionState.EstadoCambiado += ProcesarCambioEstado;
            _ultimoTokenVigente = _sessionState.ObtenerAccessToken() != null;
            _ = VigilarExpiracionAsync(_vida.Token);
        }

        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(ConstruirEstadoAutenticacion());

        private AuthenticationState ConstruirEstadoAutenticacion()
        {
            var sesion = _sessionState.Sesion;
            var estado = _sessionState.Estado;
            if (sesion == null || !sesion.EsSesionVigente(DateTimeOffset.UtcNow) ||
                (estado != EstadoSesionCliente.Autenticada && estado != EstadoSesionCliente.Renovando &&
                 estado != EstadoSesionCliente.ConexionNoDisponible))
            {
                _snapshotConocido = null;
                _estadoConocido = null;
                return _estadoAnonimo;
            }

            // Mantener únicamente la identidad de presentación ya conocida.
            // No entregar un JWT expirado ni autorizar operaciones en el servidor.
            // Así una renovación bajo demanda no desmonta la página activa.
            if (ReferenceEquals(sesion, _snapshotConocido) && _estadoConocido != null)
                return _estadoConocido;

            _snapshotConocido = null;
            _estadoConocido = null;
            var token = _sessionState.ObtenerAccessToken();
            if (string.IsNullOrWhiteSpace(token) || !JwtParser.TryParse(token, out var claims, out _))
                return _estadoAnonimo;

            var identidad = new ClaimsIdentity(claims, "jwt", ClaimTypes.Name, ClaimTypes.Role);
            _snapshotConocido = sesion;
            _estadoConocido = new AuthenticationState(new ClaimsPrincipal(identidad));
            return _estadoConocido;
        }

        private void ProcesarCambioEstado()
        {
            if (_disposed) return;
            _ultimoTokenVigente = _sessionState.ObtenerAccessToken() != null;
            NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
        }

        private async Task VigilarExpiracionAsync(CancellationToken token)
        {
            try
            {
                using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
                while (await timer.WaitForNextTickAsync(token))
                {
                    if (_disposed) return;
                    var sesion = _sessionState.Sesion;
                    if (sesion != null && !sesion.EsSesionVigente(DateTimeOffset.UtcNow))
                    {
                        _sessionState.LimpiarSesion();
                        continue;
                    }
                    var vigente = _sessionState.ObtenerAccessToken() != null;
                    if (vigente != _ultimoTokenVigente)
                        ProcesarCambioEstado();
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _sessionState.EstadoCambiado -= ProcesarCambioEstado;
            _vida.Cancel();
            _vida.Dispose();
            _snapshotConocido = null;
            _estadoConocido = null;
        }
    }
}
