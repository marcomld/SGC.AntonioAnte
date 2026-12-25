using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles;

namespace SGC.AntonioAnte.Client.Services.Seguridad.Contracts;

public interface IRoleService
{
    Task<List<string>?> ObtenerMisPermisosAsync();
    Task<List<RoleResponseDto>?> ObtenerTodosLosRolesAsync();
    Task<List<PermissionDto>?> ObtenerPermisosRolAsync(Guid rolId);
    Task<List<PermissionDto>?> ObtenerPermisosUsuarioAsync(Guid usuarioId);
    Task<OperacionResultadoDto> CrearRolAsync(CreateRoleDto dto);
    Task<OperacionResultadoDto> ActualizarRolAsync(Guid id, CreateRoleDto dto);
    Task<OperacionResultadoDto> EliminarRolAsync(Guid id);
    Task<OperacionResultadoDto> AsignarRolUsuarioAsync(AssignRoleDto dto);
    Task<OperacionResultadoDto> DesasignarRolUsuarioAsync(AssignRoleDto dto);
    Task<OperacionResultadoDto> AsignarPermisosRolAsync(RolePermissionDto dto);
    Task<OperacionResultadoDto> AsignarPermisosUsuarioAsync(PermisosDirectosDto dto);
}
