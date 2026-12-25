using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using SGC.AntonioAnte.Domain.Common;
using SGC.AntonioAnte.Domain.Common.Attributes;
using SGC.AntonioAnte.Domain.Seguridad.Entities;
using SGC.AntonioAnte.Shared.Constants;
using System.Reflection;

namespace SGC.AntonioAnte.Infrastructure.Persistence;

public partial class ApplicationDbContext
{
    // Todas las sobrecargas pasan por el mismo mecanismo.
    public override int SaveChanges() => SaveChanges(true);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var entradas = PrepararEntradas();
        // No ejecutar consultas síncronas por auditoría. Los IDs siempre se conservan.
        var nuevas = GenerarAuditorias(entradas, new Dictionary<Guid, string>(), DateTime.UtcNow);
        Auditorias.AddRange(nuevas);
        try { return base.SaveChanges(acceptAllChangesOnSuccess); }
        catch { DescartarAutomaticas(nuevas); throw; }
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => SaveChangesAsync(true, cancellationToken);

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entradas = PrepararEntradas();
        var ids = entradas.Where(e => e.Entity is Usuario)
            .SelectMany(e => e.Properties.Where(p => p.Metadata.Name == nameof(Usuario.DepartamentoId) &&
                (e.State != EntityState.Modified || Cambio(p)))
                .SelectMany(p => new[] { p.OriginalValue, p.CurrentValue }))
            .OfType<Guid>().Where(id => id != Guid.Empty).Distinct().ToArray();
        var departamentos = new Dictionary<Guid, string>();
        // Lectura por lote, sin seguimiento, con un máximo de 500 parámetros por consulta.
        foreach (var lote in ids.Chunk(500))
        {
            var filas = await Departamentos.AsNoTracking()
                .Where(d => lote.Contains(d.Id))
                .Select(d => new { d.Id, d.Nombre }).ToListAsync(cancellationToken);
            foreach (var fila in filas) departamentos[fila.Id] = fila.Nombre;
        }
        var nuevas = GenerarAuditorias(entradas, departamentos, DateTime.UtcNow);
        Auditorias.AddRange(nuevas);
        try { return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken); }
        catch { DescartarAutomaticas(nuevas); throw; }
    }

    private void DescartarAutomaticas(IEnumerable<Auditoria> nuevas)
    {
        // Las explícitas y los cambios de negocio siguen a cargo de la unidad de trabajo.
        foreach (var nueva in nuevas)
            if (Entry(nueva).State == EntityState.Added) Entry(nueva).State = EntityState.Detached;
    }

    private static readonly HashSet<string> Metadatos = new(StringComparer.Ordinal)
        { "FechaCreacion", "CreadoPor", "FechaModificacion", "ModificadoPor" };
    private static readonly HashSet<string> OmitidosLegado = new(StringComparer.OrdinalIgnoreCase)
        { "ConcurrencyStamp", "SecurityStamp", "NormalizedEmail", "NormalizedUserName",
          "PasswordHash", "AccessFailedCount", "LockoutEnd", "LockoutEnabled",
          "TwoFactorEnabled", "PhoneNumberConfirmed", "EmailConfirmed" };

    private List<EntityEntry> PrepararEntradas()
    {
        ChangeTracker.DetectChanges();
        // Forzar las cascadas previstas antes de comprobar la inmutabilidad.
        ChangeTracker.CascadeChanges();
        if (ChangeTracker.Entries<Auditoria>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Los registros de auditoría son de solo inserción.");

        var ahora = DateTime.UtcNow;
        var actor = _currentUserService.UsuarioId ?? _currentUserService.UsuarioIdGuid?.ToString() ?? "Sistema";
        foreach (var entry in ChangeTracker.Entries<AuditableEntity>().ToList())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.FechaCreacion = ahora;
                entry.Entity.CreadoPor = actor;
                // Respetar EstadoActivo definido por la entidad o por el comando.
            }
            else if (entry.State == EntityState.Modified)
            {
                // El alta no debe reescribirse desde una edición; los metadatos de
                // modificación los asigna el contexto solamente ante un cambio real.
                var cambioReal = entry.Properties.Any(p => !Metadatos.Contains(p.Metadata.Name) && Cambio(p));
                foreach (var p in entry.Properties.Where(p => Metadatos.Contains(p.Metadata.Name)))
                {
                    p.CurrentValue = p.OriginalValue;
                    p.IsModified = false;
                }
                if (cambioReal)
                {
                    entry.Entity.FechaModificacion = ahora;
                    entry.Entity.ModificadoPor = actor;
                }
            }
        }
        ChangeTracker.DetectChanges();
        return ChangeTracker.Entries().Where(e =>
            e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();
    }

    private static bool Cambio(PropertyEntry p) =>
        p.IsModified && !(p.Metadata.GetValueComparer()?.Equals(p.OriginalValue, p.CurrentValue)
            ?? Equals(p.OriginalValue, p.CurrentValue));

    private static bool EsModuloLegado(EntityEntry e)
    {
        var ns = e.Metadata.ClrType.Namespace ?? "";
        return ns == "SGC.AntonioAnte.Domain.Catastro.Entities" ||
               ns == "SGC.AntonioAnte.Domain.Avaluos.Entities";
    }

    private static bool CampoVisible(EntityEntry e, string n)
    {
        // Lista positiva por tipo para Seguridad. Los campos nuevos son privados por defecto.
        if (e.Entity is Usuario)
            return n is "Identificacion" or "Nombres" or "Apellidos" or "Email" or "DepartamentoId"
                or "EstadoActivo" or "EmailConfirmed" or "TwoFactorEnabled";
        if (e.Entity is Rol) return n is "Name" or "Descripcion";
        if (e.Entity is Departamento) return n is "Nombre" or "Descripcion" or "EstadoActivo";
        return EsModuloLegado(e) && !Metadatos.Contains(n) && !OmitidosLegado.Contains(n);
    }

    private static object? ValorSeguridad(EntityEntry e, PropertyEntry p, object? valor,
        IReadOnlyDictionary<Guid, string> departamentos)
    {
        var n = p.Metadata.Name;
        if (e.Entity is Usuario && n == "DepartamentoId" && valor is Guid id)
            return new { Id = id, Nombre = departamentos.TryGetValue(id, out var nombre)
                ? AuditDetail.Limitar(nombre, 100) : null };
        // Registrar el cambio de PII y texto libre sin copiar su contenido.
        if (e.Entity is Usuario && n is "Identificacion" or "Nombres" or "Apellidos" or "Email"
            || n == "Descripcion") return valor == null ? null : "[reservado]";
        return valor is string texto ? AuditDetail.Limitar(texto, 256) : valor;
    }

    private static string Accion(EntityEntry e, string entidad, bool? cambioEstado)
    {
        if (e.Entity is Usuario) return e.State switch
        {
            EntityState.Added => AuditActions.CrearUsuario,
            EntityState.Deleted => AuditActions.EliminarUsuario,
            _ => cambioEstado == true ? AuditActions.ActivarUsuario :
                 cambioEstado == false ? AuditActions.DesactivarUsuario : AuditActions.ActualizarUsuario
        };
        if (e.Entity is Rol) return e.State switch
        {
            EntityState.Added => AuditActions.CrearRol,
            EntityState.Deleted => AuditActions.EliminarRol,
            _ => AuditActions.ActualizarRol
        };
        if (e.Entity is Departamento) return e.State switch
        {
            EntityState.Added => AuditActions.CrearDepartamento,
            EntityState.Deleted => AuditActions.EliminarDepartamento,
            _ => cambioEstado == true ? AuditActions.ActivarDepartamento :
                 cambioEstado == false ? AuditActions.DesactivarDepartamento : AuditActions.ActualizarDepartamento
        };
        var verbo = e.State == EntityState.Added ? "CREAR" : e.State == EntityState.Deleted ? "ELIMINAR" :
            cambioEstado == true ? "ACTIVAR" : cambioEstado == false ? "DESACTIVAR" : "ACTUALIZAR";
        return $"{verbo}_{entidad.ToUpperInvariant()}";
    }

    private List<Auditoria> GenerarAuditorias(List<EntityEntry> entradas,
        IReadOnlyDictionary<Guid, string> departamentos, DateTime ahora)
    {
        var nuevas = new List<Auditoria>();
        foreach (var e in entradas)
        {
            var seguridad = e.Entity is Usuario or Rol or Departamento;
            if (!seguridad && !EsModuloLegado(e)) continue;
            var entidad = e.Metadata.ClrType.Name;
            var campos = e.Properties.Where(p => CampoVisible(e, p.Metadata.Name) &&
                (e.State != EntityState.Modified || Cambio(p))).ToList();
            if (e.State == EntityState.Modified && campos.Count == 0) continue;

            bool? estado = null;
            if (e.State == EntityState.Modified &&
                campos.FirstOrDefault(p => p.Metadata.Name == "EstadoActivo")?.CurrentValue is bool activo)
                estado = activo;

            // Si hay otros cambios reales, se conserva el delta completo; la acción destaca el estado.
            var cambios = campos.Select(p =>
            {
                object? anterior = e.State == EntityState.Added ? null : p.OriginalValue;
                object? nuevo = e.State == EntityState.Deleted ? null : p.CurrentValue;
                return new
                {
                    Campo = p.Metadata.Name,
                    Anterior = seguridad ? ValorSeguridad(e, p, anterior, departamentos) : ValorLegado(e, p, anterior),
                    Nuevo = seguridad ? ValorSeguridad(e, p, nuevo, departamentos) : ValorLegado(e, p, nuevo)
                };
            }).ToList();
            var datos = JsonSerializer.Serialize(new { Version = 2, Cambios = cambios });
            // Los otros módulos conservan sus deltas en BD, no se certifica su contenido.
            // No publicar automáticamente su carga histórica ni su texto libre.
            nuevas.Add(new Auditoria
            {
                UsuarioId = _currentUserService.UsuarioIdGuid,
                Accion = Accion(e, entidad, estado),
                Entidad = entidad,
                EntidadId = e.Properties.FirstOrDefault(p => p.Metadata.Name == "Id")?.CurrentValue?.ToString() ?? "N/A",
                DatosAdicionales = seguridad ? AuditDetail.Verificado(datos) : datos,
                DireccionIp = AuditDetail.Limitar(_currentUserService.IpAddress, 128),
                Navegador = AuditDetail.Limitar(_currentUserService.UserAgent, 512),
                FechaCreacion = ahora
            });
        }
        return nuevas;
    }

    // Compatibilidad de deltas de Catastro/Avalúos: IDs siempre conservados;
    // usar la navegación solo cuando su PK coincide con el valor del extremo concreto.
    // No consultar la BD de forma síncrona ni resolver un valor anterior con el destino nuevo.
    private static object? ValorLegado(EntityEntry e, PropertyEntry p, object? valor)
    {
        if (valor == null) return null;
        var attr = p.Metadata.PropertyInfo?.GetCustomAttribute<AuditDisplayNameAttribute>();
        if (attr != null)
        {
            var relacion = e.Metadata.FindNavigation(attr.NavigationPropertyName);
            if (relacion != null && !relacion.IsCollection)
            {
                var fk = relacion.ForeignKey;
                if (fk.Properties.Count == 1 && fk.PrincipalKey.Properties.Count == 1 &&
                    fk.Properties[0].Name == p.Metadata.Name &&
                    e.Reference(relacion.Name).IsLoaded &&
                    e.Reference(relacion.Name).CurrentValue is { } nav)
                {
                    var clave = fk.PrincipalKey.Properties[0].PropertyInfo?.GetValue(nav);
                    if (Equals(clave, valor))
                        return new { Id = valor.ToString(), Nombre = nav.GetType()
                            .GetProperty(attr.DisplayPropertyName)?.GetValue(nav)?.ToString() };
                }
            }
        }
        return valor.ToString();
    }
}
