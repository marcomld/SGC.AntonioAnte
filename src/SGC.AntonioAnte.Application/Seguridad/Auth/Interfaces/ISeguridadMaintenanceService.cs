using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces
{
    public interface ISeguridadMaintenanceService
    {
        Task<ResultadoMantenimientoSeguridad> EjecutarAsync(
            CancellationToken cancellationToken);
    }
}