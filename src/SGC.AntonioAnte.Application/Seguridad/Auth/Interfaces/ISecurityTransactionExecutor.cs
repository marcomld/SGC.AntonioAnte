using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces
{
    public interface ISecurityTransactionExecutor
    {
        Task<T> ExecuteAsync<T>(
            Guid usuarioId,
            Func<
                IApplicationDbContext,
                UserManager<Usuario>,
                CancellationToken,
                Task<T>> operacion,
            CancellationToken cancellationToken);
    }
}
