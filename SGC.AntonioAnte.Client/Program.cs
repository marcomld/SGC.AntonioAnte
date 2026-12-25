using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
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
using SGC.AntonioAnte.Client.Infrastructure.Security.Authorization;

var builder =
    WebAssemblyHostBuilder.CreateDefault(args);

builder.RootComponents.Add<App>("#app");

builder.RootComponents.Add<HeadOutlet>("head::after");

// =====================================================
// 1. CONFIGURACIÓN CENTRALIZADA DE LA API
// =====================================================

var apiSection = builder.Configuration
    .GetRequiredSection(
        ApiEndpointSettings.SectionName);

var apiSettings = new ApiEndpointSettings(
    apiSection["BaseUrl"]
        ?? throw new InvalidOperationException(
            "No se configuró la dirección base de la API."),

    apiSection.GetValue<int>(
        "AuthTimeoutSeconds", 60),

    apiSection.GetValue<int>(
        "RequestTimeoutSeconds", 100),

    apiSection.GetValue<int>(
        "InitializationTimeoutSeconds", 15),

    apiSection.GetValue<int>(
        "RefreshMarginSeconds", 60),

    apiSection.GetValue<int>(
        "DefaultRetryAfterSeconds", 60)
);

builder.Services.AddSingleton(apiSettings);

// =====================================================
// 2. INFRAESTRUCTURA DE SEGURIDAD
// =====================================================

builder.Services.AddSgcClientAuthorization();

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

builder.Services.AddScoped<LegacyAuthStorageCleaner>();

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
        client.BaseAddress =
            apiSettings.BaseAddress;

        client.Timeout =
            TimeSpan.FromSeconds(
                apiSettings.AuthTimeoutSeconds);
    })
    .AddHttpMessageHandler<AuthCookieHandler>();

builder.Services.AddHttpClient("ActivacionClient", client =>
{
    client.BaseAddress = apiSettings.BaseAddress;
    client.Timeout = TimeSpan.FromSeconds(apiSettings.AuthTimeoutSeconds);
    client.DefaultRequestHeaders.Add("X-SGC-Auth", "1");
});

// =====================================================
// 5. CLIENTE HTTP PRINCIPAL
// =====================================================

builder.Services.AddHttpClient(
    "SGC.API",
    client =>
    {
        client.BaseAddress =
            apiSettings.BaseAddress;

        client.Timeout =
            TimeSpan.FromSeconds(
                apiSettings.RequestTimeoutSeconds);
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
// 10. LIMPIAR CREDENCIALES OBSOLETAS
// =====================================================

var storageCleaner = host.Services
    .GetRequiredService<LegacyAuthStorageCleaner>();

var sessionState = host.Services
    .GetRequiredService<AuthSessionState>();

var almacenamientoDisponible = true;

try
{
    await storageCleaner.LimpiarAsync();
}
catch (JSException)
{
    almacenamientoDisponible = false;

    sessionState.LimpiarSesion(
        EstadoSesionCliente.ConexionNoDisponible);
}

// =====================================================
// 11. RESTAURAR SESIÓN EXISTENTE
// =====================================================

if (almacenamientoDisponible)
{
    var sessionInitializer = host.Services
        .GetRequiredService<AuthSessionInitializer>();

    using var initializationTimeout =
        new CancellationTokenSource(
            TimeSpan.FromSeconds(
                apiSettings.InitializationTimeoutSeconds));

    try
    {
        await sessionInitializer.InicializarAsync(
            initializationTimeout.Token);
    }
    catch (OperationCanceledException)
        when (initializationTimeout.IsCancellationRequested)
    {
        sessionState.CambiarEstado(
            EstadoSesionCliente.ConexionNoDisponible);
    }
}

// =====================================================
// 12. INICIAR APLICACIÓN
// =====================================================

await host.RunAsync();