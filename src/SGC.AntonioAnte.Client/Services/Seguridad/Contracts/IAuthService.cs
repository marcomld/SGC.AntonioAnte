using SGC.AntonioAnte.Client.Infrastructure.Security;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Client.Services.Seguridad.Contracts;

public interface IAuthService
{
    Task<LoginResultadoDto> LoginAsync(LoginDto credenciales, CancellationToken cancellationToken = default);
    Task<LoginResultadoDto> PrepararRecuperacionExcepcionalMfaAsync(string autorizacion, CancellationToken cancellationToken = default);
    Task<LoginResultadoDto> PrepararMfaAsync(CancellationToken cancellationToken = default);
    Task<LoginResultadoDto> VerificarMfaAsync(string codigo, CancellationToken cancellationToken = default, bool usarCodigoRecuperacion = false);
    Task<bool> CancelarMfaAsync(CancellationToken cancellationToken = default);
    void DescartarMfaLocal();
    Task<ResultadoRenovacionSesion> RenovarSesionAsync(string? accessTokenObservado = null,
        CancellationToken cancellationToken = default);
    Task<ResultadoLogout> LogoutAsync(CancellationToken cancellationToken = default);
    Task<OperacionResultadoDto> SolicitarRecuperacionAsync(ForgotPasswordDto correoDto,
        CancellationToken cancellationToken = default);
    Task<OperacionResultadoDto> RestablecerPasswordAsync(ResetPasswordDto restablecerDto,
        CancellationToken cancellationToken = default);
    Task<ValidarOtpResultadoDto> ValidarOtpAsync(ValidarOtpDto codigoDto,
        CancellationToken cancellationToken = default);
}
