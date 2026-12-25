using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles;

namespace SGC.AntonioAnte.Client.Infrastructure.Security.Authorization;

// Exclusivamente para la presentación; la autorización real está en la API.
public sealed class PermisosCliente
{
    private readonly IServiceProvider _services;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Entrada? _entrada;

    private static readonly TimeSpan Vigencia = TimeSpan.FromSeconds(20);
    // Evitar que el menú y múltiples AuthorizeView repitan una petición fallida.
    private static readonly TimeSpan VigenciaFallo = TimeSpan.FromSeconds(3);
    private static readonly IReadOnlySet<string> Vacio =
        Array.Empty<string>().ToFrozenSet(StringComparer.Ordinal);

    private sealed record Entrada(
        Guid UsuarioId, Guid SesionId, string Jti,
        DateTimeOffset Expiracion, IReadOnlySet<string> Permisos);

    public PermisosCliente(IServiceProvider services) => _services = services;

    public async Task<bool> TienePermisoAsync(ClaimsPrincipal usuario, string permiso)
    {
        if (!Permissions.EsValido(Permissions.ClaimType, permiso))
            return false;

        return (await ObtenerPermisosAsync(usuario)).Contains(permiso);
    }

    // Una consulta para construir el menú completo; el conjunto no es mutable.
    public async Task<IReadOnlySet<string>> ObtenerPermisosAsync(ClaimsPrincipal usuario)
    {
        if (!TryIdentidad(usuario, out var usuarioId, out var sesionId))
            return Vacio;

        var jti = usuario.FindFirst("jti")?.Value ?? string.Empty;

        await _gate.WaitAsync();
        try
        {
            if (!await SigueSiendoSesionActualAsync(usuarioId, sesionId))
                return Vacio;

            if (_entrada is { } e &&
                e.UsuarioId == usuarioId && e.SesionId == sesionId &&
                e.Jti == jti && e.Expiracion > DateTimeOffset.UtcNow)
                return e.Permisos;

            _entrada = null;

            // El HttpClient por defecto es SGC.API, con IdentityHandler.
            var http = _services.GetRequiredService<HttpClient>();
            using var respuesta = await http.GetAsync("api/v1/seguridad/mis-permisos");

            if (!respuesta.IsSuccessStatusCode)
                return RegistrarFallo(usuarioId, sesionId, jti);

            var dto = await respuesta.Content.ReadFromJsonAsync<MisPermisosDto>();

            // La renovación puede cambiar el jti sin cambiar la sesión.
            // Una respuesta de otra sesión nunca concede permisos.
            if (!await SigueSiendoSesionActualAsync(usuarioId, sesionId))
                return Vacio;

            if (dto == null || dto.UsuarioId != usuarioId ||
                dto.SesionId != sesionId || dto.Permisos == null)
                return RegistrarFallo(usuarioId, sesionId, jti);

            var efectivos = dto.Permisos
                .Where(p => Permissions.EsValido(Permissions.ClaimType, p))
                .ToFrozenSet(StringComparer.Ordinal);

            _entrada = new Entrada(usuarioId, sesionId, jti,
                DateTimeOffset.UtcNow.Add(Vigencia), efectivos);

            return efectivos;
        }
        catch (HttpRequestException)
        {
            return RegistrarFallo(usuarioId, sesionId, jti);
        }
        catch (JsonException)
        {
            return RegistrarFallo(usuarioId, sesionId, jti);
        }
        catch (NotSupportedException)
        {
            return RegistrarFallo(usuarioId, sesionId, jti);
        }
        catch (OperationCanceledException)
        {
            return RegistrarFallo(usuarioId, sesionId, jti);
        }
        finally
        {
            _gate.Release();
        }
    }

    private IReadOnlySet<string> RegistrarFallo(Guid usuarioId, Guid sesionId, string jti)
    {
        _entrada = new Entrada(usuarioId, sesionId, jti,
            DateTimeOffset.UtcNow.Add(VigenciaFallo), Vacio);
        return Vacio;
    }

    private async Task<bool> SigueSiendoSesionActualAsync(Guid usuarioId, Guid sesionId)
    {
        // CustomAuthStateProvider solo lee AuthSessionState; no consulta permisos.
        var provider = _services.GetRequiredService<AuthenticationStateProvider>();
        var estado = await provider.GetAuthenticationStateAsync();

        return TryIdentidad(estado.User, out var actualUsuario, out var actualSesion) &&
            actualUsuario == usuarioId && actualSesion == sesionId;
    }

    private static bool TryIdentidad(ClaimsPrincipal usuario, out Guid usuarioId, out Guid sesionId)
    {
        usuarioId = Guid.Empty;
        sesionId = Guid.Empty;

        return usuario.Identity?.IsAuthenticated == true &&
            Guid.TryParse(usuario.FindFirst(ClaimTypes.NameIdentifier)?.Value, out usuarioId) &&
            usuarioId != Guid.Empty &&
            Guid.TryParse(usuario.FindFirst("sid")?.Value, out sesionId) &&
            sesionId != Guid.Empty;
    }
}
