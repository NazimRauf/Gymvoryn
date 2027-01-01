using Gymvoryn.Backup;
using System.Reflection;
using System.Runtime.Versioning;
using BackupOwner = Gymvoryn.Backup.Owner;
using BackupSnapshot = Gymvoryn.Backup.Snapshot;

namespace Gymvoryn.Infrastructure.Identity;

/// <summary>Builds an installation-bound full PostgreSQL source from authenticated protected
/// deployment settings. Owns a short-lived service-profile PGPASSFILE until the caller disposes it.</summary>
public sealed class LocalInstallationBackupSource : IBackupSource, IDisposable
{
    private readonly IBackupSource _inner;
    private TemporaryPostgresPassFile? _passFile;

    private LocalInstallationBackupSource(IBackupSource inner, TemporaryPostgresPassFile passFile)
    {
        _inner = inner;
        _passFile = passFile;
    }

    public BackupSnapshot Description => _inner.Description;

    [SupportedOSPlatform("windows")]
    public static async Task<LocalInstallationBackupSource> CreateAsync(LocalDeploymentConfiguration configuration,
        string serviceProfileDirectory, BackupOwner owner, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(owner);
        if (!FullDatabaseContract.IsValidOwner(owner) || configuration.BackupDatabase is null ||
            configuration.BackupDirectory is null || configuration.PostgresToolsDirectory is null ||
            configuration.PostgresToolSha256 is null)
            throw new InvalidOperationException("Protected complete installation backup configuration is unavailable.");

        var passFile = ProtectedLocalDeploymentConfigurationProvider.CreateTemporaryBackupPassFile(
            configuration, serviceProfileDirectory);
        try
        {
            var database = new Npgsql.NpgsqlConnectionStringBuilder(configuration.BackupDatabase);
            var endpoint = new PgEndpoint(database.Database ?? string.Empty, database.Port, passFile.Path, Isolated: false);
            var tools = new PostgresTools(configuration.PostgresToolsDirectory,
                new Dictionary<string, string>(configuration.PostgresToolSha256, StringComparer.Ordinal),
                TimeSpan.FromHours(4));
            var extensions = await tools.ReadExtensions(endpoint, cancellationToken).ConfigureAwait(false);
            var schema = await new NpgsqlLocalDatabaseInspector(configuration.LocalSetup)
                .ReadSchemaVersionAsync(cancellationToken).ConfigureAwait(false);
            var app = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "0.0.0";
            var source = new FullInstallationDump(tools, endpoint, owner, app, schema, extensions);
            return new LocalInstallationBackupSource(source, passFile);
        }
        catch
        {
            passFile.Dispose();
            throw;
        }
    }

    public Task WriteTo(Stream destination, CancellationToken token)
    {
        if (_passFile is null) throw new ObjectDisposedException(nameof(LocalInstallationBackupSource));
        return _inner.WriteTo(destination, token);
    }

    public void Dispose() => Interlocked.Exchange(ref _passFile, null)?.Dispose();
}
