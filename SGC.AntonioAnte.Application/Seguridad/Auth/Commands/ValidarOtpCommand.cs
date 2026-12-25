using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Policies;
using SGC.AntonioAnte.Application.Seguridad.Auth.Settings;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;
using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Commands
{
    // =====================================================
    // 1. COMMAND
    // =====================================================

    public record ValidarOtpCommand(
        string Email,
        string Codigo
    ) : IRequest<ValidarOtpResultadoDto>
    {
        public override string ToString() => nameof(ValidarOtpCommand);
    }

    // =====================================================
    // 2. VALIDATOR
    // =====================================================

    public class ValidarOtpCommandValidator
        : AbstractValidator<ValidarOtpCommand>
    {
        public ValidarOtpCommandValidator()
        {
            RuleFor(v => v.Email)
                .NotEmpty()
                .WithMessage(
                    "El correo es obligatorio.")
                .EmailAddress()
                .WithMessage(
                    "El formato del correo no es válido.")
                .MaximumLength(256);

            RuleFor(v => v.Codigo)
                .NotEmpty()
                .WithMessage(
                    "El código es obligatorio.")
                .Matches(@"^[0-9]{6}$")
                .WithMessage(
                    "El código debe contener 6 dígitos.");
        }
    }

    // =====================================================
    // 3. HANDLER
    // =====================================================

    public class ValidarOtpCommandHandler
        : IRequestHandler<
            ValidarOtpCommand,
            ValidarOtpResultadoDto>
    {
        private readonly UserManager<Usuario> _userManager;

        private readonly ISecurityTransactionExecutor
            _executor;

        private readonly ICurrentUserService
            _currentUserService;

        private readonly IDataProtector _protector;

        private readonly PasswordRecoverySettings _settings;

        public ValidarOtpCommandHandler(
            UserManager<Usuario> userManager,
            ISecurityTransactionExecutor executor,
            ICurrentUserService currentUserService,
            IDataProtectionProvider protectionProvider,
            IOptions<PasswordRecoverySettings> settings)
        {
            _userManager = userManager;
            _executor = executor;
            _currentUserService = currentUserService;

            _settings = settings.Value;

            _protector =
                protectionProvider.CreateProtector(
                    RecuperacionPasswordPolicy
                        .PropositoProteccionOtp);
        }

        public async Task<ValidarOtpResultadoDto> Handle(
            ValidarOtpCommand request,
            CancellationToken cancellationToken)
        {
            var email = request.Email.Trim();

            // =============================================
            // 1. LOCALIZAR USUARIO
            // =============================================

            var usuarioLocalizado =
                await _userManager.FindByEmailAsync(email);

            if (usuarioLocalizado == null ||
                !usuarioLocalizado.EstadoActivo ||
                !await _userManager.HasPasswordAsync(usuarioLocalizado))
            {
                return Fallo();
            }

            var usuarioId = usuarioLocalizado.Id;

            // Valores conservados exclusivamente durante
            // la ejecución de esta solicitud.

            string? resetTokenGenerado = null;

            string? resetTokenHashGenerado = null;

            string? desafioOriginal = null;

            // =============================================
            // 2. VALIDACIÓN TRANSACCIONAL
            // =============================================

            return await _executor.ExecuteAsync(
                usuarioId,
                async (context, userManager, ct) =>
                {
                    var usuario = await userManager
                        .FindByEmailAsync(email);

                    if (usuario == null ||
                        usuario.Id != usuarioId ||
                        !usuario.EstadoActivo ||
                        !await userManager.HasPasswordAsync(usuario))
                    {
                        return Fallo();
                    }

                    var recuperacion = await context
                        .RecuperacionesPassword
                        .SingleOrDefaultAsync(
                            x => x.UsuarioId == usuarioId,
                            ct);

                    if (recuperacion == null)
                        return Fallo();

                    var ahora = DateTime.UtcNow;

                    var securityStamp =
                        await userManager
                            .GetSecurityStampAsync(usuario);

                    // =====================================
                    // 3. VALIDAR ESTADO DE SEGURIDAD
                    // =====================================

                    if (recuperacion.SecurityStamp !=
                            securityStamp ||
                        recuperacion.FechaUtilizacion.HasValue)
                    {
                        return Fallo();
                    }

                    // =====================================
                    // 4. RECONOCER CONFIRMACIÓN ANTERIOR
                    // =====================================

                    if (resetTokenGenerado != null &&
                        resetTokenHashGenerado != null &&
                        recuperacion.FechaValidacionOtp.HasValue &&
                        recuperacion.ResetTokenHash != null &&
                        recuperacion.FechaExpiracionResetToken
                            .HasValue &&
                        recuperacion.FechaExpiracionResetToken
                            .Value > ahora &&
                        RecuperacionPasswordPolicy
                            .CompararSeguro(
                                recuperacion.ResetTokenHash,
                                resetTokenHashGenerado))
                    {
                        return Exito(
                            resetTokenGenerado,
                            recuperacion.FechaExpiracionResetToken
                                .Value);
                    }

                    // =====================================
                    // 5. VALIDAR DESAFÍO OTP
                    // =====================================

                    if (recuperacion.FechaExpiracionOtp <= ahora ||
                        recuperacion.FechaValidacionOtp.HasValue)
                    {
                        return Fallo();
                    }

                    if (recuperacion.IntentosFallidos >=
                        _settings.MaxOtpAttempts)
                    {
                        return Fallo(
                            "Se alcanzó el límite de intentos. " +
                            "Solicite un nuevo código.");
                    }

                    if (string.IsNullOrEmpty(
                        recuperacion.CodigoOtpProtegido))
                    {
                        return Fallo();
                    }

                    // Evitar que un reintento interno de una
                    // validación anterior procese otro desafío.

                    if (desafioOriginal != null &&
                        desafioOriginal !=
                            recuperacion.CodigoOtpProtegido)
                    {
                        return Fallo(
                            "La recuperación cambió. " +
                            "Solicite un nuevo código.");
                    }

                    desafioOriginal ??=
                        recuperacion.CodigoOtpProtegido;

                    // =====================================
                    // 6. DESPROTEGER OTP
                    // =====================================

                    string codigoEsperado;

                    try
                    {
                        codigoEsperado = _protector
                            .CreateProtector(
                                usuarioId.ToString())
                            .Unprotect(
                                recuperacion.CodigoOtpProtegido);
                    }
                    catch (CryptographicException)
                    {
                        return Fallo();
                    }

                    var codigoValido =
                        RecuperacionPasswordPolicy
                            .CompararSeguro(
                                codigoEsperado,
                                request.Codigo);

                    // =====================================
                    // 7. REGISTRAR INTENTO INCORRECTO
                    // =====================================

                    if (!codigoValido)
                    {
                        recuperacion.IntentosFallidos++;

                        var intentosRestantes = Math.Max(
                            0,
                            _settings.MaxOtpAttempts -
                            recuperacion.IntentosFallidos);

                        if (intentosRestantes == 0)
                        {
                            recuperacion.CodigoOtpProtegido = null;

                            recuperacion.ResetTokenHash = null;

                            recuperacion.FechaExpiracionResetToken =
                                null;

                            RegistrarAuditoria(
                                context,
                                usuarioId,
                                AuditActions.OtpIntentosAgotados,
                                "Se alcanzó el máximo de intentos " +
                                "de validación OTP.");

                            return Fallo(
                                "Se alcanzó el máximo de intentos. " +
                                "Solicite un nuevo código.");
                        }

                        RegistrarAuditoria(context, usuarioId, AuditActions.OtpValidacionFallida,
                            $"Código incorrecto. Intentos restantes: {intentosRestantes}.");
                        // No lanzar excepción.
                        // Debemos confirmar el intento fallido.

                        return Fallo(
                            "Código incorrecto. Intentos restantes: " +
                            intentosRestantes);
                    }

                    // =====================================
                    // 8. GENERAR RESET TOKEN
                    // =====================================

                    resetTokenGenerado ??=
                        await userManager
                            .GeneratePasswordResetTokenAsync(usuario);

                    resetTokenHashGenerado ??=
                        RecuperacionPasswordPolicy
                            .CalcularHashToken(
                                resetTokenGenerado);

                    // =====================================
                    // 9. CONSUMIR OTP
                    // =====================================

                    recuperacion.CodigoOtpProtegido = null;

                    recuperacion.FechaValidacionOtp = ahora;

                    recuperacion.ResetTokenHash =
                        resetTokenHashGenerado;

                    recuperacion.FechaExpiracionResetToken =
                        ahora.AddMinutes(
                            _settings.ResetTokenExpirationMinutes);

                    RegistrarAuditoria(
                        context,
                        usuarioId,
                        AuditActions.ValidarOtpRecuperacion,
                        "OTP verificado y autorización temporal " +
                        "de recuperación emitida.");

                    return Exito(
                        resetTokenGenerado,
                        recuperacion.FechaExpiracionResetToken
                            .Value);
                },
                cancellationToken);
        }

        // =====================================================
        // 4. AUDITORÍA
        // =====================================================

        private void RegistrarAuditoria(
            IApplicationDbContext context,
            Guid usuarioId,
            string accion,
            string detalle)
        {
            context.Auditorias.Add(new Auditoria
            {
                UsuarioId = null, // El titular del desafío no equivale a identidad autenticada.

                Accion = accion,

                Entidad = "Usuario",

                EntidadId = usuarioId.ToString(),

                DatosAdicionales = AuditDetail.Verificado(detalle),

                DireccionIp =
                    _currentUserService.IpAddress,

                Navegador =
                    _currentUserService.UserAgent,

                FechaCreacion = DateTime.UtcNow
            });
        }

        // =====================================================
        // 5. RESULTADO EXITOSO
        // =====================================================

        private static ValidarOtpResultadoDto Exito(
            string resetToken,
            DateTime fechaExpiracion)
        {
            var segundos = Math.Max(
                0,
                (int)Math.Floor(
                    (fechaExpiracion - DateTime.UtcNow)
                        .TotalSeconds));

            return new ValidarOtpResultadoDto
            {
                Exitoso = true,

                Mensaje = "Código validado correctamente.",

                ResetToken = resetToken,

                ExpiraEnSegundos = segundos
            };
        }

        // =====================================================
        // 6. RESULTADO FALLIDO
        // =====================================================

        private static ValidarOtpResultadoDto Fallo(
            string? mensaje = null)
        {
            return new ValidarOtpResultadoDto
            {
                Exitoso = false,

                Mensaje = mensaje ??
                    RecuperacionPasswordPolicy
                        .MensajeOtpInvalido
            };
        }
    }
}