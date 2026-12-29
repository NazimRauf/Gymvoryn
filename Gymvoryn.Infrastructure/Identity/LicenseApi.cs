using Gymvoryn.Licensing;
using Gymvoryn.Domain.Organizations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using static Gymvoryn.Licensing.CommercialSignature;

namespace Gymvoryn.Infrastructure.Identity;

internal interface ILicenseKey { ECDsa? Open(); }
internal sealed class CertificateKey(IConfiguration config) : ILicenseKey
{
    public ECDsa? Open()
    {
        var pin = config["Licensing:SigningKeyId"];
        if (pin is not { Length: 64 }) return null;
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        foreach (var cert in store.Certificates)
        {
            using (cert)
            {
                if (!cert.HasPrivateKey || cert.NotBefore.ToUniversalTime() > DateTime.UtcNow || cert.NotAfter.ToUniversalTime() <= DateTime.UtcNow) continue;
                using var pub = cert.GetECDsaPublicKey();
                if (pub?.KeySize == 256 && Thumbprint(Convert.ToBase64String(pub.ExportSubjectPublicKeyInfo())) == pin)
                    return cert.GetECDsaPrivateKey();
            }
        }
        return null;
    }
}
internal sealed record LicenseControl(long Expected, string Action, Guid? Installation = null, LeasePolicy? Policy = null);
internal sealed record LicenseEvent(long Serial, string Action, Guid? Installation, DateTimeOffset Created, string Data);
internal sealed record SignedResponse(string Token);
internal static class LicenseApi
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal static async Task<LicenseEvent[]> Load(IdentityWork w, Guid t)
    {
        if (t == Guid.Empty) throw new AccessDenied();
        var sql = w.Db.Database;
        await sql.ExecuteSqlInterpolatedAsync($"SELECT set_config('gym.tenant_id',{t.ToString()},true),pg_advisory_xact_lock(hashtextextended({t.ToString()},71))", w.Ct);
        return await sql.SqlQuery<LicenseEvent>($"""
 SELECT serial AS "Serial",action AS "Action",installation AS "Installation",created AS "Created",data::text AS "Data"
 FROM public.license_events WHERE tenant={t} ORDER BY serial DESC
 """).ToArrayAsync(w.Ct);
    }
    internal static LeasePolicy? Policy(LicenseEvent[] events) => events.FirstOrDefault(x => x.Action == "policy") is { } p ? JsonSerializer.Deserialize<LeasePolicy>(p.Data, Json) : null;
    private static async Task Append(IdentityWork w, Guid t, long serial, Guid? id, Guid actor, string action, object data, DateTimeOffset now)
    {
        await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.license_events(tenant,serial,installation,actor,action,data,created)
 VALUES({t},{serial},{id},{actor},{action},{JsonSerializer.Serialize(data, Json)}::jsonb,{now})
 """, w.Ct);
        w.Actor = actor; w.Record("license." + action, id ?? t);
    }
    private static async Task<SignedResponse> Issue(IdentityWork w, Snapshot snapshot, ILicenseKey keys, TimeProvider clock)
    {
        var t = snapshot.TenantId;
        var id = snapshot.InstallationId;
        var events = await Load(w, t);
        var db = w.Db.Database;
        await db.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({id.ToString()},6))", w.Ct);
        var now = clock.GetUtcNow();
        var policy = Policy(events) ?? throw new LicenseDenied();
        var approval = events.FirstOrDefault(x => x.Installation == id && x.Action != "issue");
        if (!policy.Valid() || approval?.Action != "approve" || JsonSerializer.Deserialize<long>(approval.Data) != snapshot.Version ||
        events.FirstOrDefault(x => x.Installation == id)?.Created > now ||
        snapshot.ValidUntil <= now) throw new LicenseDenied();
        var active = await db.SqlQuery<Guid>($"""
 SELECT i."Id" AS "Value" FROM public."Installations" i
 JOIN public."Branches" b ON b."Id"=i."BranchId" AND b."TenantId"=i."TenantId"
 JOIN public."Tenants" t ON t."Id"=i."TenantId"
 JOIN public.installation_keys k ON k.tenant=i."TenantId" AND k.installation=i."Id"
 WHERE i."Id"={id} AND t."Id"={t} AND b."Id"={snapshot.BranchId} AND i."Version"={snapshot.Version}
 AND t."Status"=1 AND b."Status"=1 AND i."Status"=1 AND k.public_key={snapshot.PublicKey}
 AND k.valid_until>{now} FOR SHARE OF i,t,b
 """).ToArrayAsync(w.Ct);
        if (active.Length != 1) throw new LicenseDenied();
        var account = (await CommercialApi.Read(w, t, DateOnly.FromDateTime(now.UtcDateTime))).Single();
        var grant = account.Entitlement ?? throw new LicenseDenied();
        var plan = grant.Plan;
        var max = Math.Min(policy.InstallationLimit, plan.Installations);
        if (account.Status == "Trial" && !policy.AllowTrials || !await db.SqlQuery<bool>($"""
 SELECT ((SELECT count(*) FROM public."Installations" WHERE "TenantId"={t} AND "Status"=1)<={max}
 AND (SELECT count(*) FROM public."Branches" WHERE "TenantId"={t} AND "Status"=1)<={plan.Branches}) AS "Value"
 """).SingleAsync(w.Ct)) throw new LicenseDenied();
        using var key = keys.Open() ?? throw new LicenseDenied();
        var end = new DateTimeOffset(grant.Until.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var cap = end < snapshot.ValidUntil ? end : snapshot.ValidUntil;
        DateTimeOffset Bound(DateTimeOffset desired) => desired < cap ? desired : cap;
        var expiry = Bound(now.AddHours(policy.Hours));
        var refresh = now.AddMinutes(policy.RefreshMinutes);
        if (refresh >= expiry) refresh = now + (expiry - now) / 2;
        var scope = new LicenseScope(t, id, snapshot.BranchId, snapshot.Version, Thumbprint(snapshot.PublicKey));
        var serial = (events.FirstOrDefault()?.Serial ?? 0) + 1;
        var lease = new Lease(Guid.NewGuid(), 1, Issuer, Audience, Thumbprint(Public(key)), scope, serial, grant.Subscription, grant.Revision, plan.Code, plan.Version,
        new DateTimeOffset(grant.From.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)), end, now, refresh, expiry, Bound(expiry.AddHours(policy.GraceHours)),
        new(plan.Branches, max, plan.Staff, plan.Devices, plan.Members), plan.Features.Intersect(policy.Features).ToArray(), policy.ReadExpired);
        var token = Sign(lease, key);
        await Append(w, t, serial, id, id, "issue", lease, now);
        return new(token);
    }

    internal static async Task Demand(IdentityWork w, Guid t, string feature, DateTimeOffset now, bool read = false)
    {
        var policy = Policy(await Load(w, t));
        var account = (await CommercialApi.Read(w, t, DateOnly.FromDateTime(now.UtcDateTime))).Single();
        if (account.Version == 0 && policy == null) return;
        if (account.Entitlement == null)
        {
            if (read && policy?.ReadExpired == true) return;
            throw new AccessDenied();
        }
        if (!read && policy != null && (!policy.Features.Contains(feature) || !account.Entitlement.Plan.Features.Contains(feature)))
            throw new AccessDenied();
    }

    private static async Task<object> Export(IdentityWork work, Guid tenant, Guid actor)
    {
        var db = work.Db.Database;
        var gym = await db.SqlQuery<string>($"""
            SELECT jsonb_build_object('name',"Details_Name",'code',"Code",'currency',"Details_Currency",
            'timezone',"Details_TimeZoneId",'email',"Details_ContactEmail",'preferences',preferences)::text AS "Value"
            FROM public."Tenants" WHERE "Id"={tenant}
            """).SingleAsync(work.Ct);
        var branches = await db.SqlQuery<SiteRow>($"""
            SELECT "Id","Code","Name","Address",phone AS "Phone","Status","Version"
            FROM public."Branches" WHERE "TenantId"={tenant}
            """).ToArrayAsync(work.Ct);
        work.Actor = actor;
        work.Record("license.export", tenant);
        return new { profile = JsonSerializer.Deserialize<JsonElement>(gym), branches };
    }
    internal static void MapLicenses(this WebApplication app)
    {
        var platform = app.MapGroup("/api/v1/platform/licenses").WithMetadata(new Realm(true)).RequireAuthorization("licensing.view");
        platform.MapGet("/key", (ILicenseKey keys) =>
        {
            using var key = keys.Open();
            if (key == null) return Results.Problem(statusCode: 503, title: "License signing is not configured");
            var spki = Public(key); return Results.Ok(new { id = Thumbprint(spki), spki });
        });
        platform.MapGet("/{tenant:guid}", (Guid tenant, IdentityStore store, RequestIdentity user, CancellationToken ct) =>
        store.Run(Guid.Empty, user.OperationId, w => Report(w, tenant), ct));
        platform.MapPost("/{tenant:guid}", (Guid tenant, LicenseControl input, IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) =>
        store.Run(Guid.Empty, user.OperationId, async w =>
        {
            var events = await Load(w, tenant);
            if ((events.FirstOrDefault()?.Serial ?? 0) != input.Expected) throw new DbUpdateConcurrencyException();
            long generation = 0;
            if (input.Action == "policy")
            {
                if (input.Installation != null || input.Policy?.Valid() != true) throw new InvalidInput();
                if (!await w.Db.Database.SqlQuery<bool>($"""SELECT EXISTS(SELECT FROM public."Tenants" WHERE "Id"={tenant}) AS "Value" """).SingleAsync(ct)) throw new MissingGym();
            }
            else
            {
                if (input.Action is not ("approve" or "revoke") || input.Installation == null || input.Policy != null) throw new InvalidInput();
                var machine = await IdentityService.Machines(w, tenant).SingleOrDefaultAsync(x => x.Id == input.Installation, ct) ?? throw new MissingGym();
                if (input.Action == "approve" && (machine.Status != InstallationStatus.Active || machine.ValidUntil == null || machine.ValidUntil <= clock.GetUtcNow() || Policy(events) == null)) throw new InvalidInput();
                generation = machine.Version;
            }
            await Append(w, tenant, input.Expected + 1, input.Installation, user.ActorId!.Value, input.Action, (object?)input.Policy ?? generation, clock.GetUtcNow());
            return new { revision = input.Expected + 1 };
        }, ct)).RequireAuthorization("licensing.configure");
        app.MapGet("/api/v1/gym/licenses/export", (IdentityStore store, RequestIdentity user, CancellationToken ct) =>
        {
            if (user.Principal is not { Role: "GymOwner", TenantId: Guid t } owner) throw new AccessDenied();
            return store.Run(t, user.OperationId, w => Export(w, t, owner.UserId), ct);
        }).WithMetadata(new Realm(false)).RequireAuthorization("settings.view", "branches.view");
        app.MapGet("/api/v1/gym/licenses", (IdentityStore store, RequestIdentity user, CancellationToken ct) =>
        {
            if (user.Principal is not { Role: "GymOwner", TenantId: Guid t }) throw new AccessDenied();
            return store.Run(t, user.OperationId, w => Report(w, t), ct);
        }).WithMetadata(new Realm(false)).RequireAuthorization("settings.view");
        app.MapPost("/api/v1/installation/license", (HttpContext http, IdentityStore store, ILicenseKey keys, TimeProvider clock, CancellationToken ct) =>
        store.Run(Guid.Empty, Guid.NewGuid(), w => Issue(w, (Snapshot)http.Items[typeof(Snapshot)]!, keys, clock), ct))
        .RequireAuthorization("installation.license").RequireRateLimiting("credentials");
    }
    private static async Task<object> Report(IdentityWork w, Guid t)
    {
        var events = await Load(w, t);
        var machines = await w.Db.Database.SqlQuery<LicenseSite>($"""
 SELECT "Id","Name","BranchId","Status","Version" FROM public."Installations" WHERE "TenantId"={t}
 """).ToArrayAsync(w.Ct);
        return new
        {
            revision = events.FirstOrDefault()?.Serial ?? 0,
            policy = w.Platform ? Policy(events) : null,
            machines,
            history = events.Select(x => new { x.Serial, x.Installation, x.Action, x.Created, lease = x.Action == "issue" ? JsonSerializer.Deserialize<Lease>(x.Data, Json) : null }).ToArray()
        };
    }
    private sealed record LicenseSite(Guid Id, string Name, Guid BranchId, int Status, long Version);
}
