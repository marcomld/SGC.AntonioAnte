using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles;
using SGC.AntonioAnte.Client.Services.Seguridad.Contracts;

namespace SGC.AntonioAnte.Client.Services.Seguridad.Implementation;

public class RoleService : IRoleService
{
    private const string Ruta = "api/v1/seguridad/roles";
    private readonly HttpClient _http;
    public RoleService(HttpClient httpClient) => _http = httpClient;

    public async Task<List<string>?> ObtenerMisPermisosAsync()
    {
        try
        {
            using var respuesta = await _http.GetAsync("api/v1/seguridad/mis-permisos");
            if (!respuesta.IsSuccessStatusCode) return null;
            return (await respuesta.Content.ReadFromJsonAsync<MisPermisosDto>())?.Permisos;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    public Task<List<RoleResponseDto>?> ObtenerTodosLosRolesAsync()
        => Leer<RoleResponseDto>(Ruta);

    public Task<List<PermissionDto>?> ObtenerPermisosRolAsync(Guid rolId)
        => Leer<PermissionDto>($"{Ruta}/{rolId}/permisos");

    public Task<List<PermissionDto>?> ObtenerPermisosUsuarioAsync(Guid usuarioId)
        => Leer<PermissionDto>($"{Ruta}/usuarios/{usuarioId}/permisos");

    public Task<OperacionResultadoDto> CrearRolAsync(CreateRoleDto dto)
        => Enviar(() => _http.PostAsJsonAsync(Ruta, dto));

    public Task<OperacionResultadoDto> ActualizarRolAsync(Guid id, CreateRoleDto dto)
        => Enviar(() => _http.PutAsJsonAsync($"{Ruta}/{id}", dto));

    public Task<OperacionResultadoDto> EliminarRolAsync(Guid id)
        => Enviar(() => _http.DeleteAsync($"{Ruta}/{id}"));

    public Task<OperacionResultadoDto> AsignarRolUsuarioAsync(AssignRoleDto dto)
        => Enviar(() => _http.PostAsJsonAsync($"{Ruta}/asignar-usuario", dto));

    public Task<OperacionResultadoDto> DesasignarRolUsuarioAsync(AssignRoleDto dto)
        => Enviar(() => _http.PostAsJsonAsync($"{Ruta}/desasignar-usuario", dto));

    public Task<OperacionResultadoDto> AsignarPermisosRolAsync(RolePermissionDto dto)
        => Enviar(() => _http.PostAsJsonAsync($"{Ruta}/permisos", dto));

    public Task<OperacionResultadoDto> AsignarPermisosUsuarioAsync(PermisosDirectosDto dto)
        => Enviar(() => _http.PostAsJsonAsync($"{Ruta}/usuarios/permisos", dto));

    private async Task<List<T>?> Leer<T>(string ruta)
    {
        try
        {
            using var respuesta = await _http.GetAsync(ruta);
            if (!respuesta.IsSuccessStatusCode) return null;
            return (await respuesta.Content.ReadFromJsonAsync<RespuestaApi<List<T>>>())?.Data;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private static async Task<OperacionResultadoDto> Enviar(Func<Task<HttpResponseMessage>> enviar)
    {
        const string pendiente = "No se pudo confirmar la operación. Actualice la lista antes de reintentar.";
        try
        {
            using var respuesta = await enviar();
            if (respuesta.IsSuccessStatusCode)
                return await respuesta.Content.ReadFromJsonAsync<OperacionResultadoDto>()
                    ?? OperacionResultadoDto.Fallo(pendiente);
            var estado = (int)respuesta.StatusCode;
            if (estado is 400 or 409)
            {
                var error = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
                if (error.ValueKind == JsonValueKind.Object &&
                    (error.TryGetProperty("mensaje", out var valor) || error.TryGetProperty("Mensaje", out valor)) &&
                    valor.ValueKind == JsonValueKind.String && valor.GetString() is { Length: > 0 and <= 350 } mensaje &&
                    !mensaje.Contains("Validation failed", StringComparison.OrdinalIgnoreCase))
                    return OperacionResultadoDto.Fallo(mensaje);
            }
            return OperacionResultadoDto.Fallo(estado switch
            {
                400 => "Revise los datos enviados.",
                401 => "Su sesión ha expirado.",
                403 => "Operación restringida por la política de seguridad.",
                409 => "Los datos cambiaron. Actualice la lista.",
                429 => "Espere antes de volver a intentarlo.",
                _ => pendiente
            });
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException)
        {
            return OperacionResultadoDto.Fallo(pendiente);
        }
    }
}
