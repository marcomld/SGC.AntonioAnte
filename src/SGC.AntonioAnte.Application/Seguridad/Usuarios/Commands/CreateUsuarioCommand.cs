using FluentValidation;
using SGC.AntonioAnte.Shared.Validaciones.Seguridad;
using SGC.AntonioAnte.Application.Seguridad.Roles.Policies;
using SGC.AntonioAnte.Application.Seguridad.Usuarios.Policies;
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
        string RolAsignado,
        string NombreUsuario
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

            RuleFor(x => x.NombreUsuario)
                .Must(ReglasNombreUsuario.EsValido).WithMessage("El nombre de usuario no cumple los requisitos de formato.");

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

            RuleFor(x => x.DepartamentoId)
                .Must(x => x.HasValue && x.Value != Guid.Empty)
                .WithMessage("El departamento municipal es obligatorio.");

            RuleFor(x => x.RolAsignado)
                .NotEmpty().WithMessage("Debe asignar un rol base al funcionario.")
                .MaximumLength(256);
        }

        private bool ValidarCedulaEcuatoriana(string cedula)
        {
            if (string.IsNullOrWhiteSpace(cedula) || cedula.Length != 10) return false;
            if (cedula.Any(c => c < '0' || c > '9')) return false;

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

        private readonly IMediator _mediator;

        public CreateUsuarioCommandHandler(
            IAuthorizationTransactionExecutor executor,
            ICurrentUserService currentUserService, IMediator mediator)
        {
            _executor = executor;
            _currentUserService = currentUserService;
            _mediator = mediator;
        }

        public async Task<OperacionResultadoDto> Handle(
            CreateUsuarioCommand request,
            CancellationToken cancellationToken)
        {
            var nuevoId = Guid.NewGuid();
            var registro = await _executor.ExecuteAsync(
                async (context, userManager, roleManager, ct) =>
                {
                    await context.BloquearGestionDepartamentosAsync(ct);
                    var actor = await AdministracionFuncionarioPolicy.ExigirActorAsync(context, userManager, _currentUserService, ct);
                    await AdministracionFuncionarioPolicy.ExigirPermisosAsync(userManager, actor, Permissions.Usuarios.Creacion);
                    var ahora = DateTime.UtcNow;
                    // Reconocer un posible commit anterior durante un reintento de la estrategia SQL.
                    var registrado = await userManager.FindByIdAsync(nuevoId.ToString());
                    if (registrado != null)
                        return OperacionResultadoDto.Exito("Funcionario registrado correctamente.", nuevoId);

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

                    // Los perfiles administrativos se provisionan por un procedimiento controlado.
                    if (RolesReservadosPolicy.EsReservado(roleManager, rol))
                    {
                        throw new AuthException(
                            AuthErrorCodes.AccesoDenegado,
                            "Las cuentas administrativas requieren un procedimiento específico.",
                            403);
                    }

                    if (!await userManager.IsInRoleAsync(actor, RolesReservadosPolicy.SuperAdmin)
                        && !PerfilInicial.EsBase(nombreRol))
                        throw new AuthException(AuthErrorCodes.AccesoDenegado,
                            "Solo puede registrar funcionarios con el perfil FuncionarioBase.", 403);

                    if (PerfilInicial.EsBase(nombreRol) && (await roleManager.GetClaimsAsync(rol)).Any())
                        throw new AuthException(AuthErrorCodes.AccesoDenegado,
                            "FuncionarioBase debe estar libre de permisos y otros claims.", 403);

                    // 2. Validar departamento.

                    if (!request.DepartamentoId.HasValue || request.DepartamentoId == Guid.Empty)
                        return OperacionResultadoDto.Fallo("El departamento es obligatorio.");
                    var departamento = await context.Departamentos.FirstOrDefaultAsync(
                        d => d.Id == request.DepartamentoId.Value && d.EstadoActivo, ct);
                    if (departamento == null)
                        return OperacionResultadoDto.Fallo("El departamento no existe o está inactivo.");

                    // 3. Preparar funcionario.

                    var identificacion =
                        request.Identificacion.Trim();

                    if (!ReglasNombreUsuario.EsValido(request.NombreUsuario))
                        return OperacionResultadoDto.Fallo("El nombre de usuario no cumple los requisitos de formato.");
                    var nombreUsuario = ReglasNombreUsuario.Canonico(request.NombreUsuario);
                    if (await userManager.Users.AsNoTracking().AnyAsync(u => u.Identificacion == identificacion, ct))
                        return OperacionResultadoDto.Fallo("La identificación ya está registrada.");
                    if (await userManager.FindByNameAsync(nombreUsuario) != null)
                        return OperacionResultadoDto.Fallo("El nombre de usuario ya está registrado.");

                    var nuevoUsuario = new Usuario
                    {
                        Id = nuevoId,

                        UserName = nombreUsuario,

                        Identificacion = identificacion,

                        Nombres = request.Nombres.Trim(),

                        Apellidos = request.Apellidos.Trim(),

                        Email = request.Email.Trim(),

                        EmailConfirmed = false,

                        DepartamentoId = departamento?.Id,

                        Departamento = departamento,

                        EstadoActivo = true,

                        FechaCreacion = ahora
                    };

                    // 4. Crear mediante Identity.

                    var resultado = await userManager
                        .CreateAsync(
                            nuevoUsuario);

                    if (!resultado.Succeeded)
                    {
                        var error = resultado.Errors
                            .FirstOrDefault();

                        var mensaje = error?.Code switch
                        {
                            "DuplicateUserName" => "El nombre de usuario ya está registrado.",
                            "DuplicateEmail" => "El correo electrónico ya está registrado.",
                            "InvalidEmail" => "El correo electrónico no es válido.",
                            _ => "No se pudo registrar al funcionario."
                        };
                        throw new AuthException("REGISTRO_FUNCIONARIO_INVALIDO", mensaje, 400);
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

            if (!registro.Exitoso) return registro;
            // La cuenta ya está confirmada en SQL. Un fallo SMTP no debe revertir ni aparentar que falló el registro.
            try
            {
                var activacion = await _mediator.Send(new SolicitarActivacionUsuarioCommand(nuevoId)
                { EsAltaInicial = true }, cancellationToken);
                if (!activacion.Exitoso)
                    return OperacionResultadoDto.Exito("Funcionario registrado. No se pudo confirmar el envío del enlace; puede reenviarlo.", nuevoId);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                return OperacionResultadoDto.Exito("Funcionario registrado. No se pudo confirmar la solicitud de activación; puede reenviarla desde el listado.", nuevoId);
            }
            return OperacionResultadoDto.Exito("Funcionario registrado. El servicio de correo aceptó el envío del enlace de activación.", nuevoId);
        }
    }
}
