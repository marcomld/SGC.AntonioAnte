using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Commands
{
    // No usar record posicional: evitar incluir contraseñas en ToString().
    public sealed class CambiarPasswordCommand : IRequest<OperacionResultadoDto>
    {
        public string PasswordActual { get; }
        public string NuevaPassword { get; }

        public CambiarPasswordCommand(string passwordActual, string nuevaPassword)
        {
            PasswordActual = passwordActual;
            NuevaPassword = nuevaPassword;
        }
    }

    public sealed class CambiarPasswordCommandValidator : AbstractValidator<CambiarPasswordCommand>
    {
        public CambiarPasswordCommandValidator()
        {
            RuleFor(x => x.PasswordActual)
                .NotEmpty().WithMessage("Ingrese su contraseña actual.")
                .MaximumLength(256).WithMessage("La contraseña actual no puede superar 256 caracteres.");
            RuleFor(x => x.NuevaPassword)
                .NotEmpty().WithMessage("Ingrese la nueva contraseña.")
                .MinimumLength(8).WithMessage("La nueva contraseña debe tener al menos 8 caracteres.")
                .MaximumLength(256).WithMessage("La nueva contraseña no puede superar 256 caracteres.");
        }
    }

    public sealed class CambiarPasswordCommandHandler : IRequestHandler<CambiarPasswordCommand, OperacionResultadoDto>
    {
        private readonly ISecurityTransactionExecutor _executor;
        private readonly ICurrentUserService _current;
        private readonly IRevocacionSesionService _revocacion;
        private readonly IInvalidacionRecuperacionService _invalidacion;

        public CambiarPasswordCommandHandler(
            ISecurityTransactionExecutor executor,
            ICurrentUserService current,
            IRevocacionSesionService revocacion,
            IInvalidacionRecuperacionService invalidacion)
        {
            _executor = executor;
            _current = current;
            _revocacion = revocacion;
            _invalidacion = invalidacion;
        }

        public Task<OperacionResultadoDto> Handle(CambiarPasswordCommand request, CancellationToken cancellationToken)
        {
            var usuarioId = _current.UsuarioIdGuid;
            var sesionId = _current.SesionId;
            if (!usuarioId.HasValue || usuarioId.Value == Guid.Empty ||
                !sesionId.HasValue || sesionId.Value == Guid.Empty)
                throw new AuthException("SESION_NO_ENCONTRADA", "No existe una sesión autorizada.", 401);

            return _executor.ExecuteAsync(usuarioId.Value, async (context, manager, ct) =>
            {
                var ahora = DateTime.UtcNow;
                var usuario = await manager.FindByIdAsync(usuarioId.Value.ToString());
                var sesion = await context.SesionesUsuario.AsNoTracking()
                    .SingleOrDefaultAsync(s => s.Id == sesionId.Value && s.UsuarioId == usuarioId.Value, ct);

                if (usuario == null || !usuario.EstadoActivo || !usuario.EmailConfirmed ||
                    string.IsNullOrWhiteSpace(usuario.Email) || string.IsNullOrWhiteSpace(usuario.SecurityStamp) ||
                    !await manager.HasPasswordAsync(usuario) || sesion == null ||
                    sesion.FechaRevocacion.HasValue || sesion.FechaExpiracion <= ahora ||
                    !string.Equals(sesion.SecurityStamp, usuario.SecurityStamp, StringComparison.Ordinal))
                    throw new AuthException("SESION_REVOCADA", "La sesión dejó de estar autorizada.", 401);

                if (await manager.IsLockedOutAsync(usuario))
                    throw new AuthException("CUENTA_BLOQUEADA", "La cuenta está bloqueada temporalmente.", 423);

                var hash = usuario.PasswordHash;
                var coincide = !string.IsNullOrEmpty(hash) &&
                    manager.PasswordHasher.VerifyHashedPassword(usuario, hash, request.PasswordActual)
                    != PasswordVerificationResult.Failed;

                if (!coincide)
                {
                    if (await manager.GetLockoutEnabledAsync(usuario))
                        ExigirExito(await manager.AccessFailedAsync(usuario));

                    context.Auditorias.Add(new Auditoria
                    {
                        UsuarioId = usuario.Id,
                        Accion = AuditActions.CambioPasswordFallido,
                        Entidad = "Usuario",
                        EntidadId = usuario.Id.ToString(),
                        DatosAdicionales = AuditDetail.Verificado("Contraseña actual incorrecta."),
                        DireccionIp = _current.IpAddress,
                        Navegador = _current.UserAgent,
                        FechaCreacion = ahora
                    });
                    if (await manager.IsLockedOutAsync(usuario))
                        context.Auditorias.Add(new Auditoria
                        {
                            UsuarioId = usuario.Id, Accion = AuditActions.CuentaBloqueada,
                            Entidad = "Usuario", EntidadId = usuario.Id.ToString(),
                            DatosAdicionales = AuditDetail.Verificado("Límite de intentos durante el cambio de contraseña."),
                            DireccionIp = _current.IpAddress, Navegador = _current.UserAgent, FechaCreacion = ahora
                        });
                    // Retornar, no lanzar: deben confirmarse el intento y su auditoría.
                    return new OperacionResultadoDto { Exitoso = false, Mensaje = "La contraseña actual no es correcta." };
                }

                if (manager.PasswordHasher.VerifyHashedPassword(usuario, hash!, request.NuevaPassword)
                    != PasswordVerificationResult.Failed)
                    return new OperacionResultadoDto { Exitoso = false, Mensaje = "La nueva contraseña debe ser diferente de la actual." };

                var cambio = await manager.ChangePasswordAsync(usuario, request.PasswordActual, request.NuevaPassword);
                if (!cambio.Succeeded)
                {
                    var errores = cambio.Errors.ToArray();
                    // Un fallo de persistencia o concurrencia no se debe presentar
                    // como un incumplimiento de la política de contraseña.
                    if (errores.Length > 0 && errores.All(e =>
                        e.Code.StartsWith("Password", StringComparison.Ordinal) &&
                        e.Code != "PasswordMismatch"))
                    {
                        var mensajes = errores.Select(e => TraducirErrorPassword(
                            e.Code, manager.Options.Password)).Distinct();
                        throw new AuthException("PASSWORD_NO_VALIDA", string.Join(" ", mensajes), 400);
                    }
                    ExigirExito(cambio);
                }

                ExigirExito(await manager.ResetAccessFailedCountAsync(usuario));
                var revocadas = await _revocacion.PrepararRevocacionAsync(context, usuario.Id,
                    MotivosRevocacionSesion.CambioPassword, ahora, ct);
                var invalidada = await _invalidacion.PrepararInvalidacionAsync(context, usuario.Id, ahora, ct);

                if (invalidada)
                    context.Auditorias.Add(new Auditoria
                    {
                        UsuarioId = usuario.Id,
                        Accion = AuditActions.InvalidarRecuperacionPassword,
                        Entidad = "Usuario", EntidadId = usuario.Id.ToString(),
                        DatosAdicionales = AuditDetail.Verificado("Cambio autenticado de contraseña."),
                        DireccionIp = _current.IpAddress, Navegador = _current.UserAgent,
                        FechaCreacion = ahora
                    });

                context.Auditorias.Add(new Auditoria
                {
                    UsuarioId = usuario.Id,
                    Accion = AuditActions.CambiarPassword,
                    Entidad = "Usuario", EntidadId = usuario.Id.ToString(),
                    DatosAdicionales = AuditDetail.Verificado($"Sesiones revocadas: {revocadas}. Recuperación invalidada: {invalidada}."),
                    DireccionIp = _current.IpAddress, Navegador = _current.UserAgent,
                    FechaCreacion = ahora
                });
                return new OperacionResultadoDto { Exitoso = true, Mensaje = "Contraseña actualizada. Inicie sesión nuevamente." };
            }, cancellationToken);
        }

        // Traducir códigos estables de Identity, sin exponer descripciones internas.
        // Los límites se obtienen de la configuración efectiva del servidor.
        private static string TraducirErrorPassword(string codigo, PasswordOptions opciones)
        {
            return codigo switch
            {
                "PasswordTooShort" => $"La nueva contraseña debe tener al menos {opciones.RequiredLength} caracteres.",
                "PasswordRequiresDigit" => "La nueva contraseña debe contener al menos un número (0-9).",
                "PasswordRequiresLower" => "La nueva contraseña debe contener al menos una letra minúscula (a-z).",
                "PasswordRequiresUpper" => "La nueva contraseña debe contener al menos una letra mayúscula (A-Z).",
                "PasswordRequiresNonAlphanumeric" => "La nueva contraseña debe contener al menos un carácter no alfanumérico.",
                "PasswordRequiresUniqueChars" => $"La nueva contraseña debe contener al menos {opciones.RequiredUniqueChars} caracteres diferentes.",
                _ => "La nueva contraseña no cumple la política de seguridad."
            };
        }

        private static void ExigirExito(IdentityResult resultado)
        {
            if (resultado.Succeeded) return;
            if (resultado.Errors.Any(x => x.Code == "ConcurrencyFailure"))
                throw new AuthException("CONFLICTO_CONCURRENCIA", "La cuenta cambió durante la operación. Intente nuevamente.", 409);
            throw new InvalidOperationException("No se pudo completar la actualización de seguridad.");
        }
    }
}
