using System.Reflection;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;

namespace soft.square.net.WebApi.Modules.Audience.Infrastructure.Data;

/// <summary>
/// The module's tenant data: schema "audience" in each tenant's database (table prefix on engines without schemas).
/// The platform's <see cref="TenantDbContext"/> adds the tenant filter on every <c>ITenantOwned</c> entity and stamps
/// the tenant on save. The mappings are the <c>IEntityTypeConfiguration</c> classes in <c>Data/Config</c>; the
/// migrations, one set per engine, are in <c>Data/Migrations/&lt;Provider&gt;</c>. There is no table for IP addresses,
/// user agents or any device data, by design.
/// </summary>
public sealed class AudienceDbContext(DbContextOptions<AudienceDbContext> options, ITenantContext tenant) : TenantDbContext(options, tenant)
{
    protected override string Schema => "audience";

    public DbSet<Subscriber> Subscribers => Set<Subscriber>();
    public DbSet<ConsentRecord> Consents => Set<ConsentRecord>();
    public DbSet<ConsentLogEntry> ConsentLog => Set<ConsentLogEntry>();

    protected override void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
}
