using SGC.AntonioAnte.Application.Common.Interfaces;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces
{
    public interface IInvalidacionRecuperacionService
    {
        Task<bool> PrepararInvalidacionAsync(
            IApplicationDbContext context,
            Guid usuarioId,
            DateTime fechaActualUtc,
            CancellationToken cancellationToken);
    }
}