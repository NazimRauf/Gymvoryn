
using Gymvoryn.Infrastructure.Persistence;
using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Backup;
using Gymvoryn.Application.Updates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting.WindowsServices;
using System.Net;
using System.Security;
using System.Runtime.InteropServices;

namespace Gymvoryn.Local.API
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            if (args.Any(arg => arg.StartsWith("--provision-local-service-identity", StringComparison.Ordinal)))
            {
                if (!args.SequenceEqual(new[] { "--provision-local-service-identity", "--authorize-service-identity",
                        "--confirm-service-identity" }, StringComparer.Ordinal))
                    throw new InvalidOperationException("Service identity provisioning requires the exact explicit authorization flags; no passwords are accepted as arguments.");
                if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Service identity provisioning requires Windows.");
                var provisioned = LocalServiceIdentityProvisioner.Provision();
                Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
                {
                    status = "provisioned_disabled",
                    account = provisioned.AccountName,
                    apiService = provisioned.LocalApiAccount,
                    deviceWorker = provisioned.DeviceWorkerAccount,
                    servicesRemainStoppedAndDisabled = provisioned.BothStoppedAndDisabled,
                    leastPrivilegeValidated = provisioned.LeastPrivilegeValidated,
                    dpapiProfileInitialized = provisioned.ProfileProtectionReady,
                    protectedKeyRingPath = provisioned.ProtectedKeyRingPath
                }));
                return;
            }
            if (args.Any(arg => arg.StartsWith("--provision-local-deployment", StringComparison.Ordinal)))
            {
                if (!args.SequenceEqual(new[] { "--provision-local-deployment", "--authorize-local-deployment",
                        "--confirm-local-deployment" }, StringComparer.Ordinal))
                    throw new InvalidOperationException("Local deployment provisioning requires the exact authorization flags; database credentials are read only through hidden console input.");
                if (!OperatingSystem.IsWindows() || Console.IsInputRedirected || Console.IsOutputRedirected)
                    throw new InvalidOperationException("Protected local deployment provisioning requires an interactive Windows console.");
                using var runtimeInput = ReadHiddenSecret("Runtime database connection string (gym_local): ");
                using var migrationInput = ReadHiddenSecret("Migration database connection string (gym_local_setup): ");
                using var backupInput = ReadHiddenSecret("Installation backup database connection string (gym_backup_reader, local PostgreSQL, SSL Mode=VerifyFull): ");
                using var activationCodeInput = ReadHiddenSecret("Authorized one-time Local API activation operator code (64 hex characters): ");
                Console.Write("Authorized Gymvoryn cloud HTTPS origin (for example https://api.example.test/): ");
                var activationCloudOrigin = Console.ReadLine()?.Trim() ?? string.Empty;
                Console.Write("TLS certificate SHA-256 fingerprint: ");
                var fingerprint = Console.ReadLine()?.Trim() ?? string.Empty;
                Console.Write("Existing local encrypted backup directory: ");
                var backupDirectory = Console.ReadLine()?.Trim() ?? string.Empty;
                Console.Write("Existing approved PostgreSQL utility directory: ");
                var postgresToolsDirectory = Console.ReadLine()?.Trim() ?? string.Empty;
                Console.Write("SHA-256 for pg_dump.exe: ");
                var pgDumpSha256 = Console.ReadLine()?.Trim() ?? string.Empty;
                Console.Write("SHA-256 for pg_restore.exe: ");
                var pgRestoreSha256 = Console.ReadLine()?.Trim() ?? string.Empty;
                Console.Write("SHA-256 for psql.exe: ");
                var psqlSha256 = Console.ReadLine()?.Trim() ?? string.Empty;
                var runtime = RevealSecretForImmediateProtection(runtimeInput);
                var migration = RevealSecretForImmediateProtection(migrationInput);
                var backup = RevealSecretForImmediateProtection(backupInput);
                var activationCode = RevealSecretForImmediateProtection(activationCodeInput);
                try
                {
                    var provisioned = await LocalServiceIdentityProvisioner.ProvisionProtectedConfigurationAsync(
                        new LocalDeploymentConfiguration(1, runtime, migration, fingerprint, activationCode, activationCloudOrigin,
                            backup, backupDirectory, postgresToolsDirectory,
                            new Dictionary<string, string>(StringComparer.Ordinal)
                            {
                                ["pg_dump"] = pgDumpSha256,
                                ["pg_restore"] = pgRestoreSha256,
                                ["psql"] = psqlSha256
                            }));
                    Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
                    {
                        status = "protected_configuration_verified",
                        account = provisioned.AccountName,
                        configurationPath = provisioned.ConfigurationPath,
                        keyRingPath = provisioned.ProtectedKeyRingPath,
                        tlsVerified = provisioned.TrustedTlsVerified,
                        databaseRolesConnected = provisioned.DatabaseRolesConnected
                    }));
                }
                catch
                {
                    Console.Error.WriteLine("Protected deployment configuration was not published. Check the separate database roles, connection options, current trusted TLS certificate, revocation status and service-profile readiness.");
                    Environment.ExitCode = 1;
                }
                return;
            }
            if (args.Contains("--migrate-local", StringComparer.Ordinal))
            {
                if (!args.Contains("--authorize-local-migration", StringComparer.Ordinal) ||
                    !args.Contains("--confirm-local-migration", StringComparer.Ordinal) ||
                    args.Any(arg => arg is not ("--migrate-local" or "--authorize-local-migration" or "--confirm-local-migration")))
                    throw new InvalidOperationException("Local migration requires --migrate-local, --authorize-local-migration and --confirm-local-migration; no API host will start.");
                if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Authorized local migration requires the protected Windows service profile.");
                await RunAuthorizedLocalMigration();
                return;
            }
            var builder = WebApplication.CreateBuilder(args);
            builder.Host.UseWindowsService(options => options.ServiceName = "Gymvoryn Local API");

            string? localDatabase = builder.Configuration.GetConnectionString("LocalDatabase");
            System.Security.Cryptography.X509Certificates.X509Certificate2? serviceTlsCertificate = null;
            LocalDeploymentConfiguration? protectedDeployment = null;
            WindowsServiceProfilePaths? serviceProfilePaths = null;
            Microsoft.AspNetCore.DataProtection.IDataProtectionProvider? localDataProtection = null;
            if (WindowsServiceHelpers.IsWindowsService())
            {
                if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
                LocalServiceIdentityProvisioner.ValidateCurrentSharedServiceIdentity();
                var profilePaths = LocalServiceIdentityProvisioner.GetCurrentServiceProfilePaths();
                serviceProfilePaths = profilePaths;
                var protectedPath = builder.Configuration["Deployment:ProtectedConfigurationPath"] ?? profilePaths.ProtectedConfigurationPath;
                var keyRingPath = builder.Configuration["Deployment:DataProtectionKeyRingPath"] ?? profilePaths.DataProtectionKeyRingPath;
                if (string.IsNullOrWhiteSpace(protectedPath) || !Path.IsPathFullyQualified(protectedPath) ||
                    string.IsNullOrWhiteSpace(keyRingPath) || !Path.IsPathFullyQualified(keyRingPath) || !Directory.Exists(keyRingPath))
                    throw new InvalidOperationException("Installed service requires pre-provisioned protected deployment configuration and Data Protection key-ring paths.");
                // The service identity's CurrentUser DPAPI scope protects the existing key ring.
                // No key, certificate, directory, ACL, database or service is created here.
                var dataProtection = DataProtectionProvider.Create(new DirectoryInfo(keyRingPath),
                    options =>
                    {
                        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
                        options.ProtectKeysWithDpapi();
                    });
                localDataProtection = dataProtection;
                var protector = dataProtection.CreateProtector("Gymvoryn.LocalDeploymentConfiguration.v1");
                var deployment = ProtectedLocalDeploymentConfigurationProvider.Load(protectedPath, protector);
                protectedDeployment = deployment;
                serviceTlsCertificate = ProtectedLocalDeploymentConfigurationProvider.OpenInstalledTlsCertificate(deployment);
                int port;
                try
                {
                    port = ProtectedLocalDeploymentConfigurationProvider.ValidateInstalledEndpointProfile(
                        builder.Configuration.GetSection("Kestrel:Endpoints").GetChildren().Any(),
                        builder.Configuration["urls"], builder.Configuration["Deployment:HttpsPort"]);
                }
                catch { serviceTlsCertificate.Dispose(); throw; }
                builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, port,
                    listen => listen.UseHttps(serviceTlsCertificate)));
                localDatabase = deployment.LocalDatabase;
                builder.Configuration["ConnectionStrings:LocalDatabase"] = deployment.LocalDatabase;
                builder.Configuration["ConnectionStrings:LocalSetup"] = deployment.LocalSetup;
                builder.Configuration["Activation:OperatorCode"] = deployment.ActivationOperatorCode;
                builder.Configuration["Activation:CloudOrigin"] = deployment.ActivationCloudOrigin;
                builder.Services.AddDataProtection().SetApplicationName("Gymvoryn.Local")
                    .PersistKeysToFileSystem(new DirectoryInfo(keyRingPath)).ProtectKeysWithDpapi();
            }
            else if (string.IsNullOrWhiteSpace(localDatabase))
            {
                throw new InvalidOperationException("Development/local API requires an explicit LocalDatabase connection string.");
            }

            Gymvoryn.Sync.BackgroundSync.AddLocalSync(builder.Services,builder.Configuration);
            builder.Services.AddLocalStore(localDatabase);

            if (protectedDeployment is { BackupDatabase: not null } backupDeployment &&
                serviceProfilePaths is not null && localDataProtection is not null)
            {
                var serviceProfileRoot = Path.GetDirectoryName(serviceProfilePaths.ProtectedConfigurationPath)
                    ?? throw new InvalidOperationException("Service-profile backup root is unavailable.");
                var keyPath = Path.Combine(serviceProfileRoot, "installation-backup-recovery.gvk");
                var keyProtector = localDataProtection.CreateProtector("Gymvoryn.InstallationBackupRecoveryKeys.v1");
                using (ProtectedLocalBackupRecoveryKeys.Open(keyPath, keyProtector)) { }
                builder.Services.AddSingleton<ProtectedLocalBackupRecoveryKeys>(_ =>
                    ProtectedLocalBackupRecoveryKeys.Open(keyPath, keyProtector));
                builder.Services.AddSingleton<IRecoveryKeys>(services =>
                    services.GetRequiredService<ProtectedLocalBackupRecoveryKeys>());
                builder.Services.AddSingleton<IVerifiedUpdateBackupGate>(services =>
                    new LocalInstallationUpdateBackupGate(
                        owner => new LocalStore(backupDeployment.BackupDirectory!, owner),
                        services.GetRequiredService<IRecoveryKeys>(),
                        async token =>
                        {
                            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
                            await LocalBackupRlsAccessProvisioner.EnsureFullReadCoverageAsync(
                                backupDeployment.LocalSetup, backupDeployment.BackupDatabase!, token).ConfigureAwait(false);
                            var currentInspector = new NpgsqlLocalDatabaseInspector(backupDeployment.LocalSetup);
                            var owner = await currentInspector.ReadBoundInstallationOwnerAsync(token).ConfigureAwait(false);
                            return await LocalInstallationBackupSource.CreateAsync(backupDeployment,
                                serviceProfileRoot, owner, token).ConfigureAwait(false);
                        }, TimeProvider.System));
            }

            builder.Services.AddGymIdentity(true, localDatabase,
                configuration: builder.Configuration);
            builder.Services.AddControllers();
            // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
            builder.Services.AddOpenApi();

            var app = builder.Build();
            if (serviceTlsCertificate is not null)
                app.Lifetime.ApplicationStopped.Register(serviceTlsCertificate.Dispose);


            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi();
            }

            app.UseHttpsRedirection();

            // The installed local portal is built into wwwroot. Development and
            // API-only deployments without a built portal continue to serve API routes only.
            if (File.Exists(Path.Combine(app.Environment.WebRootPath ?? "wwwroot", "index.html")))
            {
                app.UseDefaultFiles();
                app.UseStaticFiles();
            }

            app.UseGymIdentity(true);
            app.MapLocalActivation();
            Gymvoryn.Sync.LeaseStatusRoute.MapLicenseStatus(app);


            app.MapGet("/health/live", () => Results.Ok()).AllowAnonymous();
            app.MapGet("/health/ready", async (HttpContext http) =>
                await Registration.IsReadyAsync<LocalDbContext>(http.RequestServices, http.RequestAborted)
                    ? Results.Ok() : Results.StatusCode(StatusCodes.Status503ServiceUnavailable)).AllowAnonymous();
            app.MapControllers();

            await app.RunAsync();
        }

        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        private static async Task RunAuthorizedLocalMigration()
        {
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("Authorized local migration requires the protected Windows service profile.");
            LocalServiceIdentityProvisioner.ValidateCurrentSharedServiceIdentity();
            var profile = LocalServiceIdentityProvisioner.GetCurrentServiceProfilePaths();
            if (!Directory.Exists(profile.DataProtectionKeyRingPath))
                throw new InvalidOperationException("The service-profile Data Protection key ring is unavailable; no migration was applied.");

            var dataProtection = DataProtectionProvider.Create(new DirectoryInfo(profile.DataProtectionKeyRingPath),
                options => options.ProtectKeysWithDpapi());
            var protector = dataProtection.CreateProtector("Gymvoryn.LocalDeploymentConfiguration.v1");
            var deployment = ProtectedLocalDeploymentConfigurationProvider.Load(profile.ProtectedConfigurationPath, protector);
            using var certificate = ProtectedLocalDeploymentConfigurationProvider.OpenInstalledTlsCertificate(deployment);
            var inspector = new NpgsqlLocalDatabaseInspector(deployment.LocalSetup);
            var backupRoot = Path.GetDirectoryName(profile.ProtectedConfigurationPath)
                ?? throw new InvalidOperationException("Service-profile backup root is unavailable.");
            Owner? installationOwner = null;
            IBackupStorage? backupStorage = null;
            ProtectedLocalBackupRecoveryKeys? backupKeys = null;
            if ((await inspector.InspectAsync(CancellationToken.None).ConfigureAwait(false)).HasExistingState)
            {
                if (deployment.BackupDatabase is null)
                    throw new InvalidOperationException("An existing database requires protected full-backup configuration; no migration was applied.");
                await LocalBackupRlsAccessProvisioner.EnsureFullReadCoverageAsync(
                    deployment.LocalSetup, deployment.BackupDatabase, CancellationToken.None).ConfigureAwait(false);
                installationOwner = await inspector.ReadBoundInstallationOwnerAsync(CancellationToken.None).ConfigureAwait(false);
                backupStorage = new LocalStore(deployment.BackupDirectory!, installationOwner);
                backupKeys = ProtectedLocalBackupRecoveryKeys.Open(
                    Path.Combine(backupRoot, "installation-backup-recovery.gvk"),
                    dataProtection.CreateProtector("Gymvoryn.InstallationBackupRecoveryKeys.v1"));
            }
            using var disposeBackupKeys = backupKeys;
            var result = await AuthorizedLocalMigrationRunner.RunForInstallationAsync(deployment.LocalSetup,
                ownerAuthorized: true, explicitConfirmation: true, inspector: inspector, owner: installationOwner,
                fullBackupSource: backupStorage is null || backupKeys is null ? null :
                    async (owner, token) => await LocalInstallationBackupSource.CreateAsync(deployment, backupRoot, owner, token).ConfigureAwait(false),
                storage: backupStorage, recoveryKeys: backupKeys,
                migrate: async (connection, token) =>
                {
                    var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<LocalDbContext>();
                    StoreOptions.Configure(options, connection, local: true);
                    await using var db = new LocalDbContext(options.Options, new Gymvoryn.Application.Security.TenantGuard());
                    await db.Database.MigrateAsync(token).ConfigureAwait(false);
                }, cancellationToken: CancellationToken.None).ConfigureAwait(false);

            Console.WriteLine(result is null
                ? "Fresh empty database migrations completed. First-run activation and service readiness remain separate required steps."
                : "Existing installation database migrations completed after encrypted backup publication and verification. Service readiness remains a separate required step.");
        }

        private static SecureString ReadHiddenSecret(string prompt)
        {
            var secret = new SecureString();
            Console.Write(prompt);
            try
            {
                var count = 0;
                while (true)
                {
                    var key = Console.ReadKey(intercept: true);
                    if (key.Key == ConsoleKey.Enter) break;
                    if (key.Key == ConsoleKey.Escape) throw new OperationCanceledException("Local configuration entry cancelled.");
                    if (key.Key == ConsoleKey.Backspace)
                    {
                        if (count > 0) { secret.RemoveAt(secret.Length - 1); count--; }
                        continue;
                    }
                    if (char.IsControl(key.KeyChar)) continue;
                    if (++count > 4096) throw new InvalidOperationException("Database connection entry exceeded the supported size.");
                    secret.AppendChar(key.KeyChar);
                }
                if (secret.Length == 0) throw new InvalidOperationException("Database connection entry is required.");
                secret.MakeReadOnly();
                return secret;
            }
            catch { secret.Dispose(); throw; }
            finally { Console.WriteLine(); }
        }

        private static string RevealSecretForImmediateProtection(SecureString secret)
        {
            var pointer = Marshal.SecureStringToGlobalAllocUnicode(secret);
            try { return Marshal.PtrToStringUni(pointer, secret.Length) ?? string.Empty; }
            finally { Marshal.ZeroFreeGlobalAllocUnicode(pointer); }
        }
    }
}
