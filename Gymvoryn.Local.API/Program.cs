
using Gymvoryn.Infrastructure.Persistence;
using Gymvoryn.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Hosting.WindowsServices;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Gymvoryn.Application.Security;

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
            if (args.Contains("--migrate-local", StringComparer.Ordinal))
            {
                if (!args.Contains("--authorize-local-migration", StringComparer.Ordinal) ||
                    !args.Contains("--confirm-local-migration", StringComparer.Ordinal) ||
                    args.Any(arg => arg is not ("--migrate-local" or "--authorize-local-migration" or "--confirm-local-migration")))
                    throw new InvalidOperationException("Local migration requires --migrate-local, --authorize-local-migration and --confirm-local-migration; no API host will start.");
                await RunAuthorizedLocalMigration();
                return;
            }
            var builder = WebApplication.CreateBuilder(args);
            builder.Host.UseWindowsService(options => options.ServiceName = "Gymvoryn Local API");

            string? localDatabase = builder.Configuration.GetConnectionString("LocalDatabase");
            System.Security.Cryptography.X509Certificates.X509Certificate2? serviceTlsCertificate = null;
            if (WindowsServiceHelpers.IsWindowsService())
            {
                if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
                LocalServiceIdentityProvisioner.ValidateCurrentSharedServiceIdentity();
                var protectedPath = builder.Configuration["Deployment:ProtectedConfigurationPath"];
                var keyRingPath = builder.Configuration["Deployment:DataProtectionKeyRingPath"];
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
                var protector = dataProtection.CreateProtector("Gymvoryn.LocalDeploymentConfiguration.v1");
                var deployment = ProtectedLocalDeploymentConfigurationProvider.Load(protectedPath, protector);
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
                builder.Services.AddDataProtection().SetApplicationName("Gymvoryn.Local")
                    .PersistKeysToFileSystem(new DirectoryInfo(keyRingPath)).ProtectKeysWithDpapi();
            }
            else if (string.IsNullOrWhiteSpace(localDatabase))
            {
                throw new InvalidOperationException("Development/local API requires an explicit LocalDatabase connection string.");
            }

            Gymvoryn.Sync.BackgroundSync.AddLocalSync(builder.Services,builder.Configuration);
            builder.Services.AddLocalStore(localDatabase);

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

        private static async Task RunAuthorizedLocalMigration()
        {
            var builder = WebApplication.CreateBuilder(Array.Empty<string>());
            var protectedPath = builder.Configuration["Deployment:ProtectedConfigurationPath"];
            var keyRingPath = builder.Configuration["Deployment:DataProtectionKeyRingPath"];
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
            if (string.IsNullOrWhiteSpace(protectedPath) ||
                !Path.IsPathFullyQualified(protectedPath) || string.IsNullOrWhiteSpace(keyRingPath) ||
                !Path.IsPathFullyQualified(keyRingPath) || !Directory.Exists(keyRingPath))
                throw new InvalidOperationException("Authorized migration requires pre-provisioned Windows DPAPI key-ring and protected configuration paths.");
            var provider = DataProtectionProvider.Create(new DirectoryInfo(keyRingPath), options =>
            {
                if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
                options.ProtectKeysWithDpapi();
            });
            var config = ProtectedLocalDeploymentConfigurationProvider.Load(protectedPath,
                provider.CreateProtector("Gymvoryn.LocalDeploymentConfiguration.v1"));
            await AuthorizedLocalMigrationRunner.RunAsync(config.LocalSetup, ownerAuthorized: true,
                explicitConfirmation: true, async (connection, cancellationToken) =>
                {
                    var options = new DbContextOptionsBuilder<LocalDbContext>();
                    StoreOptions.Configure(options, connection, local: true);
                    await using var db = new LocalDbContext(options.Options, new TenantGuard());
                    await db.Database.MigrateAsync(cancellationToken);
                });
        }
    }
}
