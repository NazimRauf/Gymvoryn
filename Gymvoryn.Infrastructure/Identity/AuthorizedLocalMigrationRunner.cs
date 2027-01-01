using Npgsql;

namespace Gymvoryn.Infrastructure.Identity;

/// <summary>Explicit opt-in migration gate. It never starts an API host and never accepts the
/// runtime role as a migration credential. The caller supplies the real LocalDbContext migrator.</summary>
public static class AuthorizedLocalMigrationRunner
{
    public static async Task RunAsync(string? migrationConnection, bool ownerAuthorized, bool explicitConfirmation,
        Func<string, CancellationToken, Task> migrate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(migrate);
        if (!ownerAuthorized || !explicitConfirmation)
            throw new InvalidOperationException("Local migration requires both owner authorization and explicit confirmation.");
        if (string.IsNullOrWhiteSpace(migrationConnection))
            throw new InvalidOperationException("Protected LocalSetup migration credentials are required.");
        var settings = new NpgsqlConnectionStringBuilder(migrationConnection);
        if (settings.Username != "gym_local_setup")
            throw new InvalidOperationException("Local migrations require the separate gym_local_setup credential; runtime gym_local is refused.");
        if (settings.NoResetOnClose || settings.Multiplexing || settings.IncludeErrorDetail || settings.LogParameters)
            throw new InvalidOperationException("Unsafe migration connection options are rejected.");
        if ((settings.Host is not ("localhost" or "127.0.0.1" or "::1") && settings.SslMode != SslMode.VerifyFull))
            throw new InvalidOperationException("Remote migration connections require verified TLS.");
        await migrate(migrationConnection, cancellationToken).ConfigureAwait(false);
    }
}
