using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Application.Seguridad.Auth.Services;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Policies;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Auth;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Commands;

public sealed record SolicitarRecuperacionExcepcionalMfaCommand(Guid Id, string CorreoEsperado,
    string Motivo, string Referencia, bool IdentidadVerificada, string Password, string Codigo)
    : IRequest<MfaRecuperacionExcepcionalResultadoDto>
{
    public override string ToString() => nameof(SolicitarRecuperacionExcepcionalMfaCommand);
}

public sealed class SolicitarRecuperacionExcepcionalMfaValidator : AbstractValidator<SolicitarRecuperacionExcepcionalMfaCommand>
{
    public SolicitarRecuperacionExcepcionalMfaValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithMessage("El funcionario es obligatorio.");
        RuleFor(x => x.CorreoEsperado).NotEmpty().WithMessage("El correo es obligatorio.").MaximumLength(256).WithMessage("El correo no puede exceder 256 caracteres.").EmailAddress().WithMessage("El correo no tiene un formato válido.");
        RuleFor(x => x.Motivo).NotEmpty().WithMessage("Selecciona un motivo.").Matches(@"\A(PERDIDA_DISPOSITIVO|ROBO_DISPOSITIVO|SIN_ACCESO_AUTENTICADOR)\z").WithMessage("Selecciona un motivo válido.");
        RuleFor(x => x.Referencia).NotEmpty().WithMessage("La referencia es obligatoria.").Matches(@"\A[A-Za-z0-9][A-Za-z0-9/_-]{3,39}\z").WithMessage("Ingresa una referencia válida de 4 a 40 caracteres.");
        RuleFor(x => x.IdentidadVerificada).Equal(true).WithMessage("Debes confirmar la verificación de identidad del titular.");
        RuleFor(x => x.Password).NotEmpty().WithMessage("Ingresa tu contraseña actual.").MaximumLength(256).WithMessage("La contraseña no puede exceder 256 caracteres.");
        RuleFor(x => x.Codigo).NotEmpty().WithMessage("Ingresa el código de tu autenticador.").Matches(@"\A[0-9]{6}\z").WithMessage("El código debe contener exactamente seis dígitos.");
    }
}

public sealed class SolicitarRecuperacionExcepcionalMfaHandler :
    IRequestHandler<SolicitarRecuperacionExcepcionalMfaCommand, MfaRecuperacionExcepcionalResultadoDto>
{
    private readonly IAuthorizationTransactionExecutor _executor;
    private readonly ICurrentUserService _actual;
    private readonly IInvalidacionAutorizacionService _invalidacion;
    private readonly MfaDesafioService _desafios;
    private readonly MfaTotpService _totp;
    private readonly IEmailService _email;

    // El resultado privado nunca se devuelve desde la API ni se escribe en registros.
    private sealed record Emision(int Estado, string? Email = null, string? Codigo = null)
    {
        public override string ToString() => nameof(Emision);
    }

    public SolicitarRecuperacionExcepcionalMfaHandler(IAuthorizationTransactionExecutor executor,
        ICurrentUserService actual, IInvalidacionAutorizacionService invalidacion, MfaDesafioService desafios,
        MfaTotpService totp, IEmailService email)
    {
        _executor = executor; _actual = actual; _invalidacion = invalidacion;
        _desafios = desafios; _totp = totp; _email = email;
    }

    public async Task<MfaRecuperacionExcepcionalResultadoDto> Handle(SolicitarRecuperacionExcepcionalMfaCommand request, CancellationToken ct)
    {
        // Reglas de negocio también en el handler: nunca depender de la casilla
        // de la interfaz ni de que un invocador haya ejecutado el validador.
        if (!request.IdentidadVerificada || request.Id == Guid.Empty ||
            request.Motivo is not ("PERDIDA_DISPOSITIVO" or "ROBO_DISPOSITIVO" or "SIN_ACCESO_AUTENTICADOR") ||
            request.Referencia == null || request.Referencia.Length is < 4 or > 40 ||
            !Regex.IsMatch(request.Referencia, @"\A[A-Za-z0-9][A-Za-z0-9/_-]{3,39}\z") ||
            string.IsNullOrWhiteSpace(request.CorreoEsperado) || request.CorreoEsperado.Length > 256 ||
            string.IsNullOrEmpty(request.Password) || request.Password.Length > 256 ||
            request.Codigo == null || !Regex.IsMatch(request.Codigo, @"\A[0-9]{6}\z"))
            throw new AuthException(AuthErrorCodes.ValidacionFallida, "Los datos de autorización no son válidos.", 400);

        var res = await _executor.ExecuteAsync(async (db, manager, roles, token) =>
        {
            var actor = await AdministracionFuncionarioPolicy.ExigirActorAsync(db, manager, _actual, token);
            await AdministracionFuncionarioPolicy.ExigirPermisosAsync(manager, actor, Permissions.Usuarios.RecuperacionAdministrativa);
            if (actor.Id == request.Id || !await manager.IsInRoleAsync(actor, "SuperAdmin") ||
                !actor.EmailConfirmed || string.IsNullOrWhiteSpace(actor.Email) ||
                string.IsNullOrWhiteSpace(actor.SecurityStamp) ||
                !await manager.HasPasswordAsync(actor) ||
                await _totp.ConsultarEstadoAsync(manager, actor, token) != EstadoTotpCuenta.Activo)
                throw new AuthException(AuthErrorCodes.AccesoDenegado, "No está autorizado para recuperar este autenticador.", 403);

            var u = await manager.FindByIdAsync(request.Id.ToString()) ??
                throw new AuthException(AuthErrorCodes.AccesoDenegado, "La cuenta no está disponible.", 403);
            await _desafios.ExigirDestinoRecuperableAsync(manager, u, token);
            if (!string.Equals(u.Email, request.CorreoEsperado, StringComparison.Ordinal))
                throw new AuthException(AuthErrorCodes.ConflictoConcurrencia, "El correo cambió. Consulte nuevamente el perfil.", 409);
            await _desafios.ExigirReenvioDisponibleAsync(manager, u);

            // Revalidación sin rehash antes del segundo factor; jamás admite respaldo.
            if (string.IsNullOrEmpty(actor.PasswordHash) ||
                manager.PasswordHasher.VerifyHashedPassword(actor, actor.PasswordHash, request.Password)
                    == PasswordVerificationResult.Failed)
            {
                if (await manager.GetLockoutEnabledAsync(actor)) ExigirIdentity(await manager.AccessFailedAsync(actor));
                Auditar(db, actor.Id, u.Id, AuditActions.MfaCambioReautenticacionFallida, "Reautenticación administrativa rechazada.");
                return new Emision(await manager.IsLockedOutAsync(actor) ? 423 : 400);
            }
            var prueba = new MfaPruebaPrimaria(actor.Id, Guid.NewGuid(), actor.SecurityStamp!, DateTimeOffset.UtcNow.AddMinutes(5));
            var verificado = await _totp.VerificarAsync(db, manager, actor, prueba, request.Codigo, token);
            if (verificado != ResultadoTotp.Valido)
                return new Emision(verificado is ResultadoTotp.Bloqueado or ResultadoTotp.IntentosAgotados ? 429 : 400);
            ExigirIdentity(await manager.ResetAccessFailedCountAsync(actor));

            // No desactivar MFA ni tocar el secreto viejo. El sello invalida todos los
            // desafíos anteriores y la autorización se vincula al nuevo sello.
            await _totp.EliminarCambioAsync(manager, u);
            await _invalidacion.PrepararInvalidacionAsync(db, manager, u,
                MotivosRevocacionSesion.MfaRecuperacionExcepcional, token);
            var codigo = await _desafios.EmitirRecuperacionAsync(manager, u, token);
            Auditar(db, actor.Id, u.Id, AuditActions.MfaRecuperacionExcepcionalSolicitada,
                $"Identidad verificada por el operador; motivo: {request.Motivo}; referencia: {request.Referencia}.");
            return new Emision(200, u.Email, codigo);
        }, ct);

        // Los intentos fallidos del actor deben confirmarse antes de responder.
        if (res.Estado == 423)
            throw new AuthException(AuthErrorCodes.CuentaBloqueada, "La cuenta administrativa está bloqueada.", 423);
        if (res.Estado == 429)
            throw new AuthException("MFA_INTENTOS_AGOTADOS", "Intente más tarde.", 429);
        if (res.Estado != 200 || res.Email == null || res.Codigo == null)
            throw new AuthException("MFA_CODIGO_INVALIDO", "No se pudo confirmar tu identidad. Revisa tu contraseña actual y utiliza un código nuevo de tu autenticador.", 400);

        // SMTP fuera de la transacción. El código es base64url y no se inserta en una URL.
        // Si no se confirma entrega, no se revierte lo ya comprometido ni se revela el código.
        try
        {
            await _email.EnviarCorreoAsync(res.Email, "SGC Antonio Ante - autorización excepcional de autenticador",
                "<p>Sistemas ha autorizado una sustitución excepcional de tu autenticador.</p>" +
                "<p>Inicia sesión con tu cédula y contraseña en la dirección institucional habitual. En la verificación en dos pasos, elige Recuperación autorizada por Sistemas.</p>" +
                $"<p>Autorización de un solo uso (15 minutos): <strong>{res.Codigo}</strong></p>" +
                "<p>No compartas esta autorización, tu contraseña ni códigos con nadie, incluido el personal de soporte.</p>" +
                "<p>Si no solicitaste este cambio, contacta inmediatamente a Sistemas.</p>");
            return new MfaRecuperacionExcepcionalResultadoDto { CorreoConfirmado = true };
        }
        catch (Exception) { return new MfaRecuperacionExcepcionalResultadoDto { CorreoConfirmado = false }; }
    }

    private void Auditar(IApplicationDbContext db, Guid actor, Guid destino, string accion, string detalle) =>
        db.Auditorias.Add(new Auditoria
        {
            UsuarioId = actor, Entidad = "Usuario", EntidadId = destino.ToString("D"), Accion = accion,
            DatosAdicionales = AuditDetail.Verificado(detalle), DireccionIp = _actual.IpAddress,
            Navegador = _actual.UserAgent, FechaCreacion = DateTime.UtcNow
        });

    private static void ExigirIdentity(IdentityResult resultado)
    {
        if (resultado.Succeeded) return;
        if (resultado.Errors.Any(e => e.Code == "ConcurrencyFailure"))
            throw new AuthException(AuthErrorCodes.ConflictoConcurrencia, "La cuenta cambió durante la operación.", 409);
        throw new InvalidOperationException("No se pudo actualizar la seguridad.");
    }
}
