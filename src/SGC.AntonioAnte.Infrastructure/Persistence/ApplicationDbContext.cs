using Microsoft.EntityFrameworkCore.Storage;
using SGC.AntonioAnte.Application.Common.Exceptions;
using SGC.AntonioAnte.Shared.Constants;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using SGC.AntonioAnte.Application.Common.Interfaces;
using SGC.AntonioAnte.Domain.Avaluos.Entities;
using SGC.AntonioAnte.Domain.Catastro.Entities;
using SGC.AntonioAnte.Domain.Common;
using SGC.AntonioAnte.Domain.Common.Attributes;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Infrastructure.Persistence
{
    public partial class ApplicationDbContext : IdentityDbContext<Usuario, Rol, Guid>, IApplicationDbContext
    {
        private readonly ICurrentUserService _currentUserService;

        public ApplicationDbContext(
            DbContextOptions<ApplicationDbContext> options,
            ICurrentUserService currentUserService)
            : base(options)
        {
            _currentUserService = currentUserService;
        }

        // =====================================================
        // MÓDULO 1: SEGURIDAD
        // =====================================================

        public DbSet<Auditoria> Auditorias
            => Set<Auditoria>();

        public DbSet<Departamento> Departamentos
            => Set<Departamento>();

        public DbSet<RecuperacionPassword> RecuperacionesPassword
            => Set<RecuperacionPassword>();

        public DbSet<SesionUsuario> SesionesUsuario
            => Set<SesionUsuario>();

        public DbSet<RefreshTokenUtilizado> RefreshTokensUtilizados
            => Set<RefreshTokenUtilizado>();

        // Módulo 2: Catastro
        public DbSet<TipoTenencia> TiposTenencia => Set<TipoTenencia>();
        public DbSet<TipoEstructura> TiposEstructura => Set<TipoEstructura>();
        public DbSet<EstadoConservacion> EstadosConservacion => Set<EstadoConservacion>();
        public DbSet<Propietario> Propietarios => Set<Propietario>();
        public DbSet<Predio> Predios => Set<Predio>();
        public DbSet<Dominio> Dominios => Set<Dominio>();
        public DbSet<BloqueConstruccion> BloquesConstruccion => Set<BloqueConstruccion>();

        // Módulo 4: Avalúos
        public DbSet<PrecioBaseSuelo> PreciosBaseSuelo => Set<PrecioBaseSuelo>();
        public DbSet<CostoReposicion> CostosReposicion => Set<CostoReposicion>();
        public DbSet<FactorDepreciacion> FactoresDepreciacion => Set<FactorDepreciacion>();
        public DbSet<FactorAfectacion> FactoresAfectacion => Set < FactorAfectacion > ();
        public DbSet<LiquidacionPredial> LiquidacionesPrediales => Set<LiquidacionPredial>();

        // Bloqueo de aplicación SQL Server, compartido por todas las instancias de la API.
        // Se libera al finalizar la transacción del ejecutor; la conexión es propiedad de EF.
        public async Task BloquearGestionDepartamentosAsync(CancellationToken cancellationToken)
        {
            var tx = Database.CurrentTransaction
                ?? throw new InvalidOperationException("Se requiere una transacción para gestionar departamentos.");
            var transaccion = tx.GetDbTransaction();
            if (transaccion.IsolationLevel is System.Data.IsolationLevel.Snapshot or System.Data.IsolationLevel.ReadUncommitted)
                throw new InvalidOperationException("El aislamiento de la transacción no permite coordinar departamentos.");

            await using var command = Database.GetDbConnection().CreateCommand();
            command.Transaction = transaccion;
            command.CommandTimeout = 20;
            command.CommandText = @"DECLARE @resultado int;
EXEC @resultado = sys.sp_getapplock
    @Resource = N'SGC:Seguridad:GestionDepartamentos:v1',
    @LockMode = 'Exclusive',
    @LockOwner = 'Transaction',
    @LockTimeout = 10000,
    @DbPrincipal = 'public';
SELECT @resultado;";
            var valor = await command.ExecuteScalarAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (valor is not int resultado || resultado == -999)
                throw new InvalidOperationException("No se pudo obtener el bloqueo de gestión de departamentos.");
            if (resultado < 0)
                throw new AuthException(AuthErrorCodes.ConflictoConcurrencia,
                    "Otra operación está modificando departamentos o funcionarios. Intente nuevamente.", 409);
        }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
        }

    }
}
