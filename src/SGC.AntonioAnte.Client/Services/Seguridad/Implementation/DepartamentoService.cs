using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using SGC.AntonioAnte.Client.Services.Seguridad.Contracts;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Departamentos;

namespace SGC.AntonioAnte.Client.Services.Seguridad.Implementation;

public sealed class DepartamentoService : IDepartamentoService
{
    private const string Ruta = "api/v1/seguridad/departamentos";
    private readonly HttpClient _httpClient;
    public DepartamentoService(HttpClient httpClient) => _httpClient = httpClient;

    public async Task<ResultadoPaginadoDto<DepartamentoDto>?> ObtenerPaginadoAsync(
        string? busqueda, bool? estadoActivo, int pagina, int registrosPorPagina)
    {
        var url = $"{Ruta}?pagina={pagina}&registrosPorPagina={registrosPorPagina}";
        if (!string.IsNullOrWhiteSpace(busqueda)) url += $"&busqueda={Uri.EscapeDataString(busqueda.Trim())}";
        if (estadoActivo.HasValue) url += $"&estadoActivo={estadoActivo.Value.ToString().ToLowerInvariant()}";
        try
        {
            using var respuesta = await _httpClient.GetAsync(url);
            if (!respuesta.IsSuccessStatusCode) return null;
            return await respuesta.Content.ReadFromJsonAsync<ResultadoPaginadoDto<DepartamentoDto>>();
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    public Task<List<DepartamentoDto>?> ObtenerTodosAsync() => ObtenerTodosAsync(true);

    public async Task<List<DepartamentoDto>?> ObtenerTodosAsync(bool? estadoActivo)
    {
        var resultados = new List<DepartamentoDto>();
        var ids = new HashSet<Guid>();
        int? totalEsperado = null;
        for (int pagina = 1; ; pagina++)
        {
            var respuesta = await ObtenerPaginadoAsync(null, estadoActivo, pagina, 100);
            if (respuesta?.Items == null || (totalEsperado.HasValue && respuesta.TotalRegistros != totalEsperado.Value))
                return null;
            totalEsperado ??= respuesta.TotalRegistros;
            foreach (var item in respuesta.Items)
            {
                if (!ids.Add(item.Id)) return null;
                resultados.Add(item);
            }
            if (pagina >= respuesta.TotalPaginas)
                return totalEsperado == resultados.Count ? resultados : null;
            if (!respuesta.Items.Any() || pagina == int.MaxValue) return null;
        }
    }

    public Task<OperacionResultadoDto> CrearAsync(CreateDepartamentoDto dto)
        => Enviar(() => _httpClient.PostAsJsonAsync(Ruta, dto));

    public Task<OperacionResultadoDto> ActualizarAsync(Guid id, CreateDepartamentoDto dto)
        => Enviar(() => _httpClient.PutAsJsonAsync($"{Ruta}/{id:D}", dto));

    public Task<OperacionResultadoDto> CambiarEstadoAsync(Guid id, bool estadoActivo, string version)
        => Enviar(() => _httpClient.PutAsJsonAsync($"{Ruta}/{id:D}/cambiar-estado",
            new CambiarEstadoDepartamentoDto { EstadoActivo = estadoActivo, Version = version }));

    public Task<OperacionResultadoDto> EliminarAsync(Guid id) =>
        Task.FromResult(OperacionResultadoDto.Fallo("No se permite eliminar departamentos. Utilice la desactivación."));

    private static async Task<OperacionResultadoDto> Enviar(Func<Task<HttpResponseMessage>> enviar)
    {
        const string pendiente = "No se pudo confirmar la operación. Actualice la lista antes de reintentar.";
        try
        {
            using var respuesta = await enviar();
            if (respuesta.IsSuccessStatusCode)
                return await respuesta.Content.ReadFromJsonAsync<OperacionResultadoDto>() ?? OperacionResultadoDto.Fallo(pendiente);

            var estado = (int)respuesta.StatusCode;
            if (estado is 400 or 409)
            {
                try
                {
                    var error = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
                    if (error.ValueKind == JsonValueKind.Object &&
                        (error.TryGetProperty("mensaje", out var p) || error.TryGetProperty("Mensaje", out p)) &&
                        p.ValueKind == JsonValueKind.String && p.GetString() is { Length: > 0 and <= 350 } mensaje &&
                        !mensaje.Contains("Validation failed", StringComparison.OrdinalIgnoreCase))
                        return OperacionResultadoDto.Fallo(mensaje);
                }
                catch (JsonException) { }
                catch (NotSupportedException) { }
            }
            return OperacionResultadoDto.Fallo(estado switch
            {
                400 => "Revise los datos proporcionados.",
                401 => "Su sesión ha expirado.",
                403 => "No tiene autorización para realizar esta operación.",
                409 => "Los datos cambiaron. Actualice la lista y vuelva a intentarlo.",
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
