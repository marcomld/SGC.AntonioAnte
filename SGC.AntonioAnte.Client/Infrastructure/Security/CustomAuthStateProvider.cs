using Microsoft.AspNetCore.Components.Authorization;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public sealed class CustomAuthStateProvider :
        AuthenticationStateProvider,
        IDisposable
    {
        private readonly AuthSessionState _sessionState;

        private readonly AuthenticationState _estadoAnonimo =
            new(
                new ClaimsPrincipal(
                    new ClaimsIdentity()));

        public CustomAuthStateProvider(
            AuthSessionState sessionState)
        {
            _sessionState = sessionState;

            _sessionState.EstadoCambiado +=
                ProcesarCambioEstado;
        }

        // =====================================================
        // 1. ESTADO DE AUTENTICACIÓN
        // =====================================================

        public override Task<AuthenticationState>
            GetAuthenticationStateAsync()
        {
            return Task.FromResult(
                ConstruirEstadoAutenticacion());
        }

        private AuthenticationState
            ConstruirEstadoAutenticacion()
        {
            var token =
                _sessionState.ObtenerAccessToken();

            if (string.IsNullOrWhiteSpace(token))
            {
                return _estadoAnonimo;
            }

            if (!JwtParser.TryParse(
                    token,
                    out var claims,
                    out _))
            {
                return _estadoAnonimo;
            }

            var identidad = new ClaimsIdentity(
                claims,
                "jwt",
                ClaimTypes.Name,
                ClaimTypes.Role);

            var principal =
                new ClaimsPrincipal(identidad);

            return new AuthenticationState(
                principal);
        }

        // =====================================================
        // 2. NOTIFICACIONES
        // =====================================================

        private void ProcesarCambioEstado()
        {
            NotifyAuthenticationStateChanged(
                GetAuthenticationStateAsync());
        }

        // =====================================================
        // 3. COMPATIBILIDAD TEMPORAL
        // =====================================================

        // AuthService ya instaló la sesión en memoria.
        // Conservamos este método mientras Login.razor
        // mantiene el contrato anterior.

        public Task NotificarLogin(
            TokenResponseDto tokensRecibidos,
            bool recordarme)
        {
            var actual = _sessionState.Sesion;

            if (actual != null &&
                actual.SesionId == tokensRecibidos.SesionId &&
                actual.AccessToken ==
                    tokensRecibidos.AccessToken)
            {
                ProcesarCambioEstado();
            }

            return Task.CompletedTask;
        }

        // Compatibilidad temporal con los componentes
        // que todavía llaman manualmente a NotificarLogout.

        public Task NotificarLogout()
        {
            if (_sessionState.Estado !=
                    EstadoSesionCliente.RevocacionPendiente &&
                _sessionState.Estado !=
                    EstadoSesionCliente.Cerrando)
            {
                _sessionState.LimpiarSesion();
            }

            return Task.CompletedTask;
        }

        // =====================================================
        // 4. LIBERAR SUSCRIPCIONES
        // =====================================================

        public void Dispose()
        {
            _sessionState.EstadoCambiado -=
                ProcesarCambioEstado;
        }
    }
}