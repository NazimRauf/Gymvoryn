using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading.RateLimiting;
using Gymvoryn.Application.Interfaces;
using Gymvoryn.Application.Security;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record Realm(bool Platform);

internal sealed class SessionHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, IdentityService service)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return AuthenticateResult.NoResult();
        try
        {
            var platform = Context.GetEndpoint()?.Metadata.GetMetadata<Realm>()?.Platform == true;
            var user = await service.Authenticate(header[7..], platform, Context.RequestAborted);
            var identity = new ClaimsIdentity(Scheme.Name);
            identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, user.UserId.ToString()));
            foreach (var permission in user.Permissions) identity.AddClaim(new Claim("permission", permission));
            return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
        }
        catch (AuthDenied) { return AuthenticateResult.Fail("Invalid session."); }
    }
}

public static class IdentityHosting
{
    public static IServiceCollection AddGymIdentity(this IServiceCollection services,
        bool local, string? connection, string? consoleConnection = null,
        string? reportWorkerConnection = null, IConfiguration? configuration = null)
    {
        services.AddSingleton(new StoreSettings(local, connection, local ? null : consoleConnection,
            local ? null : reportWorkerConnection));
        var dataProtection = services.AddDataProtection().SetApplicationName(local ? "Gymvoryn.Local" : "Gymvoryn.Cloud");
        var reportWorker = ReportWorkerRuntime.Configure(services, local, reportWorkerConnection, configuration, dataProtection);
        var updateStore = UpdateLifecycleRuntime.Configure(services, local, configuration, dataProtection);
        var updateWorker = UpdateLifecycleRuntime.ConfigureWorker(services, local, configuration, updateStore);
        services.AddSingleton(reportWorker);
        services.AddSingleton(updateStore);
        services.AddSingleton(updateWorker);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<BackupRegistry>();
        if(!local)
        {
            services.AddHostedService<BackupWorker>();
            if (reportWorker.Enabled) services.AddHostedService<ScheduledReportWorker>();
        }
        if (!local) services.AddSingleton<ILicenseKey,CertificateKey>();
        services.AddSingleton<Credentials>();
        services.AddScoped<IdentityStore>();
        services.AddScoped<IdentityService>();
        services.AddScoped<RequestIdentity>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<RequestIdentity>());
        services.AddScoped<IUserContext>(sp => sp.GetRequiredService<RequestIdentity>());
        services.AddScoped<IAuditContext>(sp => sp.GetRequiredService<RequestIdentity>());
        services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<RequestIdentity>().Principal
            ?? throw new Application.Exceptions.ForbiddenException());
        services.AddAuthentication("Session").AddScheme<AuthenticationSchemeOptions, SessionHandler>("Session", _ => { });
        if (!local) services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, MachineHandler>("Installation", _ => { });
        services.AddAuthorization(options =>
        {
            if (!local)
                foreach (var scope in new[] { "snapshot", "health", "sync", "license", "members" })
                    options.AddPolicy("installation." + scope, p => p.AddAuthenticationSchemes("Installation")
                        .RequireAuthenticatedUser().RequireClaim("scope", scope));
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            foreach (var permission in AccessRules.Permissions)
                options.AddPolicy(permission, p => p.RequireAuthenticatedUser().RequireClaim("permission", permission));
        });
        services.AddCors(options => options.AddDefaultPolicy(policy => policy.SetIsOriginAllowed(_ => false)));
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = 429;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                RateLimitPartition.GetFixedWindowLimiter(http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = 180, Window = TimeSpan.FromMinutes(1) }));
            options.AddPolicy("credentials", http =>
                RateLimitPartition.GetFixedWindowLimiter(http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = 25, Window = TimeSpan.FromMinutes(1) }));
        });
        return services;
    }

    public static void UseGymIdentity(this WebApplication app, bool local)
    {
        app.UseRouting();
        app.Use(async (http, next) =>
        {
            var identity = http.RequestServices.GetRequiredService<RequestIdentity>();
            http.TraceIdentifier = identity.OperationId.ToString("N");
            http.Response.Headers["X-Correlation-ID"] = http.TraceIdentifier;
            http.Response.Headers.CacheControl = "no-store";
            try
            {
                if (!http.Request.IsHttps && !http.Request.Path.StartsWithSegments("/health"))
                {
                    await Problem(http, 400);
                    return;
                }
                var limit = http.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                var maxBody=http.GetEndpoint()?.Metadata.GetMetadata<FileLimit>()==null?16384:352000;
                if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = maxBody;
                if (http.Request.ContentLength > maxBody) throw new InvalidInput();
                await next();
                if (!http.Response.HasStarted && http.Response.StatusCode >= 400)
                {
                    if (http.Response.StatusCode == 403 && identity.Principal != null)
                        await http.RequestServices.GetRequiredService<IdentityService>().Denied(http.RequestAborted);
                    if (http.Response.StatusCode == 401 && identity.Principal == null)
                        app.Logger.LogWarning("Unauthenticated request rejected. Correlation {Id}", http.TraceIdentifier);
                    await Problem(http, http.Response.StatusCode);
                }
            }
            catch (Exception ex) when (!http.Response.HasStarted)
            {
                if (ex is InstallationError activation)
                {
                    await Results.Problem(statusCode: 403, title: "Installation rejected",
                        extensions: new Dictionary<string, object?> { ["reason"] = activation.Reason }).ExecuteAsync(http);
                    return;
                }
                var status = ex switch
                {
                    Gymvoryn.Billing.BillingRule or Domain.Common.BusinessRuleException or InvalidInput or BadHttpRequestException or System.Text.Json.JsonException => 400,
                    MissingGym => 404,
                    AuthDenied => 401,
                    Gymvoryn.Licensing.LicenseDenied or AccessDenied or Application.Exceptions.ForbiddenException or Application.Exceptions.MissingTenantException => 403,
                    PostgresException { SqlState: "23505" } or PeriodClosed or DbUpdateConcurrencyException or DbUpdateException { InnerException: PostgresException { SqlState: "23505" } } => 409,
                    NpgsqlException or DbUpdateException => 503,
                    _ => 500
                };
                await Problem(http, status);
            }
        });
        app.UseCors();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        MapRealm(app, false, local);
        if (!local) { MapRealm(app, true, false); app.MapBilling(); app.MapLicenses(); app.MapMemberApi(); app.MapMemberTransfer(); app.MapProofs(); }
    }

    private static Task Problem(HttpContext http, int status) =>
        Results.Problem(statusCode: status, title: status == 401 ? "Authentication failed" : "Request rejected",
            extensions: new Dictionary<string, object?> { ["correlationId"] = http.TraceIdentifier }).ExecuteAsync(http);

    private static void MapRealm(WebApplication app, bool platform, bool local)
    {
        var root = app.MapGroup(platform ? "/api/v1/platform" : "/api/v1").WithMetadata(new Realm(platform));
        var auth = root.MapGroup("/auth");
        auth.MapPost("/login", (Login body, IdentityService service, CancellationToken ct) =>
            service.LoginAsync(platform, body, ct)).AllowAnonymous().RequireRateLimiting("credentials");
        auth.MapGet("/me", (RequestIdentity current) => current.Principal!);
        auth.MapGet("/history", (IdentityService service, CancellationToken ct) => service.History(ct));
        auth.MapGet("/permissions", (RequestIdentity current) => current.Principal!.Permissions);
        auth.MapPost("/logout", async (IdentityService service, CancellationToken ct) =>
        {
            await service.End(false, ct);
            return Results.NoContent();
        });
        auth.MapPost("/refresh", (IdentityService service, CancellationToken ct) => service.End(true, ct));
        auth.MapPost("/change-password", (ChangePassword body, IdentityService service, CancellationToken ct) =>
            service.Change(body, ct)).RequireRateLimiting("credentials");

        if (!platform)
            root.MapGet("/branches/{id:guid}", async (Guid id, RequestIdentity current,
                IServiceProvider services, CancellationToken ct) =>
            {
                if (!current.Principal!.Branches.Contains(id)) return Results.Forbid();
                GymContext db = local ? services.GetRequiredService<LocalDbContext>() : services.GetRequiredService<CloudDbContext>();
                IResult result = Results.NotFound();
                await db.ExecuteAsync(async token =>
                {
                    var branch = await db.Branches.Where(x => x.Id == id && x.Status == Domain.Organizations.BranchStatus.Active)
                        .Select(x => new { x.Id, x.Name, x.Code }).SingleOrDefaultAsync(token);
                    if (branch != null) result = Results.Ok(branch);
                }, ct);
                return result;
            }).RequireAuthorization("branches.view");

        if (local) return;
        if (platform)
        {
            root.MapMachines();
            PlatformOperationalAnalytics.Map(root);
            AppearanceApi.MapPlatform(app);
        }
        else AppearanceApi.Map(app);
        if (platform)
            root.MapPost("/tenants", (GymRegistration input, IdentityService service, CancellationToken ct) =>
                service.Onboard(input, ct)).RequireAuthorization("tenants.create");
        if (platform)
        {
            root.MapGet("/tenants", (string? search, int? status, int? page, IdentityService s, CancellationToken ct) =>
                s.Directory(search, status, page, ct)).RequireAuthorization("tenants.view");
            root.MapGet("/tenants/statistics", (IdentityService s, CancellationToken ct) =>
                s.Statistics(ct)).RequireAuthorization("tenants.view");
            root.MapPost("/tenants/{tenant:guid}/status", (Guid tenant, Transition input, IdentityService s, CancellationToken ct) =>
                s.UpdateGym(tenant, null, input, ct)).RequireAuthorization("tenants.configure");
        }
        var gyms = root.MapGroup(platform ? "/tenants/{tenant:guid}" : "/gym");
        static Guid? Target(HttpContext context) =>
            context.Request.RouteValues.TryGetValue("tenant", out var value) ? Guid.Parse(value!.ToString()!) : null;
        gyms.MapGet("", (HttpContext c, IdentityService s, CancellationToken ct) =>
            s.Profile(Target(c), ct)).RequireAuthorization(platform ? "tenants.view" : "settings.view");
        gyms.MapPost("/profile", (HttpContext c, EditGym input, IdentityService s, CancellationToken ct) =>
            s.UpdateGym(Target(c), input, null, ct)).RequireAuthorization(platform ? "tenants.update" : "settings.configure");
        gyms.MapGet("/branches", (HttpContext c, IdentityService s, CancellationToken ct) =>
            s.Sites(Target(c), ct)).RequireAuthorization(platform ? "tenants.view" : "branches.view");
        gyms.MapPost("/branches", (HttpContext c, EditSite input, IdentityService s, CancellationToken ct) =>
            s.UpdateSite(Target(c), null, input, null, ct)).RequireAuthorization(platform ? "tenants.configure" : "branches.create");
        gyms.MapPost("/branches/{site:guid}", (HttpContext c, Guid site, EditSite input, IdentityService s, CancellationToken ct) =>
            s.UpdateSite(Target(c), site, input, null, ct)).RequireAuthorization(platform ? "tenants.configure" : "branches.update");
        gyms.MapPost("/branches/{site:guid}/status", (HttpContext c, Guid site, Transition input, IdentityService s, CancellationToken ct) =>
            s.UpdateSite(Target(c), site, null, input, ct)).RequireAuthorization(platform ? "tenants.configure" : "branches.configure");
        auth.MapPost("/recovery-codes", (RecoveryRequest body, IdentityService service, CancellationToken ct) =>
            service.ReplaceCodes(body, ct)).RequireRateLimiting("credentials");
        auth.MapPost("/enroll", (Enrollment input, IdentityService service, CancellationToken ct) =>
            service.Enroll(platform, input, ct)).AllowAnonymous().RequireRateLimiting("credentials");
        auth.MapPost("/activate", (Activation input, IdentityService service, CancellationToken ct) =>
            service.Activate(platform, input, ct)).AllowAnonymous().RequireRateLimiting("credentials");
        auth.MapPut("/profile", (Profile input, IdentityService service, CancellationToken ct) => service.Rename(input, ct));

        var users = root.MapGroup("/users");
        users.MapGet("", (IdentityService s, CancellationToken ct) => s.Users(ct)).RequireAuthorization("users.view");
        users.MapPost("", (Invite input, IdentityService s, CancellationToken ct) =>
            s.Register(input, ct)).RequireAuthorization("users.create");
        users.MapPost("/{id:guid}/reset", (Guid id, IdentityService s, CancellationToken ct) =>
            s.Reset(id, ct)).RequireAuthorization("users.update");
        users.MapPost("/{id:guid}/{operation}", (Guid id, string operation, IdentityService s, CancellationToken ct) =>
            s.Update(id, operation, ct)).RequireAuthorization("users.update");
        users.MapPut("/{id:guid}/role", (Guid id, Assignment input, IdentityService s, CancellationToken ct) =>
            s.UsersRole(id, input, ct)).RequireAuthorization("users.update");
        root.MapGet("/roles", (IdentityService s, CancellationToken ct) => s.RolesList(ct)).RequireAuthorization("roles.view");
        if (platform) return;
        users.MapPut("/{id:guid}/branches/{branch:guid}", (Guid id, Guid branch, bool enabled, IdentityService s,
            CancellationToken ct) => s.Branch(id, branch, enabled, ct)).RequireAuthorization("users.update");
        root.MapPost("/roles", (RoleInput input, IdentityService s, CancellationToken ct) =>
            s.AddRole(input, ct)).RequireAuthorization("roles.create");
    }

    public static async Task ProvisionFirstAccount(this WebApplication app)
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
            throw new InvalidOperationException("Interactive secure console required.");
        Console.Write("Scope (platform or existing tenant GUID) > ");
        var scope = Console.ReadLine();
        var id = scope == "platform" ? Guid.Empty :
            Guid.TryParse(scope, out var tenant) && tenant != Guid.Empty ? tenant : throw new InvalidInput();
        Console.Write("Login > ");
        var login = Console.ReadLine();
        Console.Write("Display name > ");
        var name = Console.ReadLine();
        await using var services = app.Services.CreateAsyncScope();
        var invitation = await services.ServiceProvider.GetRequiredService<IdentityService>()
            .Bootstrap(id, login!, name!, CancellationToken.None);
        Console.WriteLine($"User {invitation.UserId}. Deliver securely within 30 minutes.");
        Console.WriteLine(invitation.Token);
    }
}
