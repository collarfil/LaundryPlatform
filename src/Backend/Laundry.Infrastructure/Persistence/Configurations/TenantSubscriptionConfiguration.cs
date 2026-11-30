using Laundry.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Laundry.Infrastructure.Persistence.Configurations;

public sealed class TenantSubscriptionConfiguration : IEntityTypeConfiguration<TenantSubscription>
{
    public void Configure(EntityTypeBuilder<TenantSubscription> builder)
    {
        builder.ToTable("TenantSubscriptions");
        builder.HasKey(x => x.Id);

        builder.Ignore(x => x.DomainEvents);

        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.SubscriptionPlanId);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.IsLifetimeFree).IsRequired();
        builder.Property(x => x.CurrentPeriodStartUtc);
        builder.Property(x => x.CurrentPeriodEndUtc);
        builder.Property(x => x.LastPaymentReference).HasMaxLength(128);
        builder.Property(x => x.UpdatedAtUtc).IsRequired();

        builder.HasIndex(x => x.TenantId).IsUnique();
        builder.Property<uint>("Version").IsRowVersion(); // xmin concurrency: verify + webhook racing
    }
}