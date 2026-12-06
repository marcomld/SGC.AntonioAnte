
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.DependencyInjection;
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

var apiSettings = new ApiEndpointSettings(
    "https://localhost:7245");

builder.Services.AddSingleton(apiSettings);

// =====================================================
// 2. INFRAESTRUCTURA DE SEGURIDAD
// =====================================================

builder.Services.AddAuthorizationCore();

builder.Services.AddSingleton<AuthSessionState>();

builder.Services.AddSingleton<AuthOperationCoordinator>();

builder.Services.AddSingleton<BrowserAuthCoordinator>();

builder.Services.AddScoped<CustomAuthStateProvider>();

builder.Services.AddScoped<AuthenticationStateProvider>(
    provider => provider
        .GetRequiredService<CustomAuthStateProvider>());

builder.Services.AddScoped<
    ILocalStorageService,
    LocalStorageService>();

builder.Services.AddScoped<LogoutPendingState>();

builder.Services.AddScoped<AuthSessionInitializer>();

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
        client.BaseAddress = apiSettings.BaseAddress;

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
        client.BaseAddress = apiSettings.BaseAddress;
    })
    .AddHttpMessageHandler<IdentityHandler>();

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
// 9. CONSTRUIR APLICACIÓN
// =====================================================

var host = builder.Build();

// =====================================================
// 10. RESTAURAR SESIÓN ANTES DE RENDERIZAR
// =====================================================

var sessionInitializer = host.Services
    .GetRequiredService<AuthSessionInitializer>();

using (var initializationTimeout =
    new CancellationTokenSource(
        TimeSpan.FromSeconds(15)))
{
    try
    {
        await sessionInitializer.InicializarAsync(
            initializationTimeout.Token);
    }
    catch (OperationCanceledException)
        when (initializationTimeout.IsCancellationRequested)
    {
        // Permitir iniciar Blazor aunque la API
        // no haya respondido durante la inicialización.
    }
}

// =====================================================
// 11. INICIAR APLICACIÓN
// =====================================================

await host.RunAsync();
