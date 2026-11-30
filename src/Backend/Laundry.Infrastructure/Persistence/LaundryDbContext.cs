using Laundry.Application.Abstractions;
using Laundry.Domain.Accounting;
using Laundry.Domain.Catalog;
using Laundry.Domain.Common;
using Laundry.Domain.Customers;
using Laundry.Domain.Expenses;
using Laundry.Domain.Invoices;
using Laundry.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Infrastructure.Persistence;

public sealed class LaundryDbContext : DbContext, IUnitOfWork
{
    private readonly ICurrentTenant? _currentTenant;

    public LaundryDbContext(DbContextOptions<LaundryDbContext> options, ICurrentTenant? currentTenant = null)
        : base(options)
    {
        _currentTenant = currentTenant;
    }

    /// <summary>
    /// Tenant of the signed-in user. When null (super admin, seeding, anonymous) tenant filters are off,
    /// so every tenant-scoped endpoint must require a signed-in business user.
    /// </summary>
    public Guid? CurrentTenantId => _currentTenant?.TenantId;

    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<GarmentItem> GarmentItems => Set<GarmentItem>();
    public DbSet<ServiceType> ServiceTypes => Set<ServiceType>();
    public DbSet<PriceListItem> PriceListItems => Set<PriceListItem>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<InvoicePayment> InvoicePayments => Set<InvoicePayment>();
    public DbSet<InvoiceStatusChange> InvoiceStatusChanges => Set<InvoiceStatusChange>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<Income> Incomes => Set<Income>();
    public DbSet<PromoCode> PromoCodes => Set<PromoCode>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<BlockedClient> BlockedClients => Set<BlockedClient>();
    public DbSet<SubscriptionPlan> SubscriptionPlans => Set<SubscriptionPlan>();
    public DbSet<TenantSubscription> TenantSubscriptions => Set<TenantSubscription>();
    public DbSet<SubscriptionPayment> SubscriptionPayments => Set<SubscriptionPayment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Ignore<DomainEvent>();
        foreach (var eventType in typeof(DomainEvent).Assembly
                     .GetTypes()
                     .Where(t => !t.IsAbstract && typeof(DomainEvent).IsAssignableFrom(t)))
        {
            modelBuilder.Ignore(eventType);
        }

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LaundryDbContext).Assembly);

        // Tenant isolation: a business user can only ever see its own rows.
        modelBuilder.Entity<Customer>().HasQueryFilter(e => CurrentTenantId == null || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<GarmentItem>().HasQueryFilter(e => CurrentTenantId == null || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<ServiceType>().HasQueryFilter(e => CurrentTenantId == null || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<PriceListItem>().HasQueryFilter(e => CurrentTenantId == null || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<Invoice>().HasQueryFilter(e => CurrentTenantId == null || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<InvoicePayment>().HasQueryFilter(e => CurrentTenantId == null || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<Expense>().HasQueryFilter(e => CurrentTenantId == null || e.TenantId == CurrentTenantId);
        modelBuilder.Entity<Income>().HasQueryFilter(e => CurrentTenantId == null || e.TenantId == CurrentTenantId);

        base.OnModelCreating(modelBuilder);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ApplyTenantRules();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges()
    {
        ApplyTenantRules();
        return base.SaveChanges();
    }

    private void ApplyTenantRules()
    {
        var tenantId = CurrentTenantId;
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State == EntityState.Added && entry.Entity.TenantId == Guid.Empty)
            {
                entry.Entity.TenantId = tenantId
                    ?? throw new InvalidOperationException($"Cannot save {entry.Entity.GetType().Name} without a tenant.");
            }

            if (tenantId is not null
                && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                && entry.Entity.TenantId != tenantId)
            {
                throw new InvalidOperationException("Cross-tenant write blocked.");
            }
        }
    }
}
