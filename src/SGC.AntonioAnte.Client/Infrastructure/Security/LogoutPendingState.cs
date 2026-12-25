using SGC.AntonioAnte.Client.Services.Contracts;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public sealed class LogoutPendingState
    {
        private const string Clave =
            "sgc.auth.logoutPending.v1";

        private readonly ILocalStorageService _storage;

        public LogoutPendingState(
            ILocalStorageService storage)
        {
            _storage = storage;
        }

        public async Task<bool> ExisteAsync()
        {
            var valor = await _storage
                .GetItemAsync(Clave);

            return valor != null;
        }

        public Task MarcarAsync()
        {
            return _storage.SetItemAsync(
                Clave,
                "1");
        }

        public Task LimpiarAsync()
        {
            return _storage.RemoveItemAsync(Clave);
        }
    }
}