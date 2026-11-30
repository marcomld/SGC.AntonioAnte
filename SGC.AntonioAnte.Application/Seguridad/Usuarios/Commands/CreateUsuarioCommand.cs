using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Usuarios.Commands
{
    // 1. COMMAND (record posicional e inmutable)
    public record CreateUsuarioCommand(
        string Identificacion,
        string Nombres,
        string Apellidos,
        string Email,
        Guid? DepartamentoId,
        string Password,
        string RolAsignado
    ) : IRequest<OperacionResultadoDto>;

    // 2. VALIDATOR (FluentValidation + Módulo 10 Cédula Ecuador)
    public class CreateUsuarioCommandValidator : AbstractValidator<CreateUsuarioCommand>
    {
        public CreateUsuarioCommandValidator()
        {
            RuleFor(x => x.Identificacion)
                .NotEmpty().WithMessage("La identificación (Cédula) es totalmente obligatoria.")
                .Length(10).WithMessage("La cédula ecuatoriana debe contener exactamente 10 dígitos.")
                .Must(ValidarCedulaEcuatoriana).WithMessage("La identificación ingresada no es una cédula válida para la República del Ecuador.");

            RuleFor(x => x.Nombres)
                .NotEmpty().WithMessage("Los nombres completos del funcionario son obligatorios.")
                .MaximumLength(150).WithMessage("Los nombres no pueden exceder los 150 caracteres.");

            RuleFor(x => x.Apellidos)
                .NotEmpty().WithMessage("Los apellidos completos del funcionario son obligatorios.")
                .MaximumLength(150).WithMessage("Los apellidos no pueden exceder los 150 caracteres.");

            RuleFor(x => x.Email)
                .NotEmpty().WithMessage("El correo electrónico institucional es obligatorio.")
                .EmailAddress().WithMessage("El formato del correo electrónico no es válido.")
                .MaximumLength(256).WithMessage("El correo electrónico no puede exceder los 256 caracteres.");

            RuleFor(x => x.Password)
                .NotEmpty().WithMessage("La contraseña es obligatoria.")
                .MinimumLength(8).WithMessage("La contraseña debe tener al menos 8 caracteres.")
                .MaximumLength(256).WithMessage("La contraseña no puede exceder los 256 caracteres.");

            RuleFor(x => x.RolAsignado)
                .NotEmpty().WithMessage("Debe asignar un rol base al funcionario.");
        }

        private bool ValidarCedulaEcuatoriana(string cedula)
        {
            if (string.IsNullOrWhiteSpace(cedula) || cedula.Length != 10) return false;
            if (!long.TryParse(cedula, out _)) return false;

            int provincia = int.Parse(cedula.Substring(0, 2));
            if (provincia < 1 || provincia > 24) return false;

            int tercerDigito = int.Parse(cedula.Substring(2, 1));
            if (tercerDigito < 0 || tercerDigito > 5) return false;

            int[] coeficientes = { 2, 1, 2, 1, 2, 1, 2, 1, 2 };
            int suma = 0;

            for (int i = 0; i < 9; i++)
            {
                int valor = int.Parse(cedula.Substring(i, 1)) * coeficientes[i];
                if (valor > 9) valor -= 9;
                suma += valor;
            }

            int digitoVerificador = int.Parse(cedula.Substring(9, 1));
            int decenaSuperior = ((suma + 9) / 10) * 10;
            int resultado = decenaSuperior - suma;

            if (resultado == 10) resultado = 0;

            return resultado == digitoVerificador;
        }
    }

    // 3. HANDLER
    public class CreateUsuarioCommandHandler
    : IRequestHandler<
        CreateUsuarioCommand,
        OperacionResultadoDto>
    {
        private readonly IAuthorizationTransactionExecutor
            _executor;

        private readonly ICurrentUserService
            _currentUserService;

        public CreateUsuarioCommandHandler(
            IAuthorizationTransactionExecutor executor,
            ICurrentUserService currentUserService)
        {
            _executor = executor;
            _currentUserService = currentUserService;
        }

        public Task<OperacionResultadoDto> Handle(
            CreateUsuarioCommand request,
            CancellationToken cancellationToken)
        {
            return _executor.ExecuteAsync(
                async (context, userManager, roleManager, ct) =>
                {
                    var actorId =
                        _currentUserService.UsuarioIdGuid;

                    var sesionId =
                        _currentUserService.SesionId;

                    if (!actorId.HasValue ||
                        !sesionId.HasValue)
                    {
                        throw new AuthException(
                            AuthErrorCodes.TokenInvalido,
                            "No existe una identidad autenticada.",
                            401);
                    }

                    var actor = await userManager
                        .FindByIdAsync(actorId.Value.ToString());

                    if (actor == null ||
                        !actor.EstadoActivo)
                    {
                        throw new AuthException(
                            AuthErrorCodes.AccesoDenegado,
                            "La cuenta administrativa no está autorizada.",
                            403);
                    }

                    var ahora = DateTime.UtcNow;

                    var sesionValida =
                        await context.SesionesUsuario
                            .AsNoTracking()
                            .AnyAsync(x =>
                                x.Id == sesionId.Value &&
                                x.UsuarioId == actorId.Value &&
                                x.FechaRevocacion == null &&
                                x.FechaExpiracion > ahora &&
                                x.SecurityStamp == actor.SecurityStamp,
                                ct);

                    if (!sesionValida)
                    {
                        throw new AuthException(
                            AuthErrorCodes.SesionRevocada,
                            "La sesión administrativa no es válida.",
                            401);
                    }

                    var esAdministrador =
                        await userManager.IsInRoleAsync(
                            actor, "SuperAdmin")
                        ||
                        await userManager.IsInRoleAsync(
                            actor, "AdminSistemas");

                    if (!esAdministrador)
                    {
                        throw new AuthException(
                            AuthErrorCodes.AccesoDenegado,
                            "No posee autorización para crear funcionarios.",
                            403);
                    }

                    // 1. Validar rol inicial.

                    var rol = await roleManager
                        .FindByNameAsync(
                            request.RolAsignado.Trim());

                    if (rol == null)
                    {
                        return OperacionResultadoDto.Fallo(
                            "El rol especificado no existe.");
                    }

                    var nombreRol = rol.Name!;

                    // Restricción provisional.
                    // Las cuentas privilegiadas se administrarán
                    // mediante un procedimiento específico.

                    if (string.Equals(
                            nombreRol,
                            "SuperAdmin",
                            StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(
                            nombreRol,
                            "AdminSistemas",
                            StringComparison.OrdinalIgnoreCase))
                    {
                        throw new AuthException(
                            AuthErrorCodes.AccesoDenegado,
                            "Las cuentas administrativas requieren " +
                            "un procedimiento específico.",
                            403);
                    }

                    // 2. Validar departamento.

                    Departamento? departamento = null;

                    if (request.DepartamentoId.HasValue &&
                        request.DepartamentoId != Guid.Empty)
                    {
                        departamento =
                            await context.Departamentos
                                .FirstOrDefaultAsync(
                                    x => x.Id ==
                                        request.DepartamentoId.Value,
                                    ct);

                        if (departamento == null ||
                            !departamento.EstadoActivo)
                        {
                            return OperacionResultadoDto.Fallo(
                                "El departamento no existe o está inactivo.");
                        }
                    }

                    // 3. Preparar funcionario.

                    var identificacion =
                        request.Identificacion.Trim();

                    var nuevoUsuario = new Usuario
                    {
                        Id = Guid.NewGuid(),

                        UserName = identificacion,

                        Identificacion = identificacion,

                        Nombres = request.Nombres.Trim(),

                        Apellidos = request.Apellidos.Trim(),

                        Email = request.Email.Trim(),

                        DepartamentoId = departamento?.Id,

                        Departamento = departamento,

                        EstadoActivo = true,

                        FechaCreacion = ahora
                    };

                    // 4. Crear mediante Identity.

                    var resultado = await userManager
                        .CreateAsync(
                            nuevoUsuario,
                            request.Password);

                    if (!resultado.Succeeded)
                    {
                        var error = resultado.Errors
                            .FirstOrDefault();

                        var mensaje = error?.Code switch
                        {
                            "DuplicateUserName" =>
                                "La identificación ya está registrada.",

                            "DuplicateEmail" =>
                                "El correo electrónico ya está registrado.",

                            "PasswordTooShort" =>
                                "La contraseña debe tener al menos 8 caracteres.",

                            "PasswordRequiresNonAlphanumeric" =>
                                "La contraseña debe contener un carácter especial.",

                            "PasswordRequiresDigit" =>
                                "La contraseña debe contener un número.",

                            "PasswordRequiresUpper" =>
                                "La contraseña debe contener una mayúscula.",

                            "PasswordRequiresLower" =>
                                "La contraseña debe contener una minúscula.",

                            _ => "No se pudo registrar al funcionario."
                        };

                        // Lanzar excepción para evitar confirmar
                        // cualquier cambio parcial.

                        throw new ValidationException(mensaje);
                    }

                    // 5. Asignar el rol dentro de la misma transacción.

                    var resultadoRol = await userManager
                        .AddToRoleAsync(
                            nuevoUsuario,
                            nombreRol);

                    if (!resultadoRol.Succeeded)
                    {
                        throw new InvalidOperationException(
                            "No se pudo asignar el rol inicial. " +
                            "La creación del funcionario fue cancelada.");
                    }

                    return OperacionResultadoDto.Exito(
                        $"Funcionario '{nuevoUsuario.Nombres} " +
                        $"{nuevoUsuario.Apellidos}' registrado correctamente.",
                        nuevoUsuario.Id);
                },
                cancellationToken);
        }
    }
}