using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands
{
    // =====================================================
    // 1. COMMAND
    // =====================================================

    public record CambiarEstadoUsuarioCommand(
        Guid Id
    ) : IRequest<OperacionResultadoDto>;

    // =====================================================
    // 2. VALIDATOR
    // =====================================================

    public class CambiarEstadoUsuarioCommandValidator
        : AbstractValidator<CambiarEstadoUsuarioCommand>
    {
        public CambiarEstadoUsuarioCommandValidator()
        {
            RuleFor(x => x.Id)
                .NotEmpty()
                .WithMessage(
                    "El identificador del funcionario es obligatorio.");
        }
    }

    // =====================================================
    // 3. HANDLER
    // =====================================================

    public class CambiarEstadoUsuarioCommandHandler
        : IRequestHandler<
            CambiarEstadoUsuarioCommand,
            OperacionResultadoDto>
    {
        private readonly ISecurityTransactionExecutor _executor;

        private readonly IRevocacionSesionService
            _revocacionService;

        private readonly IInvalidacionRecuperacionService
            _invalidacionService;

        private readonly ICurrentUserService
            _currentUserService;

        public CambiarEstadoUsuarioCommandHandler(
            ISecurityTransactionExecutor executor,
            IRevocacionSesionService revocacionService,
            IInvalidacionRecuperacionService invalidacionService,
            ICurrentUserService currentUserService)
        {
            _executor = executor;
            _revocacionService = revocacionService;
            _invalidacionService = invalidacionService;
            _currentUserService = currentUserService;
        }

        public Task<OperacionResultadoDto> Handle(
            CambiarEstadoUsuarioCommand request,
            CancellationToken cancellationToken)
        {
            var actorId =
                _currentUserService.UsuarioIdGuid;

            if (!actorId.HasValue)
            {
                throw new AuthException(
                    AuthErrorCodes.TokenInvalido,
                    "No existe una identidad autenticada.",
                    401);
            }

            if (actorId.Value == request.Id)
            {
                throw new AuthException(
                    AuthErrorCodes.AccesoDenegado,
                    "No puede modificar el estado de su propia cuenta.",
                    403);
            }

            bool? estadoObjetivo = null;

            return _executor.ExecuteAsync(
                request.Id,
                async (context, userManager, ct) =>
                {
                    // 1. Consultar dentro de la transacción.

                    var usuario = await userManager
                        .FindByIdAsync(request.Id.ToString());

                    if (usuario == null)
                    {
                        return OperacionResultadoDto.Fallo(
                            "Funcionario no encontrado.");
                    }

                    // 2. Protección provisional de cuentas
                    // administrativas privilegiadas.

                    var esSuperAdmin = await userManager
                        .IsInRoleAsync(usuario, "SuperAdmin");

                    var esAdminSistemas = await userManager
                        .IsInRoleAsync(usuario, "AdminSistemas");

                    if (esSuperAdmin || esAdminSistemas)
                    {
                        throw new AuthException(
                            AuthErrorCodes.AccesoDenegado,
                            "Las cuentas administrativas requieren " +
                            "un procedimiento específico.",
                            403);
                    }

                    // 3. Cambiar el estado.

                    var ahora = DateTime.UtcNow;

                    estadoObjetivo ??= !usuario.EstadoActivo;

                    if (usuario.EstadoActivo == estadoObjetivo.Value)
                    {
                        return OperacionResultadoDto.Exito(
                            "El funcionario ya se encuentra en el estado solicitado.",
                            usuario.Id);
                    }

                    usuario.EstadoActivo = estadoObjetivo.Value;

                    var sesionesRevocadas = 0;
                    var recuperacionInvalidada = false;

                    // 4. Si se desactiva, invalidar
                    // las credenciales existentes.

                    if (!usuario.EstadoActivo)
                    {
                        sesionesRevocadas =
                            await _revocacionService
                                .PrepararRevocacionAsync(
                                    context,
                                    usuario.Id,
                                    MotivosRevocacionSesion
                                        .UsuarioDesactivado,
                                    ahora,
                                    ct);

                        recuperacionInvalidada =
                            await _invalidacionService
                                .PrepararInvalidacionAsync(
                                    context,
                                    usuario.Id,
                                    ahora,
                                    ct);

                        if (recuperacionInvalidada)
                        {
                            context.Auditorias.Add(
                                new Auditoria
                                {
                                    UsuarioId = actorId,

                                    Accion = AuditActions
                                        .InvalidarRecuperacionPassword,

                                    Entidad = "Usuario",

                                    EntidadId =
                                        usuario.Id.ToString(),

                                    DatosAdicionales =
                                        "Recuperación invalidada " +
                                        "por desactivación del funcionario.",

                                    DireccionIp =
                                        _currentUserService.IpAddress,

                                    Navegador =
                                        _currentUserService.UserAgent,

                                    FechaCreacion = ahora
                                });
                        }
                    }

                    // 5. Actualizar SecurityStamp y persistir
                    // mediante Identity en el mismo contexto.
                    //
                    // Se modifica también al reactivar para
                    // impedir restaurar credenciales anteriores.

                    var resultado = await userManager
                        .UpdateSecurityStampAsync(usuario);

                    if (!resultado.Succeeded)
                    {
                        foreach (var error in resultado.Errors)
                        {
                            if (error.Code == "ConcurrencyFailure")
                            {
                                throw new AuthException(
                                    AuthErrorCodes
                                        .ConflictoConcurrencia,
                                    "El funcionario fue modificado " +
                                    "por otra operación.",
                                    409);
                            }
                        }

                        throw new InvalidOperationException(
                            "No se pudo actualizar el estado " +
                            "de seguridad del funcionario.");
                    }

                    // La auditoría del cambio de EstadoActivo
                    // continúa a cargo de ApplicationDbContext.
                    //
                    // Las revocaciones se auditan explícitamente.
                    // El ejecutor confirma la transacción.

                    var estadoTexto = usuario.EstadoActivo
                        ? "activado"
                        : "desactivado";

                    return OperacionResultadoDto.Exito(
                        $"Acceso del funcionario " +
                        $"'{usuario.Nombres} {usuario.Apellidos}' " +
                        $"{estadoTexto} correctamente.",
                        usuario.Id,
                        new
                        {
                            usuario.EstadoActivo,
                            SesionesRevocadas = sesionesRevocadas,
                            RecuperacionInvalidada =
                                recuperacionInvalidada
                        });
                },
                cancellationToken);
        }
    }
}