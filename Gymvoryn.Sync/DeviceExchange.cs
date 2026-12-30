using Gymvoryn.Devices.Core;
using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Infrastructure.Persistence;
using Gymvoryn.Licensing;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using static Gymvoryn.Sync.Protocol;

namespace Gymvoryn.Sync;

internal sealed record DeviceBatch(Guid Lease, long After, AttendanceObservation[] Upload, ProbeReport[] Reports,
    long PlanAfter=0, PanelObservation[]? Access=null);
internal sealed record ProbeReport(Guid Device, Guid Id, Outcome Result);
internal sealed record DevicePage(DeviceDelta[] Rows, Guid[] Accepted, PlanDelta[]? Plans=null);
internal sealed record PlanDelta(long Revision, AccessPlan Plan);
internal sealed record DeviceDelta(long Revision, ActivityResult Event);
internal sealed record DeviceLog(Guid Device, Guid Operation, string Kind, string Body, long Revision);

internal sealed partial class DeviceExchange(string connection, Lease lease, ECDsa key, TimeProvider clock) : IPullJournal
{
    private readonly Binding scope = new(lease.Scope.Tenant, lease.Scope.Installation, lease.Scope.Branch, lease.Scope.Generation);

    private static IQueryable<DeviceLog> Rows(GymContext db, Binding s) => db.Database.SqlQuery<DeviceLog>($"""
        SELECT device AS "Device", operation AS "Operation", kind AS "Kind", body::text AS "Body", revision AS "Revision"
        FROM public.simulation_log WHERE tenant={s.Tenant} AND branch={s.Branch} AND installation={s.Installation}
        """);

    private async Task<T> Local<T>(Func<GymContext, CancellationToken, Task<T>> work, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var pub = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        if (!lease.Allows("devices", now) || !lease.Allows("attendance", now) || now >= lease.Expires ||
            CommercialSignature.Thumbprint(pub) != lease.Scope.Fingerprint) throw new LicenseDenied();
        var challenge = RandomNumberGenerator.GetBytes(32);
        if (!key.VerifyData(challenge, key.SignData(challenge, HashAlgorithmName.SHA256), HashAlgorithmName.SHA256))
            throw new LicenseDenied();
        return await Run(connection, scope, true, async (db, token) =>
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({scope.Installation.ToString()},941))", token);
            if (!await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT FROM public.local_binding l JOIN public."Installations" i ON i."Id"=l.installation_id
                  WHERE l.tenant_id={scope.Tenant} AND l.installation_id={scope.Installation} AND l.public_key={pub}
                  AND i."Version"={scope.Generation} AND i."Status"=1 AND i."BranchId"={scope.Branch}) AS "Value"
                """).SingleAsync(token)) throw new LicenseDenied();
            return await work(db, token);
        }, ct);
    }

    internal static async Task Append(GymContext db, Binding s, Guid device, Guid id, string kind, string body, CancellationToken ct)
    {
        var count = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public.simulation_log(tenant,branch,installation,device,operation,kind,body)
            VALUES({s.Tenant},{s.Branch},{s.Installation},{device},{id},{kind},{body}::jsonb)
            ON CONFLICT DO NOTHING
            """, ct);
        if (count == 0 && !await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT FROM public.simulation_log WHERE tenant={s.Tenant} AND installation={s.Installation}
            AND device={device} AND operation={id} AND kind={kind} AND body={body}::jsonb) AS "Value"
            """).SingleAsync(ct)) throw new InvalidDataException();
    }

    private static Guid Id(Guid device, Scan scan) =>
        new(Convert.FromHexString(Digest(new { device, scan.EventId }))[..16]);

    private async Task<DeviceDelta[]> Catalog(GymContext db, CancellationToken ct) =>
        (await Rows(db, scope).Where(x => x.Kind == "replica").ToArrayAsync(ct))
            .Select(x => Decode<DeviceDelta>(x.Body)).OrderBy(x => x.Revision).ToArray();

    private sealed record ReadPosition(long Offset, DateTimeOffset Received, string Stream = "attendance");

    public IPullJournal ForVendor(string vendor) => vendor is "Dahua" or "Hikvision" or "ZKTeco"
        ? new RegisteredJournal(this,vendor) : throw new LicenseDenied();

    private sealed class RegisteredJournal(DeviceExchange exchange,string vendor) : IPullJournal
    {
        public Task<long> Position(Guid device,CancellationToken token) =>
            exchange.Local((db,ct)=>exchange.Position(db,device,ct,vendor),token);
        public Task Commit(Guid device,long expected,IReadOnlyList<Scan> page,bool simulated,CancellationToken token) =>
            exchange.CommitPage(device,expected,page,simulated,token,vendor);
    }

    private async Task<long> Position(GymContext db, Guid device, CancellationToken token,string? vendor=null)
    {
        await RequireDevice(db, device, token);
        if(vendor!=null)
        {
            var registration=(await Catalog(db,token)).Select(x=>x.Event.Input).Last(x=>
                x.Kind=="register" && x.Operation==device || x.Kind=="edit" && x.Device==device);
            if(registration.Configuration?.Vendor!=vendor) throw new LicenseDenied();
        }
        var latest = await db.Database.SqlQuery<string>($"""
            SELECT body::text AS "Value" FROM public.simulation_log
            WHERE tenant={scope.Tenant} AND branch={scope.Branch} AND installation={scope.Installation}
            AND device={device} AND kind='health' AND body->>'offset' IS NOT NULL
            AND coalesce(body->>'stream','attendance')='attendance'
            ORDER BY revision DESC LIMIT 1
            """).FirstOrDefaultAsync(token);
        return latest == null ? 0 : Decode<ReadPosition>(latest).Offset;
    }

    public Task<long> Position(Guid device, CancellationToken token) =>
        Local((db, ct) => Position(db, device, ct), token);

    public Task Commit(Guid device, long expected, IReadOnlyList<Scan> page, bool simulated, CancellationToken token) =>
        CommitPage(device,expected,page,simulated,token,null);

    private Task CommitPage(Guid device,long expected,IReadOnlyList<Scan> page,bool simulated,CancellationToken token,string? vendor) =>
        Local(async (db, ct) =>
        {
            if (!simulated || page.Count is < 1 or > 100 || expected != await Position(db, device, ct,vendor))
                throw new InvalidDataException();
            foreach (var scan in page) await Capture(db, device, scan, ct);
            await Append(db, scope, device, Guid.NewGuid(), "health",
                Encode(new ReadPosition(checked(expected + page.Count), clock.GetUtcNow())), ct);
            return true;
        }, token);

    internal Task<AttendanceObservation> Capture(Guid device, Scan scan, CancellationToken ct) =>
        Local((db, token) => Capture(db, device, scan, token), ct);

    private async Task<AttendanceObservation> Capture(GymContext db, Guid device, Scan scan, CancellationToken token)
        {
            var entries = (await Catalog(db, token)).Select(x => x.Event.Input).ToArray();
            var registration = entries.SingleOrDefault(x => x.Kind == "register" && x.Operation == device) ?? throw new LicenseDenied();
            var current = entries.LastOrDefault(x => x.Device == device && x.Kind == "edit") ?? registration;
            if (!current.Enabled || registration.Installation != scope.Installation) throw new LicenseDenied();
            var id = Id(device, scan);
            var prior = await Rows(db, scope).SingleOrDefaultAsync(x => x.Operation == id && x.Kind == "scan", token);
            if (prior != null)
            {
                var stored = Decode<AttendanceObservation>(prior.Body);
                return stored.Original == scan ? stored : throw new InvalidDataException();
            }
            var member = entries.SingleOrDefault(x => x.Kind == "map" && x.Device == device && x.Code == scan.User)?.Member;
            var zone = await db.Tenants.Select(x => x.Details.TimeZoneId).SingleAsync(token);
            var observation = AttendanceObservation.Normalize(new(scope.Tenant, scope.Branch, scope.Installation, device),
                scan, clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(current.Configuration!.Zone),
                TimeZoneInfo.FindSystemTimeZoneById(zone), member, true);
            if (observation.Status == Gymvoryn.Devices.Core.Review.InvalidEvent) throw new InvalidDataException();
            await Append(db, scope, device, id, "scan", Encode(observation), token);
            return observation;
        }

    internal Task<DeviceBatch> Pending(CancellationToken ct) => Local(async (db, token) =>
    {
        var rows = Rows(db, scope);
        var events = await rows.Where(x => x.Kind == "scan" && !rows.Any(a => a.Kind == "ack" && a.Operation == x.Operation))
            .OrderBy(x => x.Revision).Take(20).ToArrayAsync(token);
        var reports = await rows.Where(x => x.Kind == "result" && !rows.Any(a => a.Kind == "ack" && a.Operation == x.Operation))
            .OrderBy(x => x.Revision).Take(20).ToArrayAsync(token);
        return new DeviceBatch(lease.Id, (await Catalog(db, token)).LastOrDefault()?.Revision ?? 0,
            events.Select(x => Decode<AttendanceObservation>(x.Body)).ToArray(),
            reports.Select(x => new ProbeReport(x.Device, x.Operation, Decode<Outcome>(x.Body))).ToArray(),
            await PlanPosition(db,token),await PendingAccess(db,token));
    }, ct);

    internal async Task Tick(Func<Transfer, CancellationToken, Task<Reply>> send, CancellationToken ct)
    {
        var batch = await Pending(ct);
        var reply = await send(new Transfer("devices", Devices: batch), ct);
        if (reply.Scope != scope || reply.Result != "accepted" || reply.Devices is not {} page ||
            !batch.Upload.Select(x => Id(x.Scope.Device, x.Original)).Concat(batch.Reports.Select(x => x.Id))
                .Concat((batch.Access??[]).Select(x=>PanelId(x.Original))).SequenceEqual(page.Accepted)) throw new LicenseDenied();
        await Local(async (db, token) =>
        {
            var last = batch.After;
            foreach (var delta in page.Rows)
            {
                var c = delta.Event.Input;
                if (delta.Revision <= last || c.Branch != scope.Branch ||
                    c.Installation != null && c.Installation != scope.Installation) throw new LicenseDenied();
                last = delta.Revision;
                await Append(db, scope, c.Device ?? c.Operation, c.Operation, "replica", Encode(delta), token);
            }
            foreach (var report in batch.Reports)
                await Append(db, scope, report.Device, report.Id, "ack", "{}", token);
            foreach (var item in batch.Upload)
                await Append(db, scope, item.Scope.Device, Id(item.Scope.Device, item.Original), "ack", "{}", token);
            var cursor=batch.PlanAfter;
            foreach(var delta in page.Plans??[])
            {
                var plan=delta.Plan;
                if(delta.Revision<=cursor || plan.Installation!=scope.Installation || plan.Branch!=scope.Branch)
                    throw new LicenseDenied();
                await Journal(db,scope,plan.Controller,plan.Operation,"policy",plan.Version,Encode(plan),token,delta.Revision);
                cursor=delta.Revision;
            }
            foreach(var item in batch.Access??[])
                await Journal(db,scope,item.Scope.Device,PanelId(item.Original),"receipt",item.Version,"{}",token);
            return true;
        }, ct);
    }

    internal static async Task<Reply> Cloud(GymContext db, Binding s, DeviceBatch batch, DateTimeOffset now, CancellationToken ct)
    {
        var w = new IdentityWork(db, s.Tenant, Guid.NewGuid(), ct);
        var latest = (await LicenseApi.Load(w, s.Tenant)).FirstOrDefault(x => x.Installation == s.Installation);
        if (latest?.Action != "issue" || batch.After < 0 || batch.Upload is not { Length: <= 20 }) throw new AccessDenied();
        var grant = Decode<Lease>(latest.Data);
        if (grant.Id != batch.Lease || grant.Scope.Generation != s.Generation || !grant.Allows("devices", now) ||
            !grant.Allows("attendance", now) || now >= grant.Expires) throw new AccessDenied();
        await LicenseApi.Demand(w, s.Tenant, "devices", now);
        await LicenseApi.Demand(w, s.Tenant, "attendance", now);
        var accepted = new List<Guid>();
        foreach (var item in batch.Upload)
        {
            var device = item.Scope.Device;
            if (!item.Simulated || item.Scope != new DeviceScope(s.Tenant, s.Branch, s.Installation, device) ||
                !Text(item.Original.EventId, 128) || !Text(item.Original.User, 64) ||
                !await MemberApi.Activities(db).AnyAsync(x => x.Operation == device && x.Branch == s.Branch &&
                    x.Installation == s.Installation && x.Kind == "register", ct)) throw new AccessDenied();
            if (item.Member != null && !await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT FROM public.device_activity WHERE kind='map' AND device={device}
                 AND installation={s.Installation} AND member={item.Member} AND code={item.Original.User}) AS "Value"
                """).SingleAsync(ct)) throw new AccessDenied();
            var id = Id(device, item.Original);
            await Append(db, s, device, id, "scan", Encode(item), ct);
            accepted.Add(id);
        }
        if (batch.Reports is not { Length: <= 20 }) throw new AccessDenied();
        foreach (var report in batch.Reports)
        {
            if (report.Result.DurationMs is < 0 or > 120000 || !Enum.IsDefined(report.Result.State) ||
                !Enum.IsDefined(report.Result.Result) || !await MemberApi.Activities(db).AnyAsync(x => x.Operation == report.Device &&
                 x.Kind == "register" && x.Branch == s.Branch && x.Installation == s.Installation, ct)) throw new AccessDenied();
            await Append(db, s, report.Device, report.Id, "result", Encode(report.Result), ct);
            accepted.Add(report.Id);
        }
        var page = await MemberApi.Activities(db).Where(x => x.Branch == s.Branch &&
            (x.Installation == s.Installation || x.Installation == null) && x.Revision > batch.After)
            .OrderBy(x => x.Revision).Take(25).ToArrayAsync(ct);
        if(batch.PlanAfter<0 || batch.Access is {Length:>20}) throw new AccessDenied();
        foreach(var observation in batch.Access??[])
        {
            await AcceptAccess(db,s,observation,ct);
            accepted.Add(PanelId(observation.Original));
        }
        var plans=await JournalRows(db,s).Where(x=>x.Kind=="policy" && x.Revision>batch.PlanAfter)
            .OrderBy(x=>x.Revision).Take(2).ToArrayAsync(ct);
        return new Reply(s, "accepted", Devices: new(page.Select(x => new DeviceDelta(x.Revision, x.Decode())).ToArray(),
            accepted.ToArray(),plans.Select(x=>new PlanDelta(x.Revision,Decode<AccessPlan>(x.Body))).ToArray()));
    }
}
