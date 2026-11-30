using Laundry.Application.Abstractions;
using Laundry.Infrastructure.Documents;
using Laundry.Infrastructure.Maintenance;
using Laundry.Infrastructure.Payments;
using Laundry.Infrastructure.Persistence;
using Laundry.Infrastructure.Persistence.Repositories;
using Laundry.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Laundry.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("LaundryDb");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Connection string 'LaundryDb' is missing.");

        connectionString = NormalizeConnectionString(connectionString);
        services.AddDbContext<LaundryDbContext>(options => options.UseNpgsql(connectionString));

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<LaundryDbContext>());
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ISubscriptionRepository, SubscriptionRepository>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<InvoicePdfGenerator>();

        // Payment gateways (previously never registered, so every checkout failed).
        var gatewayOptions = configuration.GetSection("PaymentGateways").Get<PaymentGatewayOptions>()
                             ?? new PaymentGatewayOptions();
        services.AddSingleton(gatewayOptions);
        services.AddHttpClient<PaystackPaymentGateway>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient<FlutterwavePaymentGateway>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddScoped<IPaymentGateway>(sp => sp.GetRequiredService<PaystackPaymentGateway>());
        services.AddScoped<IPaymentGateway>(sp => sp.GetRequiredService<FlutterwavePaymentGateway>());

        // Phase 4 maintenance jobs.
        services.AddSingleton(configuration.GetSection("Backups").Get<BackupOptions>() ?? new BackupOptions());
        services.AddSingleton<DatabaseBackupService>();
        services.AddHostedService<DailyBackupJob>();
        services.AddSingleton<SubscriptionExpiryService>();
        services.AddHostedService(sp => sp.GetRequiredService<SubscriptionExpiryService>());

        return services;
    }

    /// <summary>
    /// Hosted Postgres providers (Neon, Render, Supabase, Railway) give a URL like
    /// postgres://user:pass@host:5432/db?sslmode=require. Npgsql needs key=value pairs, so convert it.
    /// </summary>
    public static string NormalizeConnectionString(string value)
    {
        if (!value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
            return value;

        var uri = new Uri(value);
        var userInfo = Uri.UnescapeDataString(uri.UserInfo).Split(':', 2);
        var builder = new Npgsql.NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = userInfo[0],
            Password = userInfo.Length > 1 ? userInfo[1] : null,
            SslMode = Npgsql.SslMode.Require
        };

        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            if (kv[0].Equals("sslmode", StringComparison.OrdinalIgnoreCase) && kv.Length == 2
                && Enum.TryParse<Npgsql.SslMode>(kv[1].Replace("-", ""), true, out var mode))
                builder.SslMode = mode;
        }

        return builder.ConnectionString;
    }
}
