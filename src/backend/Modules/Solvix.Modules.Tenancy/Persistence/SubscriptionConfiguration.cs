namespace Solvix.Modules.Tenancy.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Solvix.Modules.Tenancy.Domain;

internal sealed class TenantSubscriptionConfiguration : IEntityTypeConfiguration<TenantSubscription>
{
    public void Configure(EntityTypeBuilder<TenantSubscription> builder)
    {
        builder.ToTable("tenant_subscriptions");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.PlanCode).HasMaxLength(32).IsRequired();
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(s => s.GraceDays).IsRequired();
        builder.Property(s => s.Notes).HasMaxLength(TenantSubscription.NotesMaxLength);
        builder.Ignore(s => s.AccessEndsAtUtc);

        // One subscription per tenant; platform table (not tenant-scoped, no RLS).
        builder.HasIndex(s => s.TenantId).IsUnique();
        builder.HasOne<Tenant>().WithOne().HasForeignKey<TenantSubscription>(s => s.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PlatformAuditEntryConfiguration : IEntityTypeConfiguration<PlatformAuditEntry>
{
    public void Configure(EntityTypeBuilder<PlatformAuditEntry> builder)
    {
        builder.ToTable("platform_audit_log");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.ActorEmail).HasMaxLength(320).IsRequired();
        builder.Property(a => a.Action).HasMaxLength(PlatformAuditEntry.ActionMaxLength).IsRequired();
        builder.Property(a => a.TenantName).HasMaxLength(Tenant.NameMaxLength);
        builder.Property(a => a.TargetEmail).HasMaxLength(320);
        builder.Property(a => a.Detail).HasMaxLength(PlatformAuditEntry.DetailMaxLength);
        builder.HasIndex(a => a.CreatedAtUtc);
        builder.HasIndex(a => a.TenantId);
    }
}
