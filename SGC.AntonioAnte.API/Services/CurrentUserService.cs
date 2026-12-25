using Microsoft.AspNetCore.Http;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Security.Claims;

namespace SGC.AntonioAnte.API.Services;
public class CurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    public CurrentUserService(IHttpContextAccessor httpContextAccessor) => _httpContextAccessor = httpContextAccessor;
    private HttpContext? Contexto => _httpContextAccessor.HttpContext;
    public string? UsuarioId
    {
        get
        {
            var usuario = Contexto?.User;
            if (usuario?.Identity?.IsAuthenticated != true) return null;
            return usuario.FindFirstValue(ClaimTypes.NameIdentifier) ?? usuario.FindFirstValue("sub");
        }
    }
    public Guid? UsuarioIdGuid => Guid.TryParse(UsuarioId, out var id) ? id : null;
    public Guid? SesionId
    {
        get
        {
            var usuario = Contexto?.User;
            if (usuario?.Identity?.IsAuthenticated != true) return null;
            return Guid.TryParse(usuario.FindFirstValue("sid"), out var id) ? id : null;
        }
    }
    public string IpAddress => AuditDetail.Limitar(Contexto?.Connection.RemoteIpAddress?.ToString(), 45);
    public string UserAgent => AuditDetail.Limitar(Contexto?.Request.Headers["User-Agent"].ToString(), 512);
}
