using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Policies;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Usuarios;

namespace SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands;

public sealed record CorregirCorreoPendienteCommand(
    Guid Id, string? CorreoEsperado, string NuevoCorreo, string Motivo)
    : IRequest<OperacionResultadoDto>
{
    public override string ToString() => nameof(CorregirCorreoPendienteCommand);
}

public sealed class CorregirCorreoPendienteCommandValidator : AbstractValidator<CorregirCorreoPendienteCommand>
{
    public CorregirCorreoPendienteCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.CorreoEsperado).MaximumLength(256);
        RuleFor(x => x.NuevoCorreo).NotEmpty().MaximumLength(256).EmailAddress()
            .Must(x => x != null && !x.Any(char.IsWhiteSpace) && !x.Any(char.IsControl))
            .WithMessage("Ingrese un correo electrónico válido, sin espacios.");
        RuleFor(x => x.Motivo).Must(MotivosCorreccionCorreo.EsValido)
            .WithMessage("Seleccione un motivo de corrección válido.");
    }
}

public sealed class CorregirCorreoPendienteCommandHandler
    : IRequestHandler<CorregirCorreoPendienteCommand, OperacionResultadoDto>
{
    private readonly IAuthorizationTransactionExecutor _executor;
    private readonly IInvalidacionAutorizacionService _invalidacion;
    private readonly ICurrentUserService _actual;

    public CorregirCorreoPendienteCommandHandler(IAuthorizationTransactionExecutor executor,
        IInvalidacionAutorizacionService invalidacion, ICurrentUserService actual)
    {
        _executor = executor;
        _invalidacion = invalidacion;
        _actual = actual;
    }

    public Task<OperacionResultadoDto> Handle(CorregirCorreoPendienteCommand request,
        CancellationToken cancellationToken)
    {
        return _executor.ExecuteAsync(async (db, manager, roles, ct) =>
        {
            var actor = await AdministracionFuncionarioPolicy.ExigirActorAsync(db, manager, _actual, ct);
            await AdministracionFuncionarioPolicy.ExigirPermisosAsync(manager, actor, Permissions.Usuarios.CambiarCorreo);
            if (!await manager.IsInRoleAsync(actor, "SuperAdmin") || actor.Id == request.Id)
                throw Denegado();

            var usuario = await manager.FindByIdAsync(request.Id.ToString());
            if (usuario == null)
                throw new AuthException("USUARIO_NO_DISPONIBLE", "Funcionario no encontrado.", 404);

            if (await manager.IsInRoleAsync(usuario, "SuperAdmin") ||
                await manager.IsInRoleAsync(usuario, "AdminSistemas"))
                throw Denegado();

            // No habilitar cambio de identidad de cuentas ya activadas por esta ruta.
            // Su procedimiento excepcional se consolidará con correo obligatorio y MFA.
            if (!usuario.EstadoActivo || usuario.EmailConfirmed || await manager.HasPasswordAsync(usuario))
                throw new AuthException("CORRECCION_CORREO_NO_DISPONIBLE",
                    "Solo se puede corregir el correo de una cuenta activa pendiente de su primera activación.", 409);

            if (!string.Equals(usuario.Email ?? string.Empty, request.CorreoEsperado ?? string.Empty,
                StringComparison.Ordinal))
                throw new AuthException(AuthErrorCodes.ConflictoConcurrencia,
                    "El correo cambió desde que se abrió el formulario. Actualice el listado.", 409);

            if (!MotivosCorreccionCorreo.EsValido(request.Motivo) ||
                string.IsNullOrWhiteSpace(request.NuevoCorreo) || request.NuevoCorreo.Length > 256 ||
                request.NuevoCorreo.Any(char.IsWhiteSpace) || request.NuevoCorreo.Any(char.IsControl) ||
                !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(request.NuevoCorreo))
                throw new AuthException(AuthErrorCodes.ValidacionFallida, "Revise el correo y el motivo.", 400);

            var correo = request.NuevoCorreo;
            if (string.Equals(manager.NormalizeEmail(correo), manager.NormalizeEmail(usuario.Email),
                StringComparison.Ordinal))
                return OperacionResultadoDto.Fallo("El nuevo correo debe ser diferente del actual.");

            var duplicado = await manager.FindByEmailAsync(correo);
            if (duplicado != null && duplicado.Id != usuario.Id)
                return OperacionResultadoDto.Fallo("El correo electrónico ya se encuentra registrado.");

            // Las invitaciones y verificaciones se vinculan al correo y al SecurityStamp.
            // Al cambiar el sello no podrán utilizarse los desafíos anteriores, incluso
            // si el correo original se restaura posteriormente.
            usuario.Email = correo;
            usuario.EmailConfirmed = false;
            var revocadas = await _invalidacion.PrepararInvalidacionAsync(db, manager, usuario,
                MotivosRevocacionSesion.CambioCorreo, ct);

            db.Auditorias.Add(new Auditoria
            {
                UsuarioId = actor.Id,
                Accion = AuditActions.CorregirCorreoPendiente,
                Entidad = "Usuario",
                EntidadId = usuario.Id.ToString(),
                DatosAdicionales = AuditDetail.Verificado(
                    $"Corrección previa a la activación. Motivo: {request.Motivo}. Sesiones revocadas: {revocadas}."),
                DireccionIp = _actual.IpAddress,
                Navegador = _actual.UserAgent,
                FechaCreacion = DateTime.UtcNow
            });

            // El ejecutor confirma la modificación, revocaciones y auditorías juntas.
            // SMTP por separado, mediante el reenvío de activación existente.
            return OperacionResultadoDto.Exito(
                "Correo corregido. El enlace anterior ya no es válido. Solicite el reenvío de activación.", usuario.Id);
        }, cancellationToken);
    }

    private static AuthException Denegado() => new(AuthErrorCodes.AccesoDenegado,
        "No está autorizado para corregir el correo de esa cuenta.", 403);
}
