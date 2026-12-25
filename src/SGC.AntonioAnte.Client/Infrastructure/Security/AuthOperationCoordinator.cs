using System;
using System.Threading;

namespace SGC.AntonioAnte.Client.Infrastructure.Security
{
    public sealed class AuthOperationCoordinator
    {
        internal SemaphoreSlim Semaphore { get; } =
            new(1, 1);

        internal DateTimeOffset?
            RenovacionSuspendidaHasta
        { get; private set; }

        internal bool RenovacionIncierta { get; private set; }

        internal int? ObtenerSegundosDeEspera()
        {
            if (!RenovacionSuspendidaHasta.HasValue)
                return null;

            var segundos = Math.Ceiling(
                (RenovacionSuspendidaHasta.Value -
                    DateTimeOffset.UtcNow).TotalSeconds);

            return segundos > 0
                ? (int)Math.Min(segundos, int.MaxValue)
                : null;
        }

        internal void SuspenderRenovacion(
            TimeSpan duracion)
        {
            RenovacionSuspendidaHasta =
                DateTimeOffset.UtcNow.Add(duracion);
        }

        internal void MarcarRenovacionIncierta()
        {
            RenovacionIncierta = true;
        }

        internal void Restablecer()
        {
            RenovacionSuspendidaHasta = null;

            RenovacionIncierta = false;
        }
    }
}