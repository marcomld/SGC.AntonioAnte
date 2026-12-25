using FluentValidation;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Policies;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands
{
    // =====================================================
    // 1. COMMAND
    // =====================================================

    public record UpdateUsuarioCommand(
        Guid Id,
        string Nombres,
        string Apellidos,
        string Email,
        Guid? DepartamentoId
    ) : IRequest<OperacionResultadoDto>;

    // =====================================================
    // 2. VALIDATOR
    // =====================================================

    public class UpdateUsuarioCommandValidator
        : AbstractValidator<UpdateUsuarioCommand>
    {
        public UpdateUsuarioCommandValidator()
        {
            RuleFor(x => x.Id)
                .NotEmpty()
                .WithMessage(
                    "El identificador del funcionario es obligatorio.");

            RuleFor(x => x.Nombres)
                .NotEmpty()
                .WithMessage(
                    "Los nombres del funcionario son obligatorios.")
                .MaximumLength(150)
                .WithMessage(
                    "Los nombres no pueden exceder los 150 caracteres.");

            RuleFor(x => x.Apellidos)
                .NotEmpty()
                .WithMessage(
                    "Los apellidos del funcionario son obligatorios.")
                .MaximumLength(150)
                .WithMessage(
                    "Los apellidos no pueden exceder los 150 caracteres.");

            RuleFor(x => x.Email)
                .NotEmpty()
                .WithMessage(
                    "El correo electrónico es obligatorio.")
                .EmailAddress()
                .WithMessage(
                    "El formato del correo electrónico no es válido.")
                .MaximumLength(256);

            RuleFor(x => x.DepartamentoId)
                .Must(x => x.HasValue && x.Value != Guid.Empty)
                .WithMessage(
                    "El departamento es obligatorio.");
        }
    }

    // =====================================================
    // 3. HANDLER
    // =====================================================

    public class UpdateUsuarioCommandHandler
        : IRequestHandler<
            UpdateUsuarioCommand,
            OperacionResultadoDto>
    {
        private readonly ISecurityTransactionExecutor _executor;

        private readonly IRevocacionSesionService
            _revocacionService;

        private readonly IInvalidacionRecuperacionService
            _invalidacionService;

        private readonly ICurrentUserService
            _currentUserService;

        public UpdateUsuarioCommandHandler(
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
            UpdateUsuarioCommand request,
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

            return _executor.ExecuteAsync(
                request.Id,
                async (context, userManager, ct) =>
                {
                    await context.BloquearGestionDepartamentosAsync(ct);
                    var actorAdministrativo = await AdministracionFuncionarioPolicy.ExigirActorAsync(context, userManager, _currentUserService, ct);
                    await AdministracionFuncionarioPolicy.ExigirPermisosAsync(userManager, actorAdministrativo, Permissions.Usuarios.Edicion);

                    // =====================================
                    // 1. CONSULTAR FUNCIONARIO
                    // =====================================

                    var usuario = await userManager
                        .FindByIdAsync(request.Id.ToString());

                    if (usuario == null)
                    {
                        return OperacionResultadoDto.Fallo(
                            "El funcionario especificado no existe.");
                    }

                    // =====================================
                    // 2. PROTEGER CUENTAS PRIVILEGIADAS
                    // =====================================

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

                    // =====================================
                    // 3. NORMALIZAR DATOS
                    // =====================================

                    var nombres = request.Nombres.Trim();

                    var apellidos = request.Apellidos.Trim();

                    var email = request.Email.Trim();

                    var emailNormalizado =
                        userManager.NormalizeEmail(email);

                    var emailAnteriorNormalizado =
                        userManager.NormalizeEmail(usuario.Email);

                    // =====================================
                    // 4. DETECTAR CAMBIOS
                    // =====================================

                    var cambioNombres =
                        usuario.Nombres != nombres;

                    var cambioApellidos =
                        usuario.Apellidos != apellidos;

                    var cambioEmail =
                        !string.Equals(
                            emailAnteriorNormalizado,
                            emailNormalizado,
                            StringComparison.Ordinal);

                    var cambioDepartamento =
                        usuario.DepartamentoId !=
                            request.DepartamentoId;

                    // Validar campos realmente modificados dentro de la transacción.
                    if (cambioDepartamento)
                        await AdministracionFuncionarioPolicy.ExigirPermisosAsync(userManager, actorAdministrativo, Permissions.Usuarios.CambiarDepartamento);

                    if (cambioEmail)
                        await AdministracionFuncionarioPolicy.ExigirPermisosAsync(userManager, actorAdministrativo, Permissions.Usuarios.CambiarCorreo);

                    if (!cambioNombres &&
                        !cambioApellidos &&
                        !cambioEmail &&
                        !cambioDepartamento)
                    {
                        return OperacionResultadoDto.Exito(
                            "No se detectaron cambios en el funcionario.",
                            usuario.Id);
                    }

                    // =====================================
                    // 5. VALIDAR CAMBIO DE CORREO
                    // =====================================

                    if (cambioEmail)
                    {
                        var actor = await userManager
                            .FindByIdAsync(
                                actorId.Value.ToString());

                        if (actor == null ||
                            !actor.EstadoActivo ||
                            !await userManager.IsInRoleAsync(
                                actor,
                                "SuperAdmin"))
                        {
                            throw new AuthException(
                                AuthErrorCodes.AccesoDenegado,
                                "No posee autorización para modificar " +
                                "el correo de recuperación.",
                                403);
                        }

                        var usuarioConCorreo =
                            await userManager
                                .FindByEmailAsync(email);

                        if (usuarioConCorreo != null &&
                            usuarioConCorreo.Id != usuario.Id)
                        {
                            return OperacionResultadoDto.Fallo(
                                "El correo electrónico ya se " +
                                "encuentra registrado.");
                        }
                    }

                    // =====================================
                    // 6. VALIDAR DEPARTAMENTO
                    // =====================================

                    Departamento? departamentoObj = null;

                    if (request.DepartamentoId.HasValue)
                    {
                        departamentoObj = await context
                            .Departamentos
                            .FirstOrDefaultAsync(
                                d => d.Id ==
                                    request.DepartamentoId.Value,
                                ct);

                        if (departamentoObj == null)
                        {
                            return OperacionResultadoDto.Fallo(
                                "El departamento municipal " +
                                "seleccionado no existe.");
                        }

                        if (cambioDepartamento &&
                            !departamentoObj.EstadoActivo)
                        {
                            return OperacionResultadoDto.Fallo(
                                "No se puede asignar un departamento " +
                                "que se encuentra inactivo.");
                        }
                    }

                    // =====================================
                    // 7. ASIGNAR VALORES
                    // =====================================

                    usuario.Nombres = nombres;
                    usuario.Apellidos = apellidos;

                    if (cambioEmail)
                    {
                        usuario.Email = email;

                        // Un correo diferente no debe conservar
                        // la confirmación del correo anterior.
                        usuario.EmailConfirmed = false;
                    }

                    if (cambioDepartamento)
                    {
                        usuario.DepartamentoId =
                            departamentoObj?.Id;

                        usuario.Departamento =
                            departamentoObj;
                    }

                    // =====================================
                    // 8. PREPARAR REVOCACIONES
                    // =====================================

                    var requiereRevocacion =
                        cambioEmail || cambioDepartamento;

                    var sesionesRevocadas = 0;

                    var recuperacionInvalidada = false;

                    var ahora = DateTime.UtcNow;

                    if (requiereRevocacion)
                    {
                        var motivo = cambioEmail
                            ? MotivosRevocacionSesion.CambioCorreo
                            : MotivosRevocacionSesion
                                .CambioDepartamento;

                        sesionesRevocadas =
                            await _revocacionService
                                .PrepararRevocacionAsync(
                                    context,
                                    usuario.Id,
                                    motivo,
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

                                    DatosAdicionales = AuditDetail.Verificado(
                                        "Recuperación invalidada " +
                                        $"por modificación de seguridad: {motivo}."),

                                    DireccionIp =
                                        _currentUserService.IpAddress,

                                    Navegador =
                                        _currentUserService.UserAgent,

                                    FechaCreacion = ahora
                                });
                        }
                    }

                    // =====================================
                    // 9. ACTUALIZAR MEDIANTE IDENTITY
                    // =====================================

                    IdentityResult resultado;

                    if (requiereRevocacion)
                    {
                        resultado = await userManager
                            .UpdateSecurityStampAsync(usuario);
                    }
                    else
                    {
                        resultado = await userManager
                            .UpdateAsync(usuario);
                    }

                    if (!resultado.Succeeded)
                    {
                        ProcesarErrorIdentity(resultado);
                    }

                    // ApplicationDbContext se encarga de
                    // auditar las propiedades modificadas.
                    //
                    // El ejecutor confirma todos los cambios
                    // dentro de la misma transacción.

                    return OperacionResultadoDto.Exito(
                        $"Datos del funcionario " +
                        $"'{usuario.Nombres} {usuario.Apellidos}' " +
                        "actualizados correctamente.",
                        usuario.Id,
                        new
                        {
                            CambioEmail = cambioEmail,

                            CambioDepartamento =
                                cambioDepartamento,

                            SesionesRevocadas =
                                sesionesRevocadas,

                            RecuperacionInvalidada =
                                recuperacionInvalidada
                        });
                },
                cancellationToken);
        }

        // =====================================================
        // 4. TRATAMIENTO DE ERRORES
        // =====================================================

        private static void ProcesarErrorIdentity(
            IdentityResult resultado)
        {
            var error =
                resultado.Errors.FirstOrDefault();

            switch (error?.Code)
            {
                case "DuplicateUserName":
                    throw new AuthException("DATOS_FUNCIONARIO_INVALIDOS", "La identificación ya se encuentra registrada.", 400);

                case "DuplicateEmail":
                    throw new AuthException("DATOS_FUNCIONARIO_INVALIDOS", "El correo electrónico ya se encuentra registrado.", 400);

                case "InvalidEmail":
                    throw new AuthException("DATOS_FUNCIONARIO_INVALIDOS", "El correo electrónico no es válido.", 400);

                case "ConcurrencyFailure":
                    throw new AuthException(
                        AuthErrorCodes.ConflictoConcurrencia,
                        "El funcionario fue modificado por otra operación.",
                        409);

                default:
                    throw new InvalidOperationException(
                        "No se pudieron actualizar los datos " +
                        "del funcionario.");
            }
        }
    }
}
