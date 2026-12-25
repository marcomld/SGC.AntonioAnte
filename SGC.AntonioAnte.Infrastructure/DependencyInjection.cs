using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Settings;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Infrastructure.Persistence;
using SGC.AntonioAnte.Infrastructure.Services.Seguridad;
using SGC.AntonioAnte.Application.Seguridad.Auth.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Infrastructure
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddInfrastructureServices(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddSecuritySettings(configuration);
            // 1. Configuración del DbContext con SQL Server y Resiliencia
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlServer(
                    configuration.GetConnectionString("DefaultConnection"),
                    builder =>
                    {
                        builder.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName);

                        // Habilitar resiliencia ante fallos transitorios (Recomendado para Azure SQL)
                        builder.EnableRetryOnFailure(
                            maxRetryCount: 5, // Número máximo de reintentos
                            maxRetryDelay: TimeSpan.FromSeconds(30), // Tiempo máximo de espera entre fallos
                            errorNumbersToAdd: null);

                        // Soporte para geometrías espacial/GIS (Puntos, Polígonos de Predios)
                        builder.UseNetTopologySuite();
                    }
                ));

            services.AddOptions<ActivacionSettings>()
                .Bind(configuration.GetRequiredSection(ActivacionSettings.SectionName))
                .Validate(settings => settings.EsValida() &&
                    (configuration.GetSection("AuthRequestSecurity:AllowedOrigins")
                        .Get<string[]>() ?? Array.Empty<string>())
                        .Contains(new Uri(settings.UrlCliente)
                            .GetLeftPart(UriPartial.Authority), StringComparer.Ordinal),
                    "La activación requiere un origen HTTPS del cliente permitido.")
                .ValidateOnStart();

            services.AddScoped<ActivacionCuentaService>();

            // 2. Configuración de ASP.NET Core Identity (Nuestras entidades personalizadas)
            services.AddIdentity<Usuario, Rol>(options =>
            {
                // Políticas de Seguridad para el GAD Antonio Ante
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Password.RequiredLength = 8;
                options.User.RequireUniqueEmail = true;

                // =========================================================================
                // ARQUITECTURA: FORZAR TOKEN DE 6 DÍGITOS PARA RESTABLECER CONTRASEÑA
                // =========================================================================
                options.Tokens.PasswordResetTokenProvider = TokenOptions.DefaultProvider;
                // =========================================================================
            })
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders();

            services.AddOptions<IdentityOptions>()
                .Configure<IOptions<LoginSecuritySettings>>(
                    (identityOptions, securityOptions) =>
                    {
                        var settings = securityOptions.Value;

                        identityOptions.Lockout.AllowedForNewUsers = true;

                        identityOptions.Lockout.MaxFailedAccessAttempts =
                            settings.MaxFailedAttempts;

                        identityOptions.Lockout.DefaultLockoutTimeSpan =
                            TimeSpan.FromMinutes(settings.LockoutMinutes);
                    });

            // Configuración de tokens criptográficos de Identity.
            services.AddOptions<DataProtectionTokenProviderOptions>()
                .Configure<IOptions<PasswordRecoverySettings>>(
                    (tokenOptions, recoveryOptions) =>
                    {
                        tokenOptions.TokenLifespan = TimeSpan.FromMinutes(
                            recoveryOptions.Value.ResetTokenExpirationMinutes);
                    });

            // Protección criptográfica de los códigos OTP almacenados.
            services.AddDataProtection();

            // 3. Configuración de Autenticación y JWT
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                var jwtSettings = configuration
                    .GetRequiredSection(JwtSettings.SectionName)
                    .Get<JwtSettings>()
                    ?? throw new InvalidOperationException(
                        "La configuración JWT no se encuentra disponible.");

                options.MapInboundClaims = false;

                options.IncludeErrorDetails = false;

                options.TokenValidationParameters =
                    new TokenValidationParameters
                    {
                        ValidateIssuer = true,

                        ValidIssuer = jwtSettings.Issuer,

                        ValidateAudience = true,

                        ValidAudience = jwtSettings.Audience,

                        ValidateIssuerSigningKey = true,

                        IssuerSigningKey =
                            new SymmetricSecurityKey(
                                Encoding.UTF8.GetBytes(
                                    jwtSettings.Key)),

                        ValidateLifetime = true,

                        RequireExpirationTime = true,

                        RequireSignedTokens = true,

                        ValidAlgorithms = new[]
                        {
                SecurityAlgorithms.HmacSha256
                        },

                        NameClaimType = ClaimTypes.Name,

                        RoleClaimType = ClaimTypes.Role,

                        ClockSkew = TimeSpan.Zero
                    };
            });


            services.AddScoped<IApplicationDbContext>(provider => provider.GetRequiredService<ApplicationDbContext>());

            services.AddTransient<IEmailService, EmailService>();

            // =====================================================
            // SERVICIOS DE AUTENTICACIÓN Y SEGURIDAD
            // =====================================================

            services.AddScoped<ITokenService, TokenService>();

            services.AddScoped<SesionTransactionExecutor>();

            services.AddScoped<ISesionTransactionExecutor>(
                provider => provider
                    .GetRequiredService<SesionTransactionExecutor>());

            services.AddScoped<ISecurityTransactionExecutor>(
                provider => provider
                    .GetRequiredService<SesionTransactionExecutor>());

            services.AddScoped<IAuthorizationTransactionExecutor>(
                provider => provider
                    .GetRequiredService<SesionTransactionExecutor>());

            services.AddScoped<ISesionService, SesionService>();

            services.AddScoped<
                IRevocacionSesionService,
                RevocacionSesionService>();

            services.AddScoped<
                IInvalidacionRecuperacionService,
                InvalidacionRecuperacionService>();

            services.AddScoped<
                IInvalidacionAutorizacionService,
                InvalidacionAutorizacionService>();

            services.AddScoped<
                IAdministracionAccesosService,
                AdministracionAccesosService>();

            services.AddScoped<
                IPermisosEfectivosService,
                PermisosEfectivosService>();

            services.AddScoped<
                IDummyPasswordVerifier,
                DummyPasswordVerifier>();

            services.AddOptions<SeguridadMaintenanceSettings>()
                .Bind(configuration.GetRequiredSection(
                    SeguridadMaintenanceSettings.SectionName))
                .ValidateDataAnnotations()
                .ValidateOnStart();

            services.AddScoped<
                ISeguridadMaintenanceService,
                SeguridadMaintenanceService>();

            return services;
        }
    }
}
