using System.Text.Json.Serialization;
using Laundry.Api.Endpoints;
using Laundry.Api.Reports;
using Laundry.Api.Security;
using Laundry.Application.Abstractions;
using Laundry.Application.Subscriptions;
using Laundry.Infrastructure;
using Laundry.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// Cloud hosts (Render, Railway, Koyeb...) tell the app which port to listen on via PORT.
if (Environment.GetEnvironmentVariable("PORT") is { Length: > 0 } port)
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

// The host terminates HTTPS and forwards plain HTTP; trust its X-Forwarded-* headers
// so HTTPS redirection and generated links work (and do not redirect forever).
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

builder.Services.AddOpenApi();

// Reject oversized requests early (the app never sends more than a few KB).
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 1 * 1024 * 1024);
builder.Services.AddLaundryRateLimiting(builder.Configuration);
builder.Services.AddHsts(o => { o.MaxAge = TimeSpan.FromDays(365); o.IncludeSubDomains = true; });
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<SubscriptionUseCases>();
builder.Services.AddScoped<ReportService>();

// ---- Authentication & authorization ----
var jwtOptions = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
builder.Services.AddSingleton(jwtOptions);
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentUser>());

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = jwtOptions.GetKey(),
            NameClaimType = AppClaims.Name,
            RoleClaimType = AppClaims.Role,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        o.Events = SecurityHardening.ValidateSecurityStamp();
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.SuperAdmin, p => p.RequireRole("SuperAdmin"))
    .AddPolicy(Policies.BusinessAdmin, p => p.RequireRole("BusinessAdmin").RequireClaim(AppClaims.TenantId))
    .AddPolicy(Policies.Staff, p => p.RequireRole("BusinessAdmin", "Attendant").RequireClaim(AppClaims.TenantId));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    await DatabaseSeeder.SeedAsync(
        services.GetRequiredService<LaundryDbContext>(),
        services.GetRequiredService<IPasswordHasher>(),
        app.Configuration);
}

app.UseForwardedHeaders();

// Domain rule violations become 400s with a readable message for the app.
app.UseExceptionHandler(handler => handler.Run(async context =>
{
    var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Errors");

    // Only messages raised by our own code (Laundry.*) are shown to users; framework/library errors stay in the log.
    static bool Ours(Exception e) => e.TargetSite?.DeclaringType?.Namespace?.StartsWith("Laundry", StringComparison.Ordinal) == true;

    var (status, message) = error switch
    {
        UnauthorizedAccessException e => (StatusCodes.Status403Forbidden, e.Message),
        DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Someone else updated this at the same moment. Please refresh and try again."),
        ArgumentException e when Ours(e) => (StatusCodes.Status400BadRequest, CleanArgumentMessage(e)),
        InvalidOperationException e when Ours(e) && !e.Message.StartsWith("Cross-tenant", StringComparison.Ordinal) => (StatusCodes.Status400BadRequest, e.Message),
        BadHttpRequestException e => (e.StatusCode, "The request was not valid."),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } =>
            (StatusCodes.Status409Conflict, "This record already exists."),
        _ => (StatusCodes.Status500InternalServerError, "Something went wrong. Please try again.")
    };

    if (status == StatusCodes.Status500InternalServerError)
        logger.LogError(error, "Unhandled error");
    else
        logger.LogWarning("Request rejected: {Message}", message);

    context.Response.StatusCode = status;
    await context.Response.WriteAsJsonAsync(new { message });
}));

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    // In development the Android emulator talks plain HTTP to 10.0.2.2, so HTTPS redirect is production-only.
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseSecurityHeaders();
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

// Where Paystack/Flutterwave send the owner's browser after paying (Subscriptions:PaymentCallbackUrl).
// Activation itself happens only after the server verifies the payment with the gateway.
app.MapGet("/payment-complete", () => Results.Content("""
    <!doctype html><html><head><meta name="viewport" content="width=device-width,initial-scale=1"><title>Clean Wash - Payment received</title>
    <style>body{font-family:system-ui,sans-serif;background:#F4F7FA;color:#173B57;display:flex;min-height:90vh;align-items:center;justify-content:center;margin:0}
    .card{background:#fff;border-radius:16px;padding:28px;max-width:420px;margin:16px;text-align:center;box-shadow:0 2px 12px #0001}
    h1{color:#18A999;font-size:22px}</style></head>
    <body><div class="card"><h1>Payment received</h1>
    <p>Close this page and return to the Clean Wash app.</p>
    <p>Your subscription is confirmed automatically once the payment provider verifies it.</p></div></body></html>
    """, "text/html")).AllowAnonymous();
app.MapAuthEndpoints();
app.MapSubscriptionEndpoints();
app.MapAdminEndpoints();
app.MapBusinessEndpoints();
app.MapCatalogEndpoints();
app.MapCustomerEndpoints();
app.MapInvoiceEndpoints();
app.MapExpenseEndpoints();
app.MapIncomeEndpoints();
app.MapReportEndpoints();

app.Run();

static string CleanArgumentMessage(ArgumentException e)
{
    var msg = e.Message;
    var idx = msg.IndexOf(" (Parameter", StringComparison.Ordinal);
    return idx > 0 ? msg[..idx] : msg;
}

public partial class Program;
