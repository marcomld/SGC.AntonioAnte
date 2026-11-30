using System.Threading;

namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public sealed class AuthOperationCoordinator
    {
        internal SemaphoreSlim Semaphore { get; } = new(1, 1);
    }
}