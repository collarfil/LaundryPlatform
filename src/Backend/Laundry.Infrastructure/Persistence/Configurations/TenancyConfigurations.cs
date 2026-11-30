using Laundry.Domain.Common;
using Laundry.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Laundry.Infrastructure.Persistence.Configurations;

public sealed class BusinessConfiguration : IEntityTypeConfiguration<Business>
{
    public void Configure(EntityTypeBuilder<Business> builder)
    {
        builder.ToTable("Businesses");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.OwnerName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Email).HasMaxLength(200).IsRequired();
        builder.Property(x => x.PhoneNumber).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Address).HasMaxLength(300);
        builder.Property(x => x.BranchName).HasMaxLength(120);
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.VatRatePercent).HasPrecision(5, 2);
        builder.Property(x => x.InvoicePrefix).HasMaxLength(10).IsRequired();
        builder.Property(x => x.MaxAttendantDiscountPercent).HasPrecision(5, 2).HasDefaultValue(10m);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.SuspensionReason).HasMaxLength(500);
        builder.Ignore(x => x.EffectiveVatRatePercent);
        builder.HasIndex(x => x.Email);
    }
}

public sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> builder)
    {
        builder.ToTable("Users");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Username).HasMaxLength(200).IsRequired();
        builder.Property(x => x.PhoneNumber).HasMaxLength(32);
        builder.Property(x => x.PasswordHash).HasMaxLength(512).IsRequired();
        builder.Property(x => x.Role).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.SecurityStamp).HasMaxLength(64).IsRequired();
        builder.Property(x => x.TotpSecret).HasMaxLength(64);
        builder.HasIndex(x => x.Username).IsUnique();
        builder.HasIndex(x => x.TenantId);
        // The database itself guarantees there can only ever be ONE platform owner (super admin).
        builder.HasIndex(x => x.Role).IsUnique().HasFilter("\"Role\" = 'SuperAdmin'").HasDatabaseName("IX_Users_SingleSuperAdmin");
        builder.HasOne<Business>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PromoCodeConfiguration : IEntityTypeConfiguration<PromoCode>
{
    public void Configure(EntityTypeBuilder<PromoCode> builder)
    {
        builder.ToTable("PromoCodes");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Code).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(200).IsRequired();
        builder.Property(x => x.DiscountType).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Value).HasPrecision(18, 2);
        builder.HasIndex(x => x.Code).IsUnique();
        builder.Property<uint>("Version").IsRowVersion(); // PostgreSQL xmin: blocks lost updates on redemption count
    }
}

public sealed class BlockedClientConfiguration : IEntityTypeConfiguration<BlockedClient>
{
    public void Configure(EntityTypeBuilder<BlockedClient> builder)
    {
        builder.ToTable("BlockedClients");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.DeviceId).HasMaxLength(64);
        builder.Property(x => x.IpAddress).HasMaxLength(64);
        builder.Property(x => x.Reason).HasMaxLength(300).IsRequired();
        builder.HasIndex(x => x.DeviceId);
        builder.HasIndex(x => x.IpAddress);
    }
}

public sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.ToTable("AuditEvents");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.UserName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Action).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Details).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.IpAddress).HasMaxLength(64);
        builder.Property(x => x.DeviceId).HasMaxLength(64);
        builder.HasIndex(x => x.AtUtc);
        builder.HasIndex(x => new { x.Action, x.AtUtc });
        builder.HasIndex(x => new { x.TenantId, x.AtUtc });
    }
}
