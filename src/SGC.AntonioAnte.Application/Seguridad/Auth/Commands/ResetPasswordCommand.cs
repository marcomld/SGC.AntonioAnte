using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Policies;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Commands
{
    // =====================================================
    // 1. COMMAND
    // =====================================================

    public record ResetPasswordCommand(
        string Email,
        string Token,
        string NuevaPassword
    ) : IRequest<bool>
    {
        public override string ToString() => nameof(ResetPasswordCommand);
    }

    // =====================================================
    // 2. VALIDATOR
    // =====================================================

    public class ResetPasswordCommandValidator
        : AbstractValidator<ResetPasswordCommand>
    {
        public ResetPasswordCommandValidator()
        {
            RuleFor(v => v.Email)
                .NotEmpty()
                .WithMessage(
                    "El correo electrónico es obligatorio.")
                .EmailAddress()
                .WithMessage(
                    "El formato del correo no es válido.")
                .MaximumLength(256)
                .WithMessage(
                    "El correo electrónico supera la longitud permitida.");

            RuleFor(v => v.Token)
                .NotEmpty()
                .WithMessage(
                    "La autorización de recuperación es obligatoria.")
                .MaximumLength(4096)
                .WithMessage(
                    "La autorización de recuperación no es válida.");

            RuleFor(v => v.NuevaPassword)
                .NotEmpty()
                .WithMessage(
                    "La nueva contraseña es obligatoria.")
                .MinimumLength(8)
                .WithMessage(
                    "La contraseña debe tener al menos 8 caracteres.")
                .MaximumLength(256)
                .WithMessage(
                    "La contraseña supera la longitud permitida.");
        }
    }

    // =====================================================
    // 3. HANDLER
    // =====================================================

    public class ResetPasswordCommandHandler
        : IRequestHandler<ResetPasswordCommand, bool>
    {
        private readonly UserManager<Usuario> _userManager;
        private readonly ISecurityTransactionExecutor _executor;
        private readonly IRevocacionSesionService _revocacionService;
        private readonly ICurrentUserService _currentUserService;

        public ResetPasswordCommandHandler(
            UserManager<Usuario> userManager,
            ISecurityTransactionExecutor executor,
            IRevocacionSesionService revocacionService,
            ICurrentUserService currentUserService)
        {
            _userManager = userManager;
            _executor = executor;
            _revocacionService = revocacionService;
            _currentUserService = currentUserService;
        }

        public async Task<bool> Handle(
            ResetPasswordCommand request,
            CancellationToken cancellationToken)
        {
            var email = request.Email.Trim();

            // Localizar el usuario para identificar
            // el recurso de bloqueo transaccional.

            var usuarioLocalizado =
                await _userManager.FindByEmailAsync(email);

            if (usuarioLocalizado == null ||
                !usuarioLocalizado.EstadoActivo ||
                !await _userManager.HasPasswordAsync(usuarioLocalizado))
            {
                throw TokenInvalido();
            }

            var usuarioId = usuarioLocalizado.Id;

            // El usuario será consultado nuevamente
            // dentro del scope y transacción compartidos.

            return await _executor.ExecuteAsync(
                usuarioId,
                async (context, userManager, ct) =>
                {
                    // =====================================
                    // 1. VALIDAR USUARIO
                    // =====================================

                    var usuario = await userManager
                        .FindByEmailAsync(email);

                    if (usuario == null ||
                        usuario.Id != usuarioId ||
                        !usuario.EstadoActivo ||
                        !await userManager.HasPasswordAsync(usuario))
                    {
                        throw TokenInvalido();
                    }

                    // =====================================
                    // 2. VALIDAR RECUPERACIÓN PERSISTIDA
                    // =====================================

                    var recuperacion = await context
                        .RecuperacionesPassword
                        .SingleOrDefaultAsync(
                            x => x.UsuarioId == usuario.Id,
                            ct);

                    var ahora = DateTime.UtcNow;

                    if (recuperacion == null ||
                        !recuperacion.FechaValidacionOtp.HasValue ||
                        recuperacion.FechaUtilizacion.HasValue ||
                        string.IsNullOrEmpty(
                            recuperacion.ResetTokenHash) ||
                        !recuperacion
                            .FechaExpiracionResetToken.HasValue ||
                        recuperacion
                            .FechaExpiracionResetToken.Value <= ahora)
                    {
                        throw TokenInvalido();
                    }

                    // =====================================
                    // 3. COMPROBAR SECURITY STAMP
                    // =====================================

                    var securityStamp =
                        await userManager
                            .GetSecurityStampAsync(usuario);

                    if (recuperacion.SecurityStamp !=
                        securityStamp)
                    {
                        throw TokenInvalido();
                    }

                    // =====================================
                    // 4. VERIFICAR HASH DEL RESET TOKEN
                    // =====================================

                    var hashRecibido =
                        RecuperacionPasswordPolicy
                            .CalcularHashToken(request.Token);

                    if (!RecuperacionPasswordPolicy
                        .CompararSeguro(
                            recuperacion.ResetTokenHash,
                            hashRecibido))
                    {
                        throw TokenInvalido();
                    }

                    // =====================================
                    // 5. VALIDACIÓN CRIPTOGRÁFICA
                    // =====================================

                    var tokenValido =
                        await userManager.VerifyUserTokenAsync(
                            usuario,
                            userManager.Options.Tokens
                                .PasswordResetTokenProvider,
                            UserManager<Usuario>
                                .ResetPasswordTokenPurpose,
                            request.Token);

                    if (!tokenValido)
                    {
                        throw TokenInvalido();
                    }

                    // =====================================
                    // 6. IMPEDIR REUTILIZACIÓN DE PASSWORD
                    // =====================================

                    if (!string.IsNullOrEmpty(
                            usuario.PasswordHash))
                    {
                        var verificacion =
                            userManager.PasswordHasher
                                .VerifyHashedPassword(
                                    usuario,
                                    usuario.PasswordHash,
                                    request.NuevaPassword);

                        if (verificacion !=
                            PasswordVerificationResult.Failed)
                        {
                            throw new AuthException(
                                AuthErrorCodes.PasswordReutilizada,
                                "La nueva contraseña no puede ser " +
                                "igual a la contraseña anterior.",
                                400);
                        }
                    }

                    // =====================================
                    // 7. CONSUMIR AUTORIZACIÓN
                    // =====================================

                    recuperacion.FechaUtilizacion = ahora;

                    recuperacion.ResetTokenHash = null;

                    recuperacion.CodigoOtpProtegido = null;

                    recuperacion
                        .FechaExpiracionResetToken = null;

                    // =====================================
                    // 8. PREPARAR DESBLOQUEO
                    // =====================================

                    usuario.AccessFailedCount = 0;

                    usuario.LockoutEnd = null;

                    // =====================================
                    // 9. PREPARAR REVOCACIÓN DE SESIONES
                    // =====================================

                    var sesionesRevocadas =
                        await _revocacionService
                            .PrepararRevocacionAsync(
                                context,
                                usuario.Id,
                                MotivosRevocacionSesion
                                    .RecuperacionPassword,
                                ahora,
                                ct);

                    // =====================================
                    // 10. PREPARAR AUDITORÍA
                    // =====================================

                    context.Auditorias.Add(
                        new Auditoria
                        {
                            UsuarioId = null, // Recuperación pública: el destino se indica en EntidadId.

                            Accion =
                                AuditActions.RestablecerPassword,

                            Entidad = "Usuario",

                            EntidadId =
                                usuario.Id.ToString(),

                            DatosAdicionales =
                                AuditDetail.Verificado("Contraseña restablecida mediante " +
                                "OTP validado y autorización temporal " +
                                "de un solo uso. " +
                                $"Sesiones revocadas: {sesionesRevocadas}."),

                            DireccionIp =
                                _currentUserService.IpAddress,

                            Navegador =
                                _currentUserService.UserAgent,

                            FechaCreacion =
                                ahora
                        });

                    // =====================================
                    // 11. ESTABLECER O RESTABLECER CONTRASEÑA
                    // =====================================

                    // La recuperación no puede establecer una primera contraseña.
                    var correoPendiente = !usuario.EmailConfirmed;
                    // La autorización OTP fue comprobada contra este usuario, correo y SecurityStamp.
                    // La confirmación se guarda únicamente si también se establece la contraseña.
                    usuario.EmailConfirmed = true;
                    if (correoPendiente)
                    {
                        context.Auditorias.Add(new Auditoria
                        {
                            UsuarioId = null,
                            Accion = AuditActions.VerificarCorreo,
                            Entidad = "Usuario", EntidadId = usuario.Id.ToString(),
                            DatosAdicionales = AuditDetail.Verificado("Correo verificado mediante OTP y contraseña establecida correctamente."),
                            DireccionIp = _currentUserService.IpAddress,
                            Navegador = _currentUserService.UserAgent, FechaCreacion = ahora
                        });
                    }
                    var resultado =
                        await userManager.ResetPasswordAsync(
                            usuario,
                            request.Token,
                            request.NuevaPassword);

                    if (!resultado.Succeeded)
                    {
                        ProcesarErrorIdentity(resultado, userManager.Options.Password);
                    }

                    // No se confirma la transacción aquí.
                    // El ejecutor se encarga del guardado
                    // final y CommitAsync.

                    return true;
                },
                cancellationToken);
        }

        // =====================================================
        // 4. TRATAMIENTO DE ERRORES
        // =====================================================

        private static ValidationException TokenInvalido()
        {
            return new ValidationException(
                RecuperacionPasswordPolicy
                    .MensajeTokenInvalido);
        }

        private static void ProcesarErrorIdentity(
            IdentityResult resultado, PasswordOptions opciones)
        {
            var error = resultado.Errors.FirstOrDefault();

            switch (error?.Code)
            {
                case "InvalidToken":
                    throw TokenInvalido();

                case "ConcurrencyFailure":
                    throw new AuthException(
                        AuthErrorCodes.ConflictoConcurrencia,
                        "La cuenta o la recuperación fueron " +
                        "modificadas por otra operación. " +
                        "Intente nuevamente.",
                        409);

                case "PasswordTooShort":
                    throw new AuthException("PASSWORD_POLITICA_INVALIDA", 
                        $"La contraseña debe tener al menos {opciones.RequiredLength} caracteres.", 400);

                case "PasswordRequiresNonAlphanumeric":
                    throw new AuthException("PASSWORD_POLITICA_INVALIDA", 
                        "La contraseña debe contener " +
                        "un carácter especial.", 400);

                case "PasswordRequiresDigit":
                    throw new AuthException("PASSWORD_POLITICA_INVALIDA", 
                        "La contraseña debe contener " +
                        "al menos un número.", 400);

                case "PasswordRequiresUpper":
                    throw new AuthException("PASSWORD_POLITICA_INVALIDA", 
                        "La contraseña debe contener " +
                        "una letra mayúscula.", 400);

                case "PasswordRequiresLower":
                    throw new AuthException("PASSWORD_POLITICA_INVALIDA", 
                        "La contraseña debe contener " +
                        "una letra minúscula.", 400);

                case "PasswordRequiresUniqueChars":
                    throw new AuthException("PASSWORD_POLITICA_INVALIDA", 
                        $"La contraseña debe contener al menos {opciones.RequiredUniqueChars} caracteres diferentes.", 400);

                default:
                    throw new InvalidOperationException(
                        "No se pudo completar la actualización " +
                        "de credenciales.");
            }
        }
    }
}
