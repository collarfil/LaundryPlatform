using Laundry.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Laundry.Infrastructure.Persistence.Configurations;

public sealed class SubscriptionPaymentConfiguration : IEntityTypeConfiguration<SubscriptionPayment>
{
    public void Configure(EntityTypeBuilder<SubscriptionPayment> builder)
    {
        builder.ToTable("SubscriptionPayments");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.SubscriptionPlanId).IsRequired();
        builder.Property(x => x.Provider).HasMaxLength(32).IsRequired();
        builder.Property(x => x.PaymentReference).HasMaxLength(128).IsRequired();
        builder.Property(x => x.ProviderTransactionId).HasMaxLength(128);
        builder.Property(x => x.IsVerifiedAndPaid).IsRequired();
        builder.Property(x => x.FailureReason).HasMaxLength(500);
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.VerifiedAtUtc);
        builder.Property(x => x.PromoCode).HasMaxLength(30);
        builder.Property(x => x.DiscountAmount).HasPrecision(18, 2);

        builder.OwnsOne(x => x.ExpectedAmount, money =>
        {
            money.Property(m => m.Amount)
                .HasColumnName("ExpectedAmount")
                .HasPrecision(18, 2)
                .IsRequired();

            money.Property(m => m.Currency)
                .HasColumnName("ExpectedCurrency")
                .HasMaxLength(8)
                .IsRequired();
        });

        builder.OwnsOne(x => x.VerifiedAmount, money =>
        {
            money.Property(m => m.Amount)
                .HasColumnName("VerifiedAmount")
                .HasPrecision(18, 2);

            money.Property(m => m.Currency)
                .HasColumnName("VerifiedCurrency")
                .HasMaxLength(8);
        });

        builder.HasIndex(x => x.PaymentReference).IsUnique();
        builder.HasIndex(x => x.TenantId);
        builder.Property<uint>("Version").IsRowVersion(); // xmin concurrency: verify + webhook racing
    }
}