using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using System;
using System.Security.Cryptography;

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad
{
    public class DummyPasswordVerifier : IDummyPasswordVerifier
    {
        private readonly IPasswordHasher<Usuario> _passwordHasher;

        private readonly Usuario _usuarioFicticio = new()
        {
            Id = Guid.NewGuid(),
            UserName = "__dummy_auth_user__"
        };

        private readonly string _passwordHash;

        public DummyPasswordVerifier(
            IPasswordHasher<Usuario> passwordHasher)
        {
            _passwordHasher = passwordHasher;

            var passwordAleatoria = Convert.ToBase64String(
                RandomNumberGenerator.GetBytes(32));

            _passwordHash = _passwordHasher.HashPassword(
                _usuarioFicticio,
                passwordAleatoria);
        }

        public void Verificar(string password)
        {
            _passwordHasher.VerifyHashedPassword(
                _usuarioFicticio,
                _passwordHash,
                password);
        }
    }
}