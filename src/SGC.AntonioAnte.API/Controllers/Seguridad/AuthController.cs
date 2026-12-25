using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SGC.AntonioAnte.API.Infrastructure.Security;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Seguridad.Auth.Commands;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Application.Seguridad.Auth.Policies;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.API.Controllers.Seguridad
{
    [ApiController]
    [Route("api/v1/seguridad/auth")]
    public class AuthController : ControllerBase
    {
        private readonly IMediator _mediator;

        public AuthController(IMediator mediator)
        {
            _mediator = mediator;
        }


        [HttpPost("login")]
        [AllowAnonymous]
        [EnableRateLimiting("AuthLogin")]
        [RequireTrustedAuthRequest]
        [ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Login(
    [FromBody] LoginDto dto,
    CancellationToken cancellationToken)
        {
            var refreshTokenAnterior =
                RefreshTokenCookie.Obtener(Request);

            var resultado = await _mediator.Send(
                new LoginCommand(
                    dto.Identificacion,
                    dto.Password,
                    dto.Recordarme,
                    refreshTokenAnterior),
                cancellationToken);

            RefreshTokenCookie.Establecer(
                Response,
                resultado);

            return Ok(new RespuestaApi<TokenResponseDto>
            {
                Data = ConstruirRespuestaToken(resultado),

                Mensaje = "Inicio de sesión exitoso."
            });
        }

        [HttpPost("refresh-token")]
        [AllowAnonymous]
        [EnableRateLimiting("AuthRefresh")]
        [RequireTrustedAuthRequest]
        [ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> RefreshToken(
    CancellationToken cancellationToken)
        {
            var refreshToken =
                RefreshTokenCookie.Obtener(Request);

            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                throw new AuthException(
                    AuthErrorCodes.RefreshTokenInvalido,
                    "No existe una sesión válida para renovar.",
                    401);
            }

            if (refreshToken.Length != 43 ||
                !System.Text.RegularExpressions.Regex.IsMatch(
                    refreshToken,
                    "^[A-Za-z0-9_-]{43}$"))
            {
                throw new AuthException(
                    AuthErrorCodes.RefreshTokenInvalido,
                    "La credencial de renovación no es válida.",
                    401);
            }

            var resultado = await _mediator.Send(
                new RefreshTokenCommand(refreshToken),
                cancellationToken);

            RefreshTokenCookie.Establecer(
                Response,
                resultado);

            return Ok(new RespuestaApi<TokenResponseDto>
            {
                Data = ConstruirRespuestaToken(resultado),

                Mensaje = "Sesión renovada correctamente."
            });
        }

        [HttpPost("logout")]
        [AllowAnonymous]
        [EnableRateLimiting("AuthRefresh")]
        [RequireTrustedAuthRequest]
        [ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Logout(
    CancellationToken cancellationToken)
        {
            var refreshToken =
                RefreshTokenCookie.Obtener(Request);

            var revocada = await _mediator.Send(
                new LogoutCommand(refreshToken),
                cancellationToken);

            if (!revocada &&
                !string.IsNullOrWhiteSpace(refreshToken))
            {
                return Conflict(new ErrorApiDto
                {
                    Status = 409,

                    Codigo =
                        AuthErrorCodes.ConflictoConcurrencia,

                    Mensaje =
                        "No se pudo confirmar la revocación de la sesión.",

                    TraceId = HttpContext.TraceIdentifier
                });
            }

            RefreshTokenCookie.Eliminar(Response);

            return Ok(new RespuestaApi<bool>
            {
                Data = true,

                Mensaje = revocada
                    ? "Sesión cerrada correctamente."
                    : "No existe una sesión activa que cerrar."
            });
        }

        [AllowAnonymous]
        [EnableRateLimiting("PasswordRecovery")]
        [HttpPost("solicitar-recuperacion")]
        public async Task<IActionResult> ForgotPassword(
            [FromBody] ForgotPasswordDto dto)
        {
            await _mediator.Send(
                new ForgotPasswordCommand(dto.Email));

            return Ok(new
            {
                Mensaje = RecuperacionPasswordPolicy.MensajeSolicitud
            });
        }

        [AllowAnonymous]
        [EnableRateLimiting("PasswordRecovery")]
        [HttpPost("validar-otp")]
        public async Task<IActionResult> ValidarOtp(
            [FromBody] ValidarOtpDto dto)
        {
            var resultado = await _mediator.Send(
                new ValidarOtpCommand(
                    dto.Email,
                    dto.Codigo));

            if (!resultado.Exitoso)
            {
                return BadRequest(new
                {
                    Mensaje = resultado.Mensaje
                });
            }

            return Ok(new
            {
                Data = resultado,
                Mensaje = resultado.Mensaje
            });
        }

        [AllowAnonymous]
        [EnableRateLimiting("PasswordRecovery")]
        [HttpPost("restablecer-password")]
        public async Task<IActionResult> ResetPassword(
            [FromBody] ResetPasswordDto dto)
        {
            await _mediator.Send(
                new ResetPasswordCommand(
                    dto.Email,
                    dto.ResetToken,
                    dto.NuevaPassword));

            return Ok(new
            {
                Mensaje = "Contraseña restablecida exitosamente."
            });
        }

        private static TokenResponseDto ConstruirRespuestaToken(
    ResultadoSesion resultado)
        {
            return new TokenResponseDto
            {
                AccessToken = resultado.AccessToken,

                SesionId = resultado.SesionId,

                FechaExpiracionAccessToken =
                    resultado.FechaExpiracionAccessToken,

                FechaExpiracionSesion =
                    resultado.FechaExpiracionSesion,

                Recordarme = resultado.Recordarme,

                SesionAnteriorRevocada =
                    resultado.SesionAnteriorRevocada
            };
        }
    }
}