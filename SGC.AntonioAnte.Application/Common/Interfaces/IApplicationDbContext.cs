using Microsoft.EntityFrameworkCore;
using SGC.AntonioAnte.Domain.Catastro.Entities;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Domain.Avaluos.Entities;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Common.Interfaces
{
    public interface IApplicationDbContext
    {
        // =====================================================
        // MÓDULO 1: SEGURIDAD
        // =====================================================

        DbSet<Auditoria> Auditorias { get; }

        DbSet<Departamento> Departamentos { get; }

        DbSet<RecuperacionPassword> RecuperacionesPassword { get; }

        DbSet<SesionUsuario> SesionesUsuario { get; }

        DbSet<RefreshTokenUtilizado> RefreshTokensUtilizados { get; }

        // =====================================================
        // MÓDULO 2: CATASTRO
        // =====================================================

        DbSet<TipoTenencia> TiposTenencia { get; }

        DbSet<TipoEstructura> TiposEstructura { get; }

        DbSet<EstadoConservacion> EstadosConservacion { get; }

        DbSet<Propietario> Propietarios { get; }

        DbSet<Predio> Predios { get; }

        DbSet<Dominio> Dominios { get; }

        DbSet<BloqueConstruccion> BloquesConstruccion { get; }

        // =====================================================
        // MÓDULO 4: AVALÚOS
        // =====================================================

        DbSet<PrecioBaseSuelo> PreciosBaseSuelo { get; }

        DbSet<CostoReposicion> CostosReposicion { get; }

        DbSet<FactorDepreciacion> FactoresDepreciacion { get; }

        DbSet<FactorAfectacion> FactoresAfectacion { get; }

        DbSet<LiquidacionPredial> LiquidacionesPrediales { get; }

        // =====================================================
        // PERSISTENCIA
        // =====================================================

        Task<int> SaveChangesAsync(
            CancellationToken cancellationToken);
    }
}