using System;
using Microsoft.AspNetCore.Http;

namespace SGC.AntonioAnte.API.Infrastructure.Security;

public static class MfaCookie
{
    private const string Nombre = "__Secure-SGC-Mfa";
    private const string Ruta = "/api/v1/seguridad/auth";
    // Mismo modelo cross-origin HTTPS que el AuthClient existente. Las rutas
    // que leen esta cookie requieren Origin permitido + X-SGC-Auth.
    private static CookieOptions Opciones() => new()
    {
        HttpOnly = true, Secure = true, SameSite = SameSiteMode.None,
        Path = Ruta, IsEssential = true
    };

    public static string Obtener(HttpRequest request) =>
        request.Cookies.TryGetValue(Nombre, out var valor) ? valor : string.Empty;

    public static void Establecer(HttpResponse response, string valor, DateTimeOffset expira)
    {
        var opciones = Opciones(); opciones.Expires = expira;
        response.Cookies.Append(Nombre, valor, opciones);
    }

    public static void Eliminar(HttpResponse response) => response.Cookies.Delete(Nombre, Opciones());
}
