using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces
{
    public interface IAdministracionAccesosService
    {
        Task<OperacionResultadoDto> CambiarRolUsuarioAsync(
            Guid usuarioId,
            string nombreRol,
            bool asignar,
            CancellationToken cancellationToken);

        Task<OperacionResultadoDto> ActualizarPermisosUsuarioAsync(
            Guid usuarioId,
            List<PermissionDto> permisos,
            CancellationToken cancellationToken);

        Task<OperacionResultadoDto> AsignarPermisoUsuarioAsync(
            Guid usuarioId,
            string tipoClaim,
            string valorClaim,
            CancellationToken cancellationToken);

        Task<OperacionResultadoDto> ActualizarPermisosRolAsync(
            Guid rolId,
            List<PermissionDto> permisos,
            CancellationToken cancellationToken);

        Task<OperacionResultadoDto> ActualizarRolAsync(
            Guid rolId,
            string nombre,
            string descripcion,
            CancellationToken cancellationToken);

        Task<OperacionResultadoDto> EliminarRolAsync(
            Guid rolId,
            CancellationToken cancellationToken);
    }
}