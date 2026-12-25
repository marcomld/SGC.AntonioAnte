using Microsoft.JSInterop;
using System;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public sealed class BrowserAuthCoordinator :
        IAsyncDisposable
    {
        private readonly IJSRuntime _jsRuntime;

        private readonly AuthSessionState _sessionState;

        private IJSObjectReference? _module;

        private DotNetObjectReference<
            BrowserAuthCoordinator>? _reference;

        private Task? _initialization;

        private string? _generation;

        public BrowserAuthCoordinator(
            IJSRuntime jsRuntime,
            AuthSessionState sessionState)
        {
            _jsRuntime = jsRuntime;

            _sessionState = sessionState;
        }

        public string? Generation =>
            _generation;

        // =============================================
        // 1. INICIALIZACIÓN
        // =============================================

        public Task InicializarAsync()
        {
            return _initialization ??=
                InicializarInternamenteAsync();
        }

        private async Task InicializarInternamenteAsync()
        {
            _module = await _jsRuntime
                .InvokeAsync<IJSObjectReference>(
                    "import",
                    "./js/sgc-auth-coordination.js");

            _reference =
                DotNetObjectReference.Create(this);

            await _module.InvokeVoidAsync(
                "initialize",
                _reference);

            var estado =
                await ObtenerEstadoAsync();

            _generation = estado.Generation;
        }

        // =============================================
        // 2. EJECUCIÓN EXCLUSIVA
        // =============================================

        public async Task<T> EjecutarAsync<T>(
            Func<Task<T>> operacion)
        {
            await InicializarAsync();

            var puente =
                new BrowserAuthOperation<T>(
                    operacion);

            using var reference =
                DotNetObjectReference.Create(puente);

            // No cancelar la llamada de interoperabilidad
            // mientras la operación mantiene el bloqueo.
            // La cancelación HTTP se gestiona en .NET.

            await _module!.InvokeVoidAsync(
                "executeLocked",
                System.Threading.CancellationToken.None,
                reference);

            return puente.ObtenerResultado();
        }

        // =============================================
        // 3. CONSULTAR ESTADO
        // =============================================

        public async Task<BrowserAuthState>
            ObtenerEstadoAsync()
        {
            return await _module!
                .InvokeAsync<BrowserAuthState>(
                    "getState");
        }

        public async Task<bool>
            ComprobarGeneracionAsync()
        {
            var estado =
                await ObtenerEstadoAsync();

            if (estado.Generation != _generation)
            {
                InvalidarIdentidadLocal();

                return false;
            }

            return true;
        }

        // =============================================
        // 4. CAMBIO DE IDENTIDAD
        // =============================================

        public async Task IniciarCambioIdentidadAsync()
        {
            _generation = await _module!
                .InvokeAsync<string>(
                    "beginIdentityChange");
        }

        public async Task FinalizarCambioIdentidadAsync()
        {
            await _module!.InvokeVoidAsync(
                "finishIdentityChange",
                _generation);
        }

        // =============================================
        // 5. RENOVACIÓN
        // =============================================

        public async Task<bool>
            IniciarRenovacionAsync()
        {
            return await _module!
                .InvokeAsync<bool>(
                    "beginRefresh",
                    _generation);
        }

        public async Task<bool>
            FinalizarRenovacionAsync(
                int reintentarEnSegundos = 0)
        {
            return await _module!
                .InvokeAsync<bool>(
                    "finishRefresh",
                    _generation,
                    reintentarEnSegundos);
        }

        // =============================================
        // 6. CAMBIOS EXTERNOS
        // =============================================

        [JSInvokable]
        public Task ProcesarCambioExternoAsync(
            string generation)
        {
            if (_generation != generation)
            {
                InvalidarIdentidadLocal();
            }

            return Task.CompletedTask;
        }

        private void InvalidarIdentidadLocal()
        {
            // No adoptar automáticamente una nueva
            // identidad iniciada en otra pestaña.

            _sessionState.LimpiarSesion(
                EstadoSesionCliente.NoAutenticada);
        }

        // =============================================
        // 7. LIBERAR RECURSOS
        // =============================================

        public async ValueTask DisposeAsync()
        {
            if (_module != null)
            {
                try
                {
                    await _module.InvokeVoidAsync(
                        "dispose");

                    await _module.DisposeAsync();
                }
                catch (JSException)
                {
                    // La instancia podría estar cerrada.
                }
            }

            _reference?.Dispose();
        }
    }

    public sealed class BrowserAuthState
    {
        [JsonPropertyName("generation")]
        public string Generation { get; set; } =
            string.Empty;

        [JsonPropertyName("pending")]
        public bool Pending { get; set; }

        [JsonPropertyName("retryAfter")]
        public long RetryAfter { get; set; }
    }
}