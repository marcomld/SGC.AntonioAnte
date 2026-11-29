using Microsoft.AspNetCore.Http;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using System;

namespace SGC.AntonioAnte.API.Infrastructure.Security
{
    public static class RefreshTokenCookie
    {
        public const string CookieName =
            "__Secure-SGC.RefreshToken";

        public const string CookiePath =
            "/api/v1/seguridad/auth";

        public static string? Obtener(
            HttpRequest request)
        {
            return request.Cookies.TryGetValue(
                CookieName,
                out var token)
                    ? token
                    : null;
        }

        public static void Establecer(
            HttpResponse response,
            ResultadoSesion sesion)
        {
            var options = CrearOpciones();

            if (sesion.Recordarme)
            {
                options.Expires = new DateTimeOffset(
                    DateTime.SpecifyKind(
                        sesion.FechaExpiracionSesion,
                        DateTimeKind.Utc));
            }

            response.Cookies.Append(
                CookieName,
                sesion.RefreshToken,
                options);
        }

        public static void Eliminar(
            HttpResponse response)
        {
            response.Cookies.Delete(
                CookieName,
                CrearOpciones());
        }

        private static CookieOptions CrearOpciones()
        {
            return new CookieOptions
            {
                HttpOnly = true,

                Secure = true,

                SameSite = SameSiteMode.Strict,

                Path = CookiePath,

                IsEssential = true
            };
        }
    }
}