using SGC.AntonioAnte.Client.Infrastructure.Http;
using SGC.AntonioAnte.Client.Services.Seguridad.Contracts;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios;
using System.Net.Http.Json;
using System.Text.Json;
namespace SGC.AntonioAnte.Client.Services.Seguridad.Implementation
{
    public class UsuarioService : IUsuarioService
    {
        private const string Ruta = "api/v1/seguridad/usuarios";
        private readonly HttpClient _http;
        private readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
        public UsuarioService(HttpClient httpClient) => _http = httpClient;
        public Task<ResultadoPaginadoDto<UsuarioResponseDto>?> ObtenerUsuariosPaginadosAsync(string? busqueda, bool? estadoActivo,
            Guid? departamentoId, int pagina = 1, int registrosPorPagina = 10)
        {
            var url = $"{Ruta}?pagina={pagina}&registrosPorPagina={registrosPorPagina}";
            if (!string.IsNullOrWhiteSpace(busqueda)) url += $"&busqueda={Uri.EscapeDataString(busqueda)}";
            if (estadoActivo.HasValue) url += $"&estadoActivo={estadoActivo.Value}";
            if (departamentoId.HasValue && departamentoId != Guid.Empty) url += $"&departamentoId={departamentoId.Value:D}";
            return ConsultarAsync<ResultadoPaginadoDto<UsuarioResponseDto>>(url);
        }
        public async Task<List<UsuarioResponseDto>?> ObtenerTodosLosUsuariosAsync()
        {
            var lista = new List<UsuarioResponseDto>();
            var vistos = new HashSet<Guid>();
            // Los modales antiguos siguen funcionando con el nuevo límite de 100 registros por petición.
            for (var pagina = 1; ; pagina++)
            {
                var res = await ObtenerUsuariosPaginadosAsync(null, null, null, pagina, 100);
                if (res == null || res.Datos == null) return null;
                foreach (var u in res.Datos) if (vistos.Add(u.Id)) lista.Add(u);
                if (pagina >= res.TotalPaginas) return lista;
            }
        }
        public Task<UsuarioResponseDto?> ObtenerPorIdAsync(Guid id) => ConsultarAsync<UsuarioResponseDto>($"{Ruta}/{id:D}");
        public Task<OperacionResultadoDto> RegistrarFuncionarioAsync(CreateUsuarioDto dto) => EjecutarAsync(() => _http.PostAsJsonAsync(Ruta, dto));
        public Task<OperacionResultadoDto> AsignarPermisoAsync(Guid id, UserPermissionDto dto) => EjecutarAsync(() => _http.PostAsJsonAsync($"{Ruta}/{id:D}/permisos", dto));
        public Task<OperacionResultadoDto> ActualizarFuncionarioAsync(Guid id, UpdateUsuarioDto dto) => EjecutarAsync(() => _http.PutAsJsonAsync($"{Ruta}/{id:D}", dto));
        public Task<OperacionResultadoDto> CorregirCorreoPendienteAsync(Guid id, CorregirCorreoPendienteDto dto)
            => EjecutarAsync(() => _http.PutAsJsonAsync($"{Ruta}/{id:D}/correo-pendiente", dto));
        public Task<OperacionResultadoDto> CambiarEstadoFuncionarioAsync(Guid id, bool estadoActivo) => EjecutarAsync(() => _http.PutAsJsonAsync($"{Ruta}/{id:D}/cambiar-estado", new CambiarEstadoUsuarioDto { EstadoActivo = estadoActivo }));
        public Task<OperacionResultadoDto> SolicitarActivacionAsync(Guid id) => EjecutarAsync(() => _http.PostAsync($"{Ruta}/{id:D}/activacion", null));
        public Task<EstadoCorreoDto?> ConsultarMiCorreoAsync()
            => ConsultarAsync<EstadoCorreoDto>($"{Ruta}/mi-correo");
        public Task<OperacionResultadoDto> SolicitarVerificacionCorreoAsync(Guid id)
            => EjecutarAsync(() => _http.PostAsync($"{Ruta}/{id:D}/verificacion-correo", null));
        public Task<OperacionResultadoDto> SolicitarVerificacionPropiaAsync()
            => EjecutarAsync(() => _http.PostAsync($"{Ruta}/mi-correo/solicitar", null));
        public Task<OperacionResultadoDto> ConfirmarMiCorreoAsync(VerificacionCorreoDto dto)
            => EjecutarAsync(() => _http.PostAsJsonAsync($"{Ruta}/mi-correo/confirmar", dto));
        private async Task<T?> ConsultarAsync<T>(string url) where T : class
        {
            try
            {
                using var res = await _http.GetAsync(url);
                return res.IsSuccessStatusCode ? await res.Content.ReadFromJsonAsync<T>(_json) : null;
            }
            catch (HttpRequestException) { return null; }
            catch (OperationCanceledException) { return null; }
            catch (JsonException) { return null; }
        }
        private async Task<OperacionResultadoDto> EjecutarAsync(Func<Task<HttpResponseMessage>> operacion)
        {
            try
            {
                using var res = await operacion();
                if (res.IsSuccessStatusCode)
                    return await res.Content.ReadFromJsonAsync<OperacionResultadoDto>(_json) ?? OperacionResultadoDto.Fallo("No se pudo confirmar el resultado. Consulte el estado antes de repetir la operación.");
                var error = await AuthHttpResponseReader.LeerErrorAsync(res, CancellationToken.None);
                return OperacionResultadoDto.Fallo(error.Mensaje);
            }
            catch (HttpRequestException) { return OperacionResultadoDto.Fallo("No se pudo confirmar la operación. Revise la conexión y consulte el estado antes de repetirla."); }
            catch (OperationCanceledException) { return OperacionResultadoDto.Fallo("No se recibió confirmación a tiempo. Consulte el estado antes de repetir la operación."); }
            catch (JsonException) { return OperacionResultadoDto.Fallo("La respuesta del servidor no es válida. Consulte el estado antes de repetir la operación."); }
        }
    }
}
