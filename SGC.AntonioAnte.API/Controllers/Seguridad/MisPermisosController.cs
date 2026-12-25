using System;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Shared.Constants;
using SGC.AntonioAnte.Shared.DTOs.Seguridad.Roles;

namespace SGC.AntonioAnte.API.Controllers.Seguridad;

[ApiController]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
[Route("api/v1/seguridad/mis-permisos")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MisPermisosController : ControllerBase
{
    private readonly IPermisosEfectivosService _permisos;

    public MisPermisosController(IPermisosEfectivosService permisos)
        => _permisos = permisos;

    [HttpGet]
    public async Task<IActionResult> Consultar(CancellationToken ct)
    {
        // No se acepta un identificador de usuario ni de sesión desde la URL.
        if (!Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var usuarioId) ||
            usuarioId == Guid.Empty ||
            !Guid.TryParse(User.FindFirst("sid")?.Value, out var sesionId) ||
            sesionId == Guid.Empty)
            return Unauthorized();

        var permisos = await _permisos.ObtenerPermisosAsync(usuarioId, ct);

        return Ok(new MisPermisosDto
        {
            UsuarioId = usuarioId,
            SesionId = sesionId,
            Permisos = permisos
                .Where(p => Permissions.EsValido(Permissions.ClaimType, p))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList()
        });
    }
}
