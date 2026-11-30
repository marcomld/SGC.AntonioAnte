using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using SGC.AntonioAnte.Client;
using SGC.AntonioAnte.Client.Infrastructure.Http;
using SGC.AntonioAnte.Client.Infrastructure.Security;
using SGC.AntonioAnte.Client.Services;
using SGC.AntonioAnte.Client.Services.Avaluos.Contracts;
using SGC.AntonioAnte.Client.Services.Avaluos.Implementation;
using SGC.AntonioAnte.Client.Services.Catastro.Contracts;
using SGC.AntonioAnte.Client.Services.Catastro.Implementation;
using SGC.AntonioAnte.Client.Services.Contracts;
using SGC.AntonioAnte.Client.Services.Seguridad.Contracts;
using SGC.AntonioAnte.Client.Services.Seguridad.Implementation;

var builder =
    WebAssemblyHostBuilder.CreateDefault(args);

builder.RootComponents.Add<App>("#app");

builder.RootComponents.Add<HeadOutlet>("head::after");

// =====================================================
// 1. CONFIGURACIÓN DE LA API
// =====================================================

var apiUrlBase = "https://localhost:7245";

// =====================================================
// 2. INFRAESTRUCTURA DE SEGURIDAD
// =====================================================

builder.Services.AddAuthorizationCore();

builder.Services.AddSingleton<AuthSessionState>();

builder.Services.AddSingleton<AuthOperationCoordinator>();

builder.Services.AddScoped<CustomAuthStateProvider>();

builder.Services.AddScoped<AuthenticationStateProvider>(
    provider => provider
        .GetRequiredService<CustomAuthStateProvider>());

// Almacenamiento de preferencias no sensibles.

builder.Services.AddScoped<
    ILocalStorageService,
    LocalStorageService>();

// Estado temporal para recuperación de contraseña.

builder.Services.AddScoped<PasswordRecoveryState>();

// =====================================================
// 3. HANDLERS HTTP
// =====================================================

builder.Services.AddTransient<AuthCookieHandler>();

builder.Services.AddTransient<IdentityHandler>();

// =====================================================
// 4. CLIENTE HTTP DE AUTENTICACIÓN
// =====================================================

builder.Services.AddHttpClient(
    "AuthClient",
    client =>
    {
        client.BaseAddress = new Uri(apiUrlBase);

        client.Timeout = TimeSpan.FromSeconds(60);
    })
    .AddHttpMessageHandler<AuthCookieHandler>();

// =====================================================
// 5. CLIENTE HTTP PRINCIPAL
// =====================================================

builder.Services.AddHttpClient(
    "SGC.API",
    client =>
    {
        client.BaseAddress = new Uri(apiUrlBase);
    })
    .AddHttpMessageHandler<IdentityHandler>();

// Cliente predeterminado para los servicios protegidos.

builder.Services.AddScoped(provider =>
    provider
        .GetRequiredService<IHttpClientFactory>()
        .CreateClient("SGC.API"));

// =====================================================
// 6. MÓDULO 1: SEGURIDAD
// =====================================================

builder.Services.AddScoped<
    IAuthService,
    AuthService>();

builder.Services.AddScoped<
    IUsuarioService,
    UsuarioService>();

builder.Services.AddScoped<
    IDepartamentoService,
    DepartamentoService>();

builder.Services.AddScoped<
    IRoleService,
    RoleService>();

builder.Services.AddScoped<
    IAuditoriaService,
    AuditoriaService>();

// =====================================================
// 7. MÓDULO 2: CATASTRO
// =====================================================

builder.Services.AddScoped<
    ICatalogoService,
    CatalogoService>();

builder.Services.AddScoped<
    IPropietarioService,
    PropietarioService>();

builder.Services.AddScoped<
    IPredioService,
    PredioService>();

// =====================================================
// 8. MÓDULO 4: AVALÚOS
// =====================================================

builder.Services.AddScoped<
    IAvaluosService,
    AvaluosService>();

builder.Services.AddScoped<
    IAvaluosParametrosService,
    AvaluosParametrosService>();

// =====================================================
// 9. INICIAR APLICACIÓN
// =====================================================

await builder.Build().RunAsync();