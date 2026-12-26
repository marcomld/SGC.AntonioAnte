using SGC.AntonioAnte.Shared.Validaciones.Seguridad;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Services;
using SGC.AntonioAnte.Infrastructure.Persistence;
using SGC.AntonioAnte.Infrastructure.Persistence.Seeders;
using SGC.AntonioAnte.Infrastructure.Services.Seguridad;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.API.Infrastructure.Security;

public static class SeguridadInicializacionCli
{
    private const string Opcion = "--sgc-inicializacion";
    private const string Roles = "roles";
    private const string PrimerSuperAdmin = "primer-superadmin";
    private const string AdministracionExcepcional = "administracion-excepcional";
    private const string RecuperacionMfaLocal = "recuperar-mfa-privilegiado";

    // Retirar la opción de operación de los argumentos de configuración del host.
    // Una opción mal escrita no debe terminar arrancando inadvertidamente la API.
    public static (string[] ArgumentosHost, string? Modo) SepararArgumentos(string[] args)
    {
        var host = new List<string>();
        string? modo = null;
        foreach (var arg in args)
        {
            if (!arg.StartsWith(Opcion, StringComparison.OrdinalIgnoreCase))
            {
                host.Add(arg);
                continue;
            }
            if (modo != null || (arg != Opcion + "=" + Roles && arg != Opcion + "=" + PrimerSuperAdmin && arg != Opcion + "=" + AdministracionExcepcional && arg != Opcion + "=" + RecuperacionMfaLocal))
                throw new ArgumentException("Modo de inicialización incorrecto o duplicado.");
            modo = arg.Substring(Opcion.Length + 1);
        }
        return (host.ToArray(), modo);
    }

    // Ejecutar después de Build(), antes del pipeline, seeders demo, workers y Run().
    // No abre puertos HTTP. No aceptar instrucciones por configuración o peticiones web.
    public static async Task<int> EjecutarAsync(WebApplication app, string modo)
    {
        if (modo != Roles && modo != PrimerSuperAdmin && modo != AdministracionExcepcional && modo != RecuperacionMfaLocal)
            return 1;

        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            Console.Error.WriteLine("La inicialización requiere una terminal interactiva local autorizada.");
            return 1;
        }

        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancelar = (_, e) => { e.Cancel = true; cancellation.Cancel(); };

        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var conexion = db.Database.GetDbConnection();

            Console.WriteLine("Inicialización de Seguridad — SGC Antonio Ante");
            Console.WriteLine($"Entorno: {app.Environment.EnvironmentName}");
            Console.WriteLine($"Servidor: {conexion.DataSource}");
            Console.WriteLine($"Base de datos: {conexion.Database}");
            Console.WriteLine("Verifique que es la base autorizada. Nunca se aplican migraciones desde este comando.");

            Console.CancelKeyPress += cancelar;
            if (modo == AdministracionExcepcional)
                return await EjecutarAdministracionExcepcionalAsync(scope.ServiceProvider, db, cancellation.Token);

            if (modo == RecuperacionMfaLocal)
            {
                ExigirConfiguracionCorreo(app.Configuration);
                return await EjecutarRecuperacionMfaLocalAsync(scope.ServiceProvider, db, cancellation.Token);
            }

            DatosPrimerSuperAdmin? datos = null;
            if (modo == PrimerSuperAdmin)
            {
                // Validación de configuración mínima, no de conectividad SMTP.
                ExigirConfiguracionCorreo(app.Configuration);
                Console.WriteLine("Solo funciona si no existe ningún funcionario. No recupera ni eleva cuentas.");
                Console.WriteLine("Compruebe previamente que el correo institucional pertenece al titular y que SMTP está operativo.");
                var identificacion = Leer("Identificación (cédula)");
                var nombres = Leer("Nombres");
                var apellidos = Leer("Apellidos");
                var nombreUsuario = Leer("Nombre de usuario (4 a 40 caracteres)");
                if (!ReglasNombreUsuario.EsValido(nombreUsuario))
                    throw new InicializacionSeguridadException("Nombre de usuario inválido. Use letras sin tildes, números y separadores permitidos.");
                if (!string.Equals(ReglasNombreUsuario.Canonico(nombreUsuario), Leer("Repita el nombre de usuario").ToLowerInvariant(), StringComparison.Ordinal))
                    throw new InicializacionSeguridadException("Los nombres de usuario introducidos no coinciden.");
                var email = Leer("Correo institucional");
                if (!string.Equals(email, Leer("Repita el correo institucional"), StringComparison.Ordinal))
                    throw new InicializacionSeguridadException("Los correos introducidos no coinciden.");
                datos = new DatosPrimerSuperAdmin
                {
                    Identificacion = identificacion, NombreUsuario = nombreUsuario, Nombres = nombres, Apellidos = apellidos,
                    Email = email, Departamento = Leer("Nombre exacto del departamento (se crea solo si el catálogo está vacío)")
                };
                Console.WriteLine("La cuenta quedará pendiente de establecer contraseña mediante un enlace de activación.");
            }
            else
            {
                Console.WriteLine("Solo se crean los tres roles fijos que falten. No se modifican usuarios ni concesiones.");
            }

            Console.Write("Escriba INICIALIZAR para confirmar la operación: ");
            if (!string.Equals(Console.ReadLine(), "INICIALIZAR", StringComparison.Ordinal))
            {
                Console.WriteLine("Operación cancelada sin cambios.");
                return 1;
            }

            var ct = cancellation.Token;

            // Verificación de lectura: no Migrate(), EnsureCreated() ni scripts SQL.
            if (!await db.Database.CanConnectAsync(ct))
            {
                Console.Error.WriteLine("No se pudo acceder a la base autorizada.");
                return 1;
            }
            foreach (var _ in await db.Database.GetPendingMigrationsAsync(ct))
            {
                Console.Error.WriteLine("La base tiene migraciones pendientes. No se inició la operación.");
                return 1;
            }

            var seeder = new SeguridadSeeder(scope.ServiceProvider.GetRequiredService<IAuthorizationTransactionExecutor>());
            var resultado = datos == null
                ? await seeder.InicializarRolesAsync(ct)
                : await seeder.CrearPrimerSuperAdminAsync(datos, ct);

            Console.WriteLine($"Operación confirmada. Roles creados: {resultado.RolesCreados}.");
            Console.WriteLine($"Miembros de SuperAdmin: {resultado.MiembrosSuperAdmin} (no implica que todos puedan iniciar sesión).");
            if (resultado.ClaimsReservadosHistoricos > 0)
                Console.WriteLine($"Se conservaron {resultado.ClaimsReservadosHistoricos} claims históricos de roles reservados. Revisar en fase 16.");
            if (resultado.PrimerSuperAdminCreado)
            {
                Console.WriteLine("Primera cuenta creada sin contraseña. Se solicitará el enlace de activación.");
                // La cuenta ya fue confirmada por el seeder; SMTP no participa en esa transacción.
                try
                {
                    var activacion = scope.ServiceProvider.GetRequiredService<ActivacionCuentaService>();
                    var enviado = await activacion.SolicitarPublicaAsync(datos!.Email, ct);
                    Console.WriteLine(enviado
                        ? "El servicio SMTP aceptó el envío del enlace."
                        : "No se pudo confirmar el envío. Solicite un nuevo enlace desde el cliente.");
                }
                catch (Exception)
                {
                    Console.Error.WriteLine("La cuenta ya fue creada. No reintente el alta; solicite un nuevo enlace cuando proceda.");
                }
            }
            else if (resultado.MiembrosSuperAdmin == 0)
                Console.WriteLine("No hay miembros de SuperAdmin. No se asignarán privilegios automáticamente.");

            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Console.Error.WriteLine("Operación interrumpida. Consulte el estado de la base antes de reintentar.");
            return 1;
        }
        catch (AuthException ex) when (ex.Codigo == "OPERACION_NO_CONFIRMADA")
        {
            Console.Error.WriteLine("No se pudo confirmar la operación. No reintente sin comprobar la base.");
            return 2;
        }
        catch (InicializacionSeguridadException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
        catch (Exception ex)
        {
            // Solo tipo, no mensajes de dependencias, cadenas de conexión, correos ni valores.
            Console.Error.WriteLine($"No se confirmó la inicialización ({ex.GetType().Name}). Revise los requisitos y la base antes de reintentar.");
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancelar;
        }
    }

    private static async Task<int> EjecutarAdministracionExcepcionalAsync(
        IServiceProvider servicios, ApplicationDbContext db, CancellationToken ct)
    {
        Console.WriteLine("Administración excepcional de cuentas privilegiadas.");
        Console.WriteLine("Requiere autorización institucional, doble revisión y expediente. No reemplaza la autenticación.");
        Console.WriteLine("Operaciones: diagnostico, designar, retirar, desactivar, reactivar, revocar-sesiones, depurar-claims-gis.");
        var seleccion = Leer("Operación");
        if (seleccion == "depurar-claims-gis")
            return await EjecutarDepuracionClaimsGisAsync(servicios, db, ct);
        var diagnostico = seleccion == "diagnostico";
        OperacionPrivilegiadaLocal? operacion = seleccion switch
        {
            "designar" => OperacionPrivilegiadaLocal.Designar,
            "retirar" => OperacionPrivilegiadaLocal.Retirar,
            "desactivar" => OperacionPrivilegiadaLocal.Desactivar,
            "reactivar" => OperacionPrivilegiadaLocal.Reactivar,
            "revocar-sesiones" => OperacionPrivilegiadaLocal.RevocarSesiones,
            _ => null
        };
        Guid id = Guid.Empty;
        string? rol = null;
        string expediente = string.Empty;

        if (!diagnostico)
        {
            if (!operacion.HasValue)
                throw new InicializacionSeguridadException("Operación desconocida.");
            Console.WriteLine("Verifique el GUID del funcionario contra el expediente aprobado.");
            if (!Guid.TryParseExact(Leer("GUID del funcionario"), "D", out id) || id == Guid.Empty ||
                !Guid.TryParseExact(Leer("Repita el GUID"), "D", out var repetido) || id != repetido)
                throw new InicializacionSeguridadException("Los identificadores no coinciden o son inválidos.");
            if (operacion == OperacionPrivilegiadaLocal.Designar)
            {
                rol = Leer("Rol objetivo (SuperAdmin o AdminSistemas)");
                if (rol != "SuperAdmin" && rol != "AdminSistemas")
                    throw new InicializacionSeguridadException("Rol no permitido.");
            }
            expediente = Leer("Código de expediente (sin datos personales)");
            Console.WriteLine($"Operación: {seleccion}. Destino: {id:D}. Rol objetivo: {rol ?? "no aplica"}.");
            Console.WriteLine("No se eliminan usuarios, roles ni permisos ordinarios. Un cambio invalida las credenciales de sesión y recuperación.");
            Console.Write("Escriba AUTORIZAR para confirmar: ");
            if (!string.Equals(Console.ReadLine(), "AUTORIZAR", StringComparison.Ordinal))
            {
                Console.WriteLine("Operación cancelada sin cambios.");
                return 1;
            }
        }
        else
        {
            Console.Write("Escriba DIAGNOSTICAR para confirmar la consulta: ");
            if (!string.Equals(Console.ReadLine(), "DIAGNOSTICAR", StringComparison.Ordinal))
                return 1;
        }

        ct.ThrowIfCancellationRequested();
        if (!await db.Database.CanConnectAsync(ct) ||
            System.Linq.Enumerable.Any(await db.Database.GetPendingMigrationsAsync(ct)))
            throw new InicializacionSeguridadException("Base inaccesible o migraciones pendientes. No se inició la operación.");

        var servicio = new AdministracionPrivilegiadaLocal(
            servicios.GetRequiredService<IAuthorizationTransactionExecutor>(),
            servicios.GetRequiredService<IInvalidacionAutorizacionService>());

        if (diagnostico)
        {
            var d = await servicio.DiagnosticarAsync(ct);
            Console.WriteLine($"SuperAdmin: {d.MiembrosSuperAdmin} miembros; {d.SuperAdminElegibles} elegibles.");
            Console.WriteLine($"AdminSistemas: {d.MiembrosAdminSistemas} miembros; {d.AdminSistemasElegibles} elegibles.");
            Console.WriteLine($"Claims históricos de roles reservados: {d.ClaimsReservados}.");
            Console.WriteLine("Elegibilidad estimada; no verifica acceso real, contraseña ni buzón.");
            return 0;
        }

        var resultado = await servicio.EjecutarAsync(operacion!.Value, id, rol, expediente, ct);
        Console.WriteLine(resultado.Cambio
            ? $"Operación confirmada. Sesiones revocadas: {resultado.SesionesRevocadas}."
            : "Sin cambios: el estado solicitado ya existe.");
        return 0;
    }

    private static async Task<int> EjecutarDepuracionClaimsGisAsync(
        IServiceProvider servicios, ApplicationDbContext db, CancellationToken ct)
    {
        Console.WriteLine("Depuración local de los cuatro claims GIS históricos de AdminSistemas:");
        Console.WriteLine("VisorGIS.Lectura, VisorGIS.Creacion, VisorGIS.Edicion, VisorGIS.Eliminacion.");
        Console.WriteLine("Si el catálogo difiere del conjunto revisado, no se realizará ningún cambio.");
        Console.WriteLine("Se revocarán sesiones de los miembros de AdminSistemas y se invalidará su recuperación pendiente.");
        Console.WriteLine("No se modifican membresías, roles, contraseñas, autenticadores ni permisos ordinarios.");
        Console.WriteLine("Requiere respaldo verificado, autorización institucional, doble revisión y expediente.");
        var expediente = Leer("Código de expediente (sin datos personales)");
        Console.Write("Escriba DEPURAR CLAIMS GIS para confirmar: ");
        if (!string.Equals(Console.ReadLine(), "DEPURAR CLAIMS GIS", StringComparison.Ordinal))
        {
            Console.WriteLine("Operación cancelada sin cambios.");
            return 1;
        }

        ct.ThrowIfCancellationRequested();
        if (!await db.Database.CanConnectAsync(ct) ||
            System.Linq.Enumerable.Any(await db.Database.GetPendingMigrationsAsync(ct)))
            throw new InicializacionSeguridadException("Base inaccesible o migraciones pendientes. No se inició la operación.");

        var servicio = new AdministracionPrivilegiadaLocal(
            servicios.GetRequiredService<IAuthorizationTransactionExecutor>(),
            servicios.GetRequiredService<IInvalidacionAutorizacionService>());

        var resultado = await servicio.DepurarClaimsGisHistoricosAsync(expediente, ct);
        Console.WriteLine(resultado.ClaimsRetirados == 0
            ? "Sin cambios: no quedan claims históricos en los roles reservados."
            : $"Depuración confirmada. Claims retirados: {resultado.ClaimsRetirados}. " +
              $"Usuarios afectados: {resultado.UsuariosAfectados}. Sesiones revocadas: {resultado.SesionesRevocadas}.");
        return 0;
    }

    private static async Task<int> EjecutarRecuperacionMfaLocalAsync(
        IServiceProvider servicios, ApplicationDbContext db, CancellationToken ct)
    {
        Console.WriteLine("Recuperación excepcional MFA: cuentas SuperAdmin y AdminSistemas.");
        Console.WriteLine("Solo con autorización institucional, doble revisión y expediente aprobado.");
        Console.WriteLine("Compruebe personalmente la identidad del titular y su correo registrado.");
        Console.WriteLine("No solicite su contraseña ni sus códigos. El titular se autenticará en el cliente.");
        if (!Guid.TryParseExact(Leer("GUID del funcionario"), "D", out var id) || id == Guid.Empty ||
            !Guid.TryParseExact(Leer("Repita el GUID"), "D", out var repetido) || id != repetido)
            throw new InicializacionSeguridadException("Los identificadores no coinciden o son inválidos.");

        var correo = Leer("Correo institucional registrado (exacto; no se modificará)");
        var motivo = Leer("Motivo (PERDIDA_DISPOSITIVO, ROBO_DISPOSITIVO o SIN_ACCESO_AUTENTICADOR)");
        var expediente = Leer("Referencia del expediente (4 a 40 caracteres, sin datos personales)");
        Console.WriteLine($"Destino: {id:D}. Se revocarán sus sesiones. El autenticador actual seguirá activo hasta confirmar el nuevo.");
        Console.WriteLine("Se enviará una autorización únicamente al correo verificado de la cuenta.");
        Console.Write("Escriba AUTORIZAR RECUPERACION para confirmar: ");
        if (!string.Equals(Console.ReadLine(), "AUTORIZAR RECUPERACION", StringComparison.Ordinal))
        {
            Console.WriteLine("Operación cancelada sin cambios.");
            return 1;
        }

        ct.ThrowIfCancellationRequested();
        if (!await db.Database.CanConnectAsync(ct) ||
            System.Linq.Enumerable.Any(await db.Database.GetPendingMigrationsAsync(ct)))
            throw new InicializacionSeguridadException("Base inaccesible o migraciones pendientes. No se inició la operación.");

        var servicio = new RecuperacionMfaPrivilegiadaLocal(
            servicios.GetRequiredService<IAuthorizationTransactionExecutor>(),
            servicios.GetRequiredService<IInvalidacionAutorizacionService>(),
            servicios.GetRequiredService<MfaDesafioService>(),
            servicios.GetRequiredService<MfaTotpService>(),
            servicios.GetRequiredService<IEmailService>());

        try
        {
            var enviado = await servicio.EmitirAsync(id, correo, motivo, expediente, ct);
            Console.WriteLine(enviado
                ? "Autorización emitida. SMTP aceptó el envío; tiene 15 minutos de vigencia."
                : "Autorización emitida y sesiones revocadas, pero el envío no fue confirmado. Consulte al titular antes de repetir.");
            return enviado ? 0 : 2;
        }
        catch (AuthException ex) when (ex.Codigo == AuthErrorCodes.AccesoDenegado || ex.Codigo == AuthErrorCodes.ValidacionFallida ||
            ex.Codigo == AuthErrorCodes.ConflictoConcurrencia || ex.Codigo == AuthErrorCodes.LimiteSolicitudes)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static string Leer(string etiqueta)
    {
        Console.Write(etiqueta + ": ");
        return Console.ReadLine()?.Trim() ?? throw new OperationCanceledException();
    }

    private static void ExigirConfiguracionCorreo(IConfiguration config)
    {
        var usuario = config["SmtpSettings:Usuario"];
        var clave = config["SmtpSettings:Clave"];
        if (string.IsNullOrWhiteSpace(config["SmtpSettings:Servidor"]) ||
            !int.TryParse(config["SmtpSettings:Puerto"], out var puerto) || puerto is < 1 or > 65535 ||
            string.IsNullOrWhiteSpace(config["SmtpSettings:RemitenteEmail"] ?? usuario) ||
            string.IsNullOrWhiteSpace(usuario) != string.IsNullOrWhiteSpace(clave))
            throw new InicializacionSeguridadException("Configuración de correo incompleta.");
    }
}
