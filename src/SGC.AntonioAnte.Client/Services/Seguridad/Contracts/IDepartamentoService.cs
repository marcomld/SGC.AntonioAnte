using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Departamentos;

namespace SGC.AntonioAnte.Client.Services.Seguridad.Contracts;

public interface IDepartamentoService
{
    Task<ResultadoPaginadoDto<DepartamentoDto>?> ObtenerPaginadoAsync(string? busqueda, bool? estadoActivo, int pagina, int registrosPorPagina);
    Task<List<DepartamentoDto>?> ObtenerTodosAsync();
    Task<List<DepartamentoDto>?> ObtenerTodosAsync(bool? estadoActivo);
    Task<OperacionResultadoDto> CrearAsync(CreateDepartamentoDto dto);
    Task<OperacionResultadoDto> ActualizarAsync(Guid id, CreateDepartamentoDto dto);
    Task<OperacionResultadoDto> CambiarEstadoAsync(Guid id, bool estadoActivo, string version);

    // Compatibilidad con consumidores antiguos. La eliminación física no se ofrece.
    Task<OperacionResultadoDto> EliminarAsync(Guid id);
}
