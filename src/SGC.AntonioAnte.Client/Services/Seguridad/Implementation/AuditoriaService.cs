using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SGC.AntonioAnte.Client.Services.Seguridad.Contracts;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Auditorias;

namespace SGC.AntonioAnte.Client.Services.Seguridad.Implementation;

public sealed class AuditoriaService : IAuditoriaService
{
    private readonly HttpClient _httpClient;
    public AuditoriaService(HttpClient httpClient) => _httpClient = httpClient;

    public async Task<ResultadoPaginadoDto<AuditLogResponseDto>?> ConsultarBitacoraAsync(
        DateTime? fechaDesde, DateTime? fechaHasta, Guid? usuarioId, string? accion,
        string? entidad, string? busqueda, int pagina = 1, int registrosPorPagina = 15,
        CancellationToken cancellationToken = default)
    {
        var parametros = new List<string> { $"pagina={pagina}", $"registrosPorPagina={registrosPorPagina}" };
        if (fechaDesde.HasValue) parametros.Add("fechaDesde=" + fechaDesde.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (fechaHasta.HasValue) parametros.Add("fechaHasta=" + fechaHasta.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (usuarioId.HasValue) parametros.Add($"usuarioId={usuarioId.Value:D}");
        if (!string.IsNullOrWhiteSpace(accion)) parametros.Add("accion=" + Uri.EscapeDataString(accion.Trim()));
        if (!string.IsNullOrWhiteSpace(entidad)) parametros.Add("entidad=" + Uri.EscapeDataString(entidad.Trim()));
        if (!string.IsNullOrWhiteSpace(busqueda)) parametros.Add("busqueda=" + Uri.EscapeDataString(busqueda.Trim()));
        try
        {
            using var respuesta = await _httpClient.GetAsync("api/v1/seguridad/auditoria?" +
                string.Join("&", parametros), cancellationToken);
            if (!respuesta.IsSuccessStatusCode) return null;
            return await respuesta.Content.ReadFromJsonAsync<ResultadoPaginadoDto<AuditLogResponseDto>>(
                cancellationToken: cancellationToken);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException)
        {
            return null;
        }
    }
}
