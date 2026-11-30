using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Laundry.Infrastructure.Maintenance;

public sealed class BackupOptions
{
    public bool Enabled { get; set; } = true;
    /// <summary>Folder where dump files are written. Should be on a different disk / synced off-site in production.</summary>
    public string Directory { get; set; } = "backups";
    public string PgDumpPath { get; set; } = "pg_dump";
    /// <summary>Local (WAT) hour of day for the automatic daily backup.</summary>
    public int DailyAtHour { get; set; } = 2;
    public int KeepLast { get; set; } = 14;
}

public sealed record BackupFileInfo(string FileName, long SizeBytes, DateTimeOffset CreatedAtUtc);

/// <summary>Creates PostgreSQL backups with pg_dump (custom format, restorable with pg_restore).</summary>
public sealed class DatabaseBackupService(IConfiguration configuration, BackupOptions options, ILogger<DatabaseBackupService> logger)
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public string BackupDirectory => Path.GetFullPath(options.Directory);

    public IReadOnlyList<BackupFileInfo> List()
    {
        if (!System.IO.Directory.Exists(BackupDirectory)) return [];
        return new DirectoryInfo(BackupDirectory).GetFiles("laundry-*.dump")
            .OrderByDescending(f => f.CreationTimeUtc)
            .Select(f => new BackupFileInfo(f.Name, f.Length, new DateTimeOffset(f.CreationTimeUtc, TimeSpan.Zero)))
            .ToList();
    }

    public async Task<BackupFileInfo> RunAsync(CancellationToken ct)
    {
        if (!await Gate.WaitAsync(0, ct))
            throw new InvalidOperationException("A backup is already running.");
        try
        {
            var cs = new NpgsqlConnectionStringBuilder(
                DependencyInjection.NormalizeConnectionString(configuration.GetConnectionString("LaundryDb") ?? ""));
            System.IO.Directory.CreateDirectory(BackupDirectory);
            var file = Path.Combine(BackupDirectory, $"laundry-{DateTime.UtcNow:yyyyMMdd-HHmmss}.dump");

            var psi = new ProcessStartInfo(options.PgDumpPath)
            {
                RedirectStandardError = true,
                UseShellExecute = false
            };
            foreach (var arg in new[] { "-Fc", "-h", cs.Host ?? "localhost", "-p", cs.Port.ToString(), "-U", cs.Username ?? "postgres", "-d", cs.Database ?? "", "-f", file })
                psi.ArgumentList.Add(arg);
            if (!string.IsNullOrEmpty(cs.Password))
                psi.Environment["PGPASSWORD"] = cs.Password;
            psi.Environment["PGSSLMODE"] = cs.SslMode switch
            {
                SslMode.Require or SslMode.VerifyCA or SslMode.VerifyFull => "require",
                SslMode.Disable => "disable",
                _ => "prefer"
            };

            using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start pg_dump.");
            var stderr = await process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            if (process.ExitCode != 0)
            {
                if (File.Exists(file)) File.Delete(file);
                logger.LogError("pg_dump failed: {Error}", stderr.Trim());
                throw new InvalidOperationException("Backup failed. See the server log for details.");
            }

            Prune();
            var info = new FileInfo(file);
            logger.LogInformation("Database backup written to {File} ({Size} bytes).", file, info.Length);
            return new BackupFileInfo(info.Name, info.Length, DateTimeOffset.UtcNow);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new InvalidOperationException($"pg_dump was not found at '{options.PgDumpPath}'. Set Backups:PgDumpPath in configuration.");
        }
        finally
        {
            Gate.Release();
        }
    }

    private void Prune()
    {
        foreach (var old in List().Skip(Math.Max(1, options.KeepLast)))
            File.Delete(Path.Combine(BackupDirectory, old.FileName));
    }
}

/// <summary>Runs the backup once a day at the configured hour (WAT).</summary>
public sealed class DailyBackupJob(DatabaseBackupService backups, BackupOptions options, ILogger<DailyBackupJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            var nowWat = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(1));
            var next = new DateTimeOffset(nowWat.Date.AddHours(options.DailyAtHour), nowWat.Offset);
            if (next <= nowWat) next = next.AddDays(1);
            await Task.Delay(next - nowWat, stoppingToken);

            try { await backups.RunAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "Scheduled backup failed."); }
        }
    }
}
