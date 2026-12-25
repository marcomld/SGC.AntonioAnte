using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QRCoder;
using SGC.AntonioAnte.API.Infrastructure.Security;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Seguridad.Auth.Commands;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Application.Seguridad.Auth.Policies;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.API.Controllers.Seguridad;

[ApiController]
[Route("api/v1/seguridad/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AuthController : ControllerBase
{
    private readonly IMediator _mediator;
    public AuthController(IMediator mediator) => _mediator = mediator;

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthLogin")]
    [RequireTrustedAuthRequest]
    public async Task<IActionResult> Login([FromBody] LoginDto dto, CancellationToken ct)
    {
        var resultado = await _mediator.Send(new LoginCommand(dto.Identificacion, dto.Password, dto.Recordarme), ct);
        MfaCookie.Establecer(Response, resultado.VinculoNavegador, resultado.ExpiraUtc);
        return Accepted(new RespuestaApi<MfaDesafioDto>
        {
            Data = new MfaDesafioDto
            {
                Credencial = resultado.Credencial,
                ExpiraUtc = resultado.ExpiraUtc,
                RequiereEnrolamiento = resultado.RequiereEnrolamiento
            },
            Mensaje = "Complete la autenticación de doble factor."
        });
    }

    [HttpPost("mfa/configurar")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthMfa")]
    [RequireTrustedAuthRequest]
    public async Task<IActionResult> PrepararMfa([FromBody] MfaSolicitudDto dto, CancellationToken ct)
    {
        var config = await _mediator.Send(new PrepararMfaCommand(dto.Credencial, MfaCookie.Obtener(Request), dto.AutorizacionExcepcional), ct);
        // Generación local: nunca enviar la URI otpauth a un servicio externo.
        using var generador = new QRCodeGenerator();
        using var data = generador.CreateQrCode(config.UriOtpauth, QRCodeGenerator.ECCLevel.M);
        using var qr = new PngByteQRCode(data);
        return Ok(new RespuestaApi<MfaConfiguracionDto>
        {
            Data = new MfaConfiguracionDto
            {
                ClaveManual = config.ClaveManual, ExpiraUtc = config.ExpiraUtc,
                QrPngBase64 = Convert.ToBase64String(qr.GetGraphic(6))
            },
            Mensaje = "Configure su aplicación autenticadora."
        });
    }

    [HttpPost("mfa/verificar")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthMfa")]
    [RequireTrustedAuthRequest]
    public async Task<IActionResult> CompletarMfa([FromBody] MfaCodigoDto dto, CancellationToken ct)
    {
        var resultado = await _mediator.Send(new CompletarMfaCommand(dto.Credencial, MfaCookie.Obtener(Request),
            dto.Codigo, RefreshTokenCookie.Obtener(Request), dto.UsarCodigoRecuperacion), ct);
        // El handler retorna únicamente tras confirmar el commit.
        RefreshTokenCookie.Establecer(Response, resultado.Sesion);
        MfaCookie.Eliminar(Response);
        var respuesta = ConstruirRespuestaToken(resultado.Sesion);
        respuesta.CodigosRecuperacion = resultado.CodigosRecuperacion;
        return Ok(new RespuestaApi<TokenResponseDto>
        {
            Data = respuesta, Mensaje = "Inicio de sesión exitoso."
        });
    }

    [HttpPost("mfa/cancelar")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthMfa")]
    [RequireTrustedAuthRequest]
    public async Task<IActionResult> CancelarMfa([FromBody] MfaSolicitudDto dto, CancellationToken ct)
    {
        await _mediator.Send(new CancelarMfaCommand(dto.Credencial, MfaCookie.Obtener(Request)), ct);
        MfaCookie.Eliminar(Response);
        return Ok(new RespuestaApi<bool> { Data = true, Mensaje = "Proceso cancelado." });
    }

    [HttpPost("refresh-token")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthRefresh")]
    [RequireTrustedAuthRequest]
    public async Task<IActionResult> RefreshToken(CancellationToken ct)
    {
        var refreshToken = RefreshTokenCookie.Obtener(Request);
        if (string.IsNullOrWhiteSpace(refreshToken))
            throw new AuthException(AuthErrorCodes.RefreshTokenInvalido, "No existe una sesión válida para renovar.", 401);
        if (refreshToken.Length != 43 || !System.Text.RegularExpressions.Regex.IsMatch(refreshToken, "^[A-Za-z0-9_-]{43}$"))
            throw new AuthException(AuthErrorCodes.RefreshTokenInvalido, "La credencial de renovación no es válida.", 401);
        var resultado = await _mediator.Send(new RefreshTokenCommand(refreshToken), ct);
        RefreshTokenCookie.Establecer(Response, resultado);
        return Ok(new RespuestaApi<TokenResponseDto>
        {
            Data = ConstruirRespuestaToken(resultado), Mensaje = "Sesión renovada correctamente."
        });
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthRefresh")]
    [RequireTrustedAuthRequest]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var refreshToken = RefreshTokenCookie.Obtener(Request);
        var revocada = await _mediator.Send(new LogoutCommand(refreshToken), ct);
        if (!revocada && !string.IsNullOrWhiteSpace(refreshToken))
            return Conflict(new ErrorApiDto
            {
                Status = 409, Codigo = AuthErrorCodes.ConflictoConcurrencia,
                Mensaje = "No se pudo confirmar la revocación de la sesión.", TraceId = HttpContext.TraceIdentifier
            });
        RefreshTokenCookie.Eliminar(Response);
        MfaCookie.Eliminar(Response);
        return Ok(new RespuestaApi<bool>
        {
            Data = true, Mensaje = revocada ? "Sesión cerrada correctamente." : "No existe una sesión activa que cerrar."
        });
    }

    [AllowAnonymous]
    [EnableRateLimiting("PasswordRecovery")]
    [HttpPost("solicitar-recuperacion")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordDto dto, CancellationToken ct)
    {
        await _mediator.Send(new ForgotPasswordCommand(dto.Email), ct);
        return Ok(new { Mensaje = RecuperacionPasswordPolicy.MensajeSolicitud });
    }

    [AllowAnonymous]
    [EnableRateLimiting("PasswordRecovery")]
    [HttpPost("validar-otp")]
    public async Task<IActionResult> ValidarOtp([FromBody] ValidarOtpDto dto, CancellationToken ct)
    {
        var resultado = await _mediator.Send(new ValidarOtpCommand(dto.Email, dto.Codigo), ct);
        if (!resultado.Exitoso) return BadRequest(new { Mensaje = resultado.Mensaje });
        return Ok(new { Data = resultado, Mensaje = resultado.Mensaje });
    }

    [AllowAnonymous]
    [EnableRateLimiting("PasswordRecovery")]
    [HttpPost("restablecer-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDto dto, CancellationToken ct)
    {
        await _mediator.Send(new ResetPasswordCommand(dto.Email, dto.ResetToken, dto.NuevaPassword), ct);
        return Ok(new { Mensaje = "Contraseña restablecida exitosamente." });
    }

    private static TokenResponseDto ConstruirRespuestaToken(ResultadoSesion resultado) => new()
    {
        AccessToken = resultado.AccessToken, SesionId = resultado.SesionId,
        FechaExpiracionAccessToken = resultado.FechaExpiracionAccessToken,
        FechaExpiracionSesion = resultado.FechaExpiracionSesion,
        Recordarme = resultado.Recordarme, SesionAnteriorRevocada = resultado.SesionAnteriorRevocada
    };
}
