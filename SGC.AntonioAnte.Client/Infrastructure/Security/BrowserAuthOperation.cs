using Microsoft.JSInterop;
using System;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public sealed class BrowserAuthOperation<T>
    {
        private readonly Func<Task<T>> _operacion;

        private T? _resultado;

        private ExceptionDispatchInfo? _error;

        private bool _ejecutada;

        public BrowserAuthOperation(
            Func<Task<T>> operacion)
        {
            _operacion = operacion;
        }

        [JSInvokable]
        public async Task EjecutarAsync()
        {
            if (_ejecutada)
                return;

            _ejecutada = true;

            try
            {
                _resultado = await _operacion();
            }
            catch (Exception ex)
            {
                _error = ExceptionDispatchInfo
                    .Capture(ex);
            }
        }

        public T ObtenerResultado()
        {
            _error?.Throw();

            if (!_ejecutada)
            {
                throw new InvalidOperationException(
                    "La operación no fue ejecutada.");
            }

            return _resultado!;
        }
    }
}