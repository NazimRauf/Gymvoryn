using Gymvoryn.Licensing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;

namespace Gymvoryn.Sync;

public sealed record LeaseHealth(string State, DateTimeOffset? Verified, DateTimeOffset? Expires);
public sealed class OfflineLicenses(IDataProtectionProvider protection, IConfiguration configuration, TimeProvider clock, ILogger<OfflineLicenses> log)
{
    private sealed record Cache(string Token, long Serial, DateTimeOffset Trusted, bool Blocked);
    private readonly long started = clock.GetTimestamp();
    private readonly DateTimeOffset origin = clock.GetUtcNow();
    private LeaseHealth health = new("Restricted", null, null);
    internal bool MembersEnabled=>configuration.GetValue<bool>("Sync:MembersEnabled");
    public LeaseHealth Status()
    {
        var last = Volatile.Read(ref health);
        if (last.Verified > clock.GetUtcNow()) return new("Invalid", null, null);
        if (last.Expires <= clock.GetUtcNow()) return last with { State = "Restricted" };
        return last;
    }
    private DateTimeOffset Now()
    {
        var wall = clock.GetUtcNow();
        if (wall.AddSeconds(2) < origin + clock.GetElapsedTime(started)) throw new LicenseDenied();
        return wall;
    }
    internal Dictionary<string, string> Pins() => configuration.GetSection("Licensing:PublicKeys").GetChildren()
    .Select(x => x.Value ?? throw new LicenseDenied()).ToDictionary(CommercialSignature.Thumbprint);

    private async Task<Lease?> Store(string connection, LicenseScope scope, string? replacement, bool revoke, CancellationToken ct)
    {
        var binding = new Binding(scope.Tenant, scope.Installation, scope.Branch, scope.Generation);
        var protector = protection.CreateProtector("Gymvoryn.Lease.v1", Protocol.Digest(new { scope.Tenant, scope.Installation }));
        return await Protocol.Run<Lease?>(connection, binding, true, async (db, token) =>
        {
            var sql = db.Database;
            await sql.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({scope.Installation.ToString()},73))", token);
            var encoded = await sql.SqlQuery<string>($"""
 SELECT protected_state AS "Value" FROM public.license_cache WHERE tenant={scope.Tenant} AND installation={scope.Installation}
 """).SingleOrDefaultAsync(token);
            var state = encoded == null ? null : Protocol.Decode<Cache>(protector.Unprotect(encoded));
            var now = Now();
            if (state != null && now < state.Trusted) throw new LicenseDenied();
            if (replacement == null && state == null) return null;
            var raw = replacement ?? state!.Token;
            Lease? lease = null;
            if (!revoke)
            {
                if (state?.Blocked == true && replacement == null) return null;
                lease = CommercialSignature.Verify(raw, Pins(), scope, now, (state?.Serial ?? 0) + (replacement == null ? 0 : 1), state?.Trusted ?? DateTimeOffset.MinValue, true);
                if (replacement != null && (lease.GraceUntil <= now || now - lease.Issued > TimeSpan.FromMinutes(5))) throw new LicenseDenied();
            }
            var secured = protector.Protect(Protocol.Encode(new Cache(raw, lease?.Serial ?? state!.Serial, now, revoke)));
            await sql.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.license_cache(tenant,installation,protected_state) VALUES({scope.Tenant},{scope.Installation},{secured})
 ON CONFLICT(tenant,installation) DO UPDATE SET protected_state=excluded.protected_state
 """, token);
            return lease;
        }, ct);
    }

    internal async Task<Lease?> Check(string connection, LicenseScope scope, CancellationToken ct)
    {
        var lease = await Store(connection, scope, null, false, ct);
        var now = Now();
        var status = lease == null || now >= lease.GraceUntil ? "Restricted" : now >= lease.Expires ? "Grace" : now >= lease.Refresh ? "Refresh pending" : "Verified";
        Volatile.Write(ref health, new LeaseHealth(status, lease == null ? null : now, lease?.GraceUntil));
        return status == "Restricted" ? null : lease;
    }
    // Invoked only with a server-resolved binding. Human authorization is a separate prerequisite.
    public async Task RequireFeature(LicenseScope binding, string feature, CancellationToken ct)
    {
        var connection = configuration.GetConnectionString("LocalDatabase") ?? throw new LicenseDenied();
        var lease = await Check(connection, binding, ct);
        if (lease == null || !lease.Allows(feature, Now())) throw new LicenseDenied();
    }

    internal async Task Deny(string connection, LicenseScope scope, CancellationToken ct)
    {
        Volatile.Write(ref health, new("Restricted", null, null));
        await Store(connection, scope, null, true, ct);
    }

    internal async Task Poll(string connection, LicenseScope scope, Transport cloud, CancellationToken ct)
    {
        try
        {
            if (Pins().Count == 0) throw new LicenseDenied();
            Lease? previous;
            try { previous = await Check(connection, scope, ct); }
            catch (LicenseDenied) { previous = null; Volatile.Write(ref health, new("Invalid", null, null)); }
            if (previous != null && previous.Refresh > Now()) return;
            try
            {
                var response = await cloud.Refresh(ct);
                await Store(connection, scope, response.Token, false, ct);
                await Check(connection, scope, ct);
            }
            catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            {
                Volatile.Write(ref health, new("Restricted", null, null));
                await Store(connection, scope, null, true, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            log.LogWarning("License refresh unavailable. Verified lease retains its original deadline.");
        }
        catch (Exception)
        {
            Volatile.Write(ref health, new("Invalid", null, null));
            log.LogWarning("License verification unavailable. Check protected storage, clock and public key configuration.");
        }
    }
}

public static class LeaseStatusRoute
{
    public static void MapLicenseStatus(this WebApplication app) => app.MapGet("/health/license", (OfflineLicenses cache) => Results.Ok(cache.Status())).AllowAnonymous();
}
