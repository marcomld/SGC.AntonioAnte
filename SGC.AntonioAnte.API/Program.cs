
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi.Models;
using SGC.AntonioAnte.API.Infrastructure;
using SGC.AntonioAnte.API.Infrastructure.Security;
using SGC.AntonioAnte.API.Services;
using SGC.AntonioAnte.Application;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Infrastructure;
using SGC.AntonioAnte.Infrastructure.Persistence;
using SGC.AntonioAnte.Infrastructure.Persistence.Seeders;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Common;
using SGC.AntonioAnte.API.Infrastructure.BackgroundServices;
using SGC.AntonioAnte.API.Infrastructure.Security.Authorization;

var (argumentosHost, modoInicializacion) =
    SeguridadInicializacionCli.SepararArgumentos(args);

var builder = WebApplication.CreateBuilder(argumentosHost);

const string CorsPolicyName = "SGCClient";

// =====================================================
// 1. CONFIGURACIÓN DE ORÍGENES DE AUTENTICACIÓN
// =====================================================

var authRequestSection = builder.Configuration
    .GetRequiredSection(AuthRequestSecuritySettings.SectionName);

var authRequestSettings = authRequestSection
    .Get<AuthRequestSecuritySettings>()
    ?? throw new InvalidOperationException(
        "No se configuraron los orígenes de autenticación.");

var allowedOrigins = authRequestSettings.AllowedOrigins;

if (allowedOrigins == null ||
    allowedOrigins.Length == 0 ||
    allowedOrigins.Any(origin =>
        !Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
        uri.Scheme != Uri.UriSchemeHttps ||
        origin != uri.GetLeftPart(UriPartial.Authority)))
{
    throw new InvalidOperationException(
        "Los orígenes de autenticación deben ser direcciones HTTPS válidas.");
}

builder.Services.Configure<AuthRequestSecuritySettings>(
    authRequestSection);

// =====================================================
// 2. CONTROLADORES Y VALIDACIÓN DE MODELOS
// =====================================================

builder.Services.AddControllers();

builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var errores = context.ModelState
            .Where(x =>
                x.Value != null &&
                x.Value.Errors.Count > 0)
            .ToDictionary(
                x => x.Key,
                x => x.Value!.Errors
                    .Select(error =>
                        string.IsNullOrWhiteSpace(error.ErrorMessage)
                            ? "El valor proporcionado no es válido."
                            : error.ErrorMessage)
                    .ToArray());

        var respuesta = new ErrorApiDto
        {
            Status = StatusCodes.Status400BadRequest,
            Codigo = AuthErrorCodes.ValidacionFallida,
            Mensaje = "Los datos proporcionados no son válidos.",
            Errores = errores,
            TraceId = context.HttpContext.TraceIdentifier
        };

        return new BadRequestObjectResult(respuesta);
    };
});

// =====================================================
// 3. INYECCIÓN DE DEPENDENCIAS
// =====================================================

// Capas de Infrastructure y Application
builder.Services.AddInfrastructureServices(builder.Configuration);
builder.Services.AddApplicationServices();

// Servicios propios de la API
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();

// =====================================================
// 4. AUTENTICACIÓN, SESIONES Y AUTORIZACIÓN
// =====================================================

builder.Services.AddScoped<SessionValidationEvents>();

builder.Services.Configure<JwtBearerOptions>(
    JwtBearerDefaults.AuthenticationScheme,
    options =>
    {
        options.EventsType =
            typeof(SessionValidationEvents);
    });

// Políticas de autorización granular del SGC.
builder.Services.AddSgcAuthorization();

// =====================================================
// 5. MANEJO GLOBAL DE EXCEPCIONES
// =====================================================

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

// =====================================================
// 6. CONFIGURACIÓN DE CORS
// =====================================================

builder.Services.AddCors(options =>
{
    options.AddPolicy(CorsPolicyName, policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()
            .WithExposedHeaders("Retry-After");
    });
});

// =====================================================
// 7. CONFIGURACIÓN DE RATE LIMITING
// =====================================================

builder.Services.AddAuthRateLimiting(builder.Configuration);

// =====================================================
// 8. DOCUMENTACIÓN SWAGGER / OPENAPI
// =====================================================

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "SGC.AntonioAnte.API",
        Version = "v1"
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Ingresa únicamente el token JWT, sin el prefijo Bearer."
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// =====================================================
// SERVICIOS AUTOMÁTICOS
// =====================================================

builder.Services.AddHostedService<
    SeguridadMaintenanceWorker>();

// =====================================================
// 9. CONSTRUCCIÓN DE LA APLICACIÓN
// =====================================================

var app = builder.Build();

// =====================================================
// 10. MANEJO GLOBAL DE EXCEPCIONES
// =====================================================


// Modo de mantenimiento local explícito: no inicia el servidor HTTP.
if (modoInicializacion != null)
{
    try
    {
        Environment.ExitCode =
            await SeguridadInicializacionCli.EjecutarAsync(
                app, modoInicializacion);
    }
    finally
    {
        await app.DisposeAsync();
    }

    return;
}

app.UseExceptionHandler();

// =====================================================
// 11. CONFIGURACIÓN SEGÚN EL ENTORNO
// =====================================================

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    if (app.Configuration.GetValue<bool>(
            "DatosDemostracion:Habilitar", false))
    {
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var logger = services.GetRequiredService<ILogger<Program>>();

        try
        {
            var context = services
                .GetRequiredService<ApplicationDbContext>();

            await CatastroSeeder.SeedAsync(context, logger);
            await AvaluosSeeder.SeedAsync(context);

            logger.LogInformation(
                "Carga de demostración de Catastro y Avalúos completada.");
        }
        catch (Exception ex)
        {
            logger.LogError(
                "No se pudo completar la carga de demostración ({Tipo}).",
                ex.GetType().Name);
        }
    }
}
else
{
    app.UseHsts();
}

// =====================================================
// 12. PIPELINE HTTP
// =====================================================

app.UseHttpsRedirection();

app.UseRouting();

app.UseCors(CorsPolicyName);

app.UseRateLimiter();

app.UseAuthentication();

app.UseAuthorization();

// =====================================================
// 13. MAPEO DE ENDPOINTS
// =====================================================

app.MapControllers();

// =====================================================
// 14. EJECUCIÓN DE LA APLICACIÓN
// =====================================================

app.Run();
