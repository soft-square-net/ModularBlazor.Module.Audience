using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;

namespace soft.square.net.WebApi.Modules.Audience.Infrastructure.Data.Config;

public sealed class SubscriberConfiguration : IEntityTypeConfiguration<Subscriber>
{
    public void Configure(EntityTypeBuilder<Subscriber> subscriber)
    {
        subscriber.ToTable("subscribers");
        subscriber.HasKey(s => s.Id);
        subscriber.Property(s => s.Id).ValueGeneratedNever();
        subscriber.Property(s => s.Email).HasMaxLength(EmailAddress.MaxLength).IsRequired();
        subscriber.Property(s => s.Language).HasMaxLength(8).IsRequired();
        subscriber.Property(s => s.Status).HasConversion<int>();
        subscriber.Property(s => s.ConfirmNonce).HasMaxLength(64);

        // The email is unique per tenant (the tenant filter keeps tenants apart; the index makes it a rule).
        subscriber.HasIndex(s => new { s.TenantId, s.Email }).IsUnique();
        // The retention job looks for old pending sign-ups.
        subscriber.HasIndex(s => new { s.Status, s.CreatedAt });

        subscriber.HasMany(s => s.Consents).WithOne().HasForeignKey("SubscriberId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        subscriber.Navigation(s => s.Consents).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class ConsentRecordConfiguration : IEntityTypeConfiguration<ConsentRecord>
{
    public void Configure(EntityTypeBuilder<ConsentRecord> consent)
    {
        consent.ToTable("consents");
        consent.HasKey(c => c.Id);
        consent.Property(c => c.Kind).HasMaxLength(16).IsRequired();
        consent.Property(c => c.WordingVersion).HasMaxLength(32).IsRequired();
        consent.Property(c => c.Source).HasMaxLength(64).IsRequired();
    }
}

public sealed class ConsentLogEntryConfiguration : IEntityTypeConfiguration<ConsentLogEntry>
{
    public void Configure(EntityTypeBuilder<ConsentLogEntry> entry)
    {
        entry.ToTable("consent_log");
        entry.HasKey(e => e.Id);
        entry.Property(e => e.Id).ValueGeneratedNever();
        entry.Property(e => e.Kind).HasMaxLength(16).IsRequired();
        entry.Property(e => e.Event).HasConversion<int>();
        entry.Property(e => e.WordingVersion).HasMaxLength(32).IsRequired();
        entry.Property(e => e.Source).HasMaxLength(64).IsRequired();
        // A subscriber is only an id here: no foreign key, so the log survives the subscriber's erase and its purge.
        entry.HasIndex(e => new { e.TenantId, e.At });
        entry.HasIndex(e => e.SubscriberId);
    }
}
