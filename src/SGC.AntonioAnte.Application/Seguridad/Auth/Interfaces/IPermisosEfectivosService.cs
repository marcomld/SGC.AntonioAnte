using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces
{
    public interface IPermisosEfectivosService
    {
        Task<IReadOnlySet<string>> ObtenerPermisosAsync(
            Guid usuarioId,
            CancellationToken cancellationToken);

        Task<bool> TienePermisoAsync(
            Guid usuarioId,
            string permiso,
            CancellationToken cancellationToken);
    }
}