using Microsoft.AspNetCore.Identity;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Seguridad.Auth.Interfaces
{
    public interface IInvalidacionAutorizacionService
    {
        Task<int> PrepararInvalidacionAsync(
            IApplicationDbContext context,
            UserManager<Usuario> userManager,
            Usuario usuario,
            string motivo,
            CancellationToken cancellationToken);
    }
}