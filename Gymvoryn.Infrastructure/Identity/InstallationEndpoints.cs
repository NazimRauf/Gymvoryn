using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed class MachineHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, IdentityService service)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Installation ", StringComparison.Ordinal) || header.Length > 4096)
            return AuthenticateResult.NoResult();
        try
        {
            var proof = JsonSerializer.Deserialize<MachineProof>(Convert.FromBase64String(header[13..]), JsonSerializerOptions.Web)
                ?? throw new AuthDenied();
            var purpose = Request.Path.Value?.Split('/').Last().ToLowerInvariant();
            if (purpose is not ("health" or "snapshot" or "sync" or "license" or "members")) throw new AuthDenied();
            if (purpose is "sync" or "license" or "members")
            {
                if (Request.ContentLength is not (> 0 and <= 16384)) throw new InvalidInput();
                Request.EnableBuffering(16384, 16384);
                var hash = await System.Security.Cryptography.SHA256.HashDataAsync(Request.Body, Context.RequestAborted);
                Request.Body.Position = 0;
                if (proof.BodyHash != Convert.ToHexString(hash)) throw new AuthDenied();
            }
            var snapshot = await service.AcceptProof(proof, purpose, Context.RequestAborted);
            Context.Items[typeof(Snapshot)] = snapshot;
            var identity = new ClaimsIdentity(Scheme.Name);
            identity.AddClaim(new Claim("installation", snapshot.InstallationId.ToString()));
            identity.AddClaim(new Claim("scope", purpose));
            return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
        }
        catch (Exception ex) when (ex is JsonException or AuthDenied or FormatException)
        {
            return AuthenticateResult.Fail("Installation verification failed.");
        }
    }
}

internal static class InstallationEndpoints
{
    internal static void MapMachines(this RouteGroupBuilder root)
    {
        var machines = root.MapGroup("/tenants/{tenant:guid}/installations");
        machines.MapGet("/inventory", (Guid tenant, IdentityStore store, RequestIdentity identity, CancellationToken ct) =>
        {
            if (tenant == Guid.Empty || identity.Principal is not { TenantId: null }) throw new AccessDenied();
            return store.Run(tenant, identity.OperationId, MemberApi.Inventory, ct);
        }).RequireAuthorization("installations.view");
        machines.MapGet("", (Guid tenant, IdentityService service, CancellationToken ct) =>
            service.DirectoryMachines(tenant, null, ct)).RequireAuthorization("installations.view");
        machines.MapGet("/{id:guid}", (Guid tenant, Guid id, IdentityService service, CancellationToken ct) =>
            service.DirectoryMachines(tenant, id, ct)).RequireAuthorization("installations.view");
        machines.MapPost("", (Guid tenant, NewMachine input, IdentityService service, IConfiguration config, CancellationToken ct) =>
            service.ManageMachine(tenant, input, null, null, config, ct)).RequireAuthorization("installations.configure")
            .RequireRateLimiting("credentials");
        machines.MapPost("/{id:guid}", (Guid tenant, Guid id, MachineAction input, IdentityService service, IConfiguration config, CancellationToken ct) =>
            service.ManageMachine(tenant, null, id, input, config, ct)).RequireAuthorization("installations.configure")
            .RequireRateLimiting("credentials");
    }

    internal static void MapProofs(this WebApplication app)
    {
        var root = app.MapGroup("/api/v1/installation").RequireRateLimiting("credentials");
        root.MapPost("/challenge", (ChallengeRequest input, IdentityService service, CancellationToken ct) =>
            service.IssueChallenge(input, ct)).AllowAnonymous();
        root.MapPost("/activate", (MachineProof input, IdentityService service, CancellationToken ct) =>
            service.AcceptProof(input, "activate", ct)).AllowAnonymous();
        root.MapPost("/snapshot", (HttpContext c) => (Snapshot)c.Items[typeof(Snapshot)]!)
            .RequireAuthorization("installation.snapshot");
        root.MapPost("/health", () => Results.NoContent()).RequireAuthorization("installation.health");
    }
}
