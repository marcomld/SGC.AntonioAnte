using SGC.AntonioAnte.Client.Services.Contracts;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public sealed class LegacyAuthStorageCleaner
    {
        private readonly ILocalStorageService _storage;

        public LegacyAuthStorageCleaner(
            ILocalStorageService storage)
        {
            _storage = storage;
        }

        public async Task LimpiarAsync()
        {
            await _storage.RemoveItemAsync("authToken");

            await _storage.RemoveItemAsync("refreshToken");

            await _storage.RemoveSessionItemAsync(
                "authToken");

            await _storage.RemoveSessionItemAsync(
                "refreshToken");
        }
    }
}