using SGC.AntonioAnte.Infrastructure.Persistence;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad
{
    public interface ISesionTransactionExecutor
    {
        Task<T> ExecuteAsync<T>(
            Guid usuarioId,
            Func<ApplicationDbContext,
                 CancellationToken,
                 Task<T>> operacion,
            CancellationToken cancellationToken);
    }
}
