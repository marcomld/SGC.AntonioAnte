using System;
using System.Security.Cryptography;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;

namespace SGC.AntonioAnte.Application.Seguridad.Departamentos.Policies;

internal static class DepartamentoPolicy
{
    public static string Versionar(Guid id, string nombre, string? descripcion, bool activo) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { Id = id, Nombre = nombre, Descripcion = descripcion, EstadoActivo = activo })));

    public static void ExigirVersion(Departamento departamento, string version)
    {
        if (!string.Equals(version, Versionar(departamento.Id, departamento.Nombre,
            departamento.Descripcion, departamento.EstadoActivo), StringComparison.Ordinal))
            throw new AuthException(AuthErrorCodes.ConflictoConcurrencia,
                "El departamento fue modificado. Actualice la lista antes de continuar.", 409);
    }

    public static async Task<bool> NombreOcupadoAsync(IApplicationDbContext context, string nombre,
        Guid? excluir, CancellationToken ct)
    {
        var norm = nombre.Trim().ToUpperInvariant();
        var query = context.Departamentos.AsNoTracking();
        if (excluir.HasValue)
            query = query.Where(d => d.Id != excluir.Value);
        return await query.AnyAsync(d => d.Nombre.Trim().ToUpper() == norm, ct);
    }

    public static string? NormalizarDescripcion(string? descripcion) =>
        string.IsNullOrWhiteSpace(descripcion) ? null : descripcion.Trim();
}
