using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Models;
using SGC.AntonioAnte.Application.Seguridad.Auth.Settings;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad
{
    public class TokenService : ITokenService
    {
        private readonly JwtSettings _settings;

        public TokenService(IOptions<JwtSettings> settings)
        {
            _settings = settings.Value;
        }

        public ResultadoAccessToken GenerarAccessToken(
            Usuario usuario,
            Guid sesionId,
            IEnumerable<string> roles,
            DateTime fechaExpiracionSesion)
        {
            var ahora = DateTime.UtcNow;

            var expiracionConfigurada = ahora.AddMinutes(
                _settings.AccessTokenMinutes);

            // El JWT nunca debe superar la vigencia de la sesión.
            var expiracionReal =
                expiracionConfigurada < fechaExpiracionSesion
                    ? expiracionConfigurada
                    : fechaExpiracionSesion;

            if (expiracionReal <= ahora)
            {
                throw new InvalidOperationException(
                    "No se puede emitir un JWT para una sesión expirada.");
            }

            var claims = new List<Claim>
            {
                new Claim(
                    JwtRegisteredClaimNames.Sub,
                    usuario.Id.ToString()),

                new Claim(
                    JwtRegisteredClaimNames.Jti,
                    Guid.NewGuid().ToString()),

                new Claim(
                    "sid",
                    sesionId.ToString()),

                new Claim(
                    ClaimTypes.NameIdentifier,
                    usuario.Id.ToString()),

                new Claim(
                    ClaimTypes.Name,
                    $"{usuario.Nombres} {usuario.Apellidos}"),

                new Claim(
                    "DepartamentoId",
                    usuario.DepartamentoId?.ToString()
                        ?? string.Empty),

                new Claim(
                    JwtRegisteredClaimNames.Iat,
                    new DateTimeOffset(ahora)
                        .ToUnixTimeSeconds()
                        .ToString(),
                    ClaimValueTypes.Integer64)
            };

            foreach (var rol in roles.Distinct())
            {
                claims.Add(new Claim(
                    ClaimTypes.Role,
                    rol));
            }

            var key = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(_settings.Key));

            var credenciales = new SigningCredentials(
                key,
                SecurityAlgorithms.HmacSha256);

            var jwt = new JwtSecurityToken(
                issuer: _settings.Issuer,
                audience: _settings.Audience,
                claims: claims,
                notBefore: ahora,
                expires: expiracionReal,
                signingCredentials: credenciales);

            var token =
                new JwtSecurityTokenHandler().WriteToken(jwt);

            return new ResultadoAccessToken(
                token,
                expiracionReal);
        }

        public string GenerarRefreshToken()
        {
            var bytes = RandomNumberGenerator.GetBytes(32);

            // Base64Url: evita caracteres problemáticos
            // al transportar el token en cookies.
            return Base64UrlEncoder.Encode(bytes);
        }

        public string CalcularHashRefreshToken(
            string refreshToken)
        {
            var bytes = Encoding.UTF8.GetBytes(refreshToken);

            return Convert.ToHexString(
                SHA256.HashData(bytes));
        }

        public bool CompararHashes(
            string hashEsperado,
            string hashRecibido)
        {
            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(hashEsperado),
                Encoding.UTF8.GetBytes(hashRecibido));
        }
    }
}