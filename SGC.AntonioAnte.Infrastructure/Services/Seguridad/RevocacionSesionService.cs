using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Infrastructure.Services.Seguridad
{
    public class RevocacionSesionService
        : IRevocacionSesionService
    {
        private readonly ICurrentUserService _currentUserService;

        public RevocacionSesionService(
            ICurrentUserService currentUserService)
        {
            _currentUserService = currentUserService;
        }

        public async Task<int> PrepararRevocacionAsync(
            IApplicationDbContext context,
            Guid usuarioId,
            string motivo,
            DateTime fechaActualUtc,
            CancellationToken cancellationToken)
        {
            var sesiones = await context.SesionesUsuario
                .Where(x =>
                    x.UsuarioId == usuarioId &&
                    x.FechaRevocacion == null &&
                    x.FechaExpiracion > fechaActualUtc)
                .ToListAsync(cancellationToken);

            foreach (var sesion in sesiones)
            {
                sesion.Revocar(
                    motivo,
                    fechaActualUtc);

                context.Auditorias.Add(new Auditoria
                {
                    UsuarioId =
                        _currentUserService.UsuarioIdGuid,

                    Accion =
                        AuditActions.SesionRevocada,

                    Entidad = "SesionUsuario",

                    EntidadId =
                        sesion.Id.ToString(),

                    DatosAdicionales =
                        $"Funcionario afectado: {usuarioId}. " +
                        $"Motivo de revocación: {motivo}.",

                    DireccionIp =
                        _currentUserService.IpAddress,

                    Navegador =
                        _currentUserService.UserAgent,

                    FechaCreacion =
                        fechaActualUtc
                });
            }

            if (sesiones.Count > 0)
            {
                context.Auditorias.Add(new Auditoria
                {
                    UsuarioId =
                        _currentUserService.UsuarioIdGuid,

                    Accion =
                        AuditActions.SesionesRevocadas,

                    Entidad = "Usuario",

                    EntidadId =
                        usuarioId.ToString(),

                    DatosAdicionales =
                        $"Sesiones revocadas: {sesiones.Count}. " +
                        $"Motivo: {motivo}.",

                    DireccionIp =
                        _currentUserService.IpAddress,

                    Navegador =
                        _currentUserService.UserAgent,

                    FechaCreacion =
                        fechaActualUtc
                });
            }

            // No ejecutamos SaveChangesAsync.
            // No iniciamos una transacción adicional.
            // No adquirimos un segundo bloqueo.

            return sesiones.Count;
        }
    }
}