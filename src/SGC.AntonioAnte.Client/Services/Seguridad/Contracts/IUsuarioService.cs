using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios;
namespace SGC.AntonioAnte.Client.Services.Seguridad.Contracts
{
    public interface IUsuarioService
    {
        Task<ResultadoPaginadoDto<UsuarioResponseDto>?> ObtenerUsuariosPaginadosAsync(string? busqueda, bool? estadoActivo, Guid? departamentoId, int pagina = 1, int registrosPorPagina = 10);
        Task<List<UsuarioResponseDto>?> ObtenerTodosLosUsuariosAsync();
        Task<UsuarioResponseDto?> ObtenerPorIdAsync(Guid id);
        Task<OperacionResultadoDto> RegistrarFuncionarioAsync(CreateUsuarioDto nuevoUsuario);
        Task<OperacionResultadoDto> AsignarPermisoAsync(Guid id, UserPermissionDto permisoDto);
        Task<OperacionResultadoDto> ActualizarFuncionarioAsync(Guid id, UpdateUsuarioDto usuarioDto);
        Task<OperacionResultadoDto> CorregirCorreoPendienteAsync(Guid id, CorregirCorreoPendienteDto dto);
        Task<OperacionResultadoDto> CambiarEstadoFuncionarioAsync(Guid id, bool estadoActivo);
        Task<EstadoCorreoDto?> ConsultarMiCorreoAsync();
        Task<OperacionResultadoDto> SolicitarVerificacionCorreoAsync(Guid id);
        Task<OperacionResultadoDto> SolicitarVerificacionPropiaAsync();
        Task<OperacionResultadoDto> ConfirmarMiCorreoAsync(VerificacionCorreoDto dto);
        Task<OperacionResultadoDto> SolicitarActivacionAsync(Guid id);
    }
}
