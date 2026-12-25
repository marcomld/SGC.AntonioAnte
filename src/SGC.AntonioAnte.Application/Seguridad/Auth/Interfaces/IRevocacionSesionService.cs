using SGC.AntonioAnte.Application.Common.Interfaces;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces
{
    public interface IRevocacionSesionService
    {
        Task<int> PrepararRevocacionAsync(
            IApplicationDbContext context,
            Guid usuarioId,
            string motivo,
            DateTime fechaActualUtc,
            CancellationToken cancellationToken);
    }
}