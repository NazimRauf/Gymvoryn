using Gymvoryn.Devices.Core;
using Gymvoryn.Domain.Members;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Text.Json;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record Terminal(string Vendor, string Model, string Name, string Address, int Port,
    string Protocol, string Zone, string? Serial = null, string? Firmware = null, string? Variant = null,
    Guid? MasterController = null);
internal sealed record ActivityInput(Guid Operation, Guid Branch, string Kind, Guid? Member = null,
    Guid? Installation = null, Guid? Device = null, string? Code = null, Terminal? Configuration = null,
    Guid? Target = null, string? Reason = null, bool Override = false, bool Enabled = true, Guid? Expected = null);
internal sealed record ActivityResult(ActivityInput Input, Guid Actor, DateTimeOffset At, DateOnly Day,
    string Status, string? Decision, string? MemberNumber);
internal sealed record ActivityRow(Guid Operation, Guid Branch, string Kind, Guid? Member, DateTimeOffset At, DateOnly Day, string Data, Guid? Installation, long Revision)
{
    public ActivityResult Decode() => JsonSerializer.Deserialize<ActivityResult>(Data, MemberApi.Json)!;
}

internal static partial class MemberApi
{
    private static IQueryable<ActivityRow> Activities(IdentityWork w) => Activities(w.Db);
    internal static IQueryable<ActivityRow> Activities(Gymvoryn.Infrastructure.Persistence.GymContext db) => db.Database.SqlQueryRaw<ActivityRow>("""
        SELECT operation AS "Operation",branch AS "Branch",kind AS "Kind",member AS "Member",
        at_utc AS "At",day AS "Day",payload::text AS "Data", installation AS "Installation", revision AS "Revision" FROM public.device_activity
        """);

    internal static void ValidateTerminal(Terminal c)
    {
        if(c.MasterController.HasValue && (c.Vendor!="Hikvision" ||
            c.Model is not ("DS-K27M01" or "DS-K27M02" or "DS-K27M04"))) throw new InvalidInput();
        if(c.Protocol=="Controller SDK" && !DeviceCatalog.Profiles.Any(p=>p.Controller && p.Model==c.Model))
            throw new InvalidInput();
        if (c.Protocol == "TA Push" &&
            (string.IsNullOrWhiteSpace(c.Serial) || string.IsNullOrWhiteSpace(c.Firmware) ||
             !c.Serial.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_') ||
             !DeviceCatalog.Profiles.Any(x => x.Vendor == "ZKTeco" && x.Model == c.Model &&
                x.Family is "K" or "F" or "uFace" or "SpeedFace" or "SenseFace" or "MB")))
            throw new InvalidInput();
        foreach (var field in new[] { c.Serial, c.Variant, c.Firmware }) MemberProfile.Field(field, 80);
        MemberProfile.Field(c.Name, 80, true);
        if (!DeviceCatalog.Profiles.Any(x => x.Model == c.Model && x.Vendor == c.Vendor) ||
            c.Port is < 1 or > 65535 || !IPAddress.TryParse(c.Address, out var ip) ||
            ip.ToString() != c.Address || !DeviceNetwork.IsPrivateHost(ip) ||
            string.IsNullOrWhiteSpace(c.Zone) || !TimeZoneInfo.GetSystemTimeZones().Any(z => z.Id == c.Zone) && !TimeZoneInfo.TryConvertIanaIdToWindowsId(c.Zone, out _) ||
            !(c.Vendor switch
            {
                "ZKTeco" => c.Protocol is "Standalone" or "TA Push" or "AC Push" or "Controller SDK",
                "Hikvision" => c.Protocol is "ISAPI" or "HCNetSDK",
                "Dahua" => c.Protocol is "NetSDK" or "HTTP",
                _ => false
            })) throw new InvalidInput();
    }

    internal sealed record ProbeRow(Guid Device, DateTimeOffset Received, int State, double Duration);
    internal sealed record ReviewRow(Guid Installation, Guid Device, Guid Operation, string Code, string WallTime);
    internal sealed record ReceptionRow(Guid Device, DateTimeOffset Recorded, DateTimeOffset Received,
        DateTimeOffset? Occurred, string WallTime);
    internal sealed record DeviceCount(Guid Installation, string Vendor, string Model, int Count, DateTimeOffset Reported,
        int Push, int Controllers, int Doors, int PendingPlans, int Revocations, int PendingEnrollments);
    internal static async Task<DeviceCount[]> Inventory(IdentityWork w)
    {
        var rows=await w.Db.Database.SqlQueryRaw<DeviceCount>("""
        SELECT installation AS "Installation", configuration->>'vendor' AS "Vendor", configuration->>'model' AS "Model",
        count(*)::int AS "Count",max(at_utc) AS "Reported",
        (count(*) FILTER (WHERE configuration->>'protocol'='TA Push'))::int AS "Push",
        (count(*) FILTER (WHERE configuration->>'protocol'='Controller SDK'))::int AS "Controllers",
        count(configured.n)::int AS "PendingPlans",
        coalesce(sum(enroll.revoked),0)::int AS "Revocations",
        coalesce(sum(enroll.pending),0)::int AS "PendingEnrollments",
        coalesce(sum(configured.n),0)::int AS "Doors" FROM (
          SELECT DISTINCT ON (coalesce(device,operation)) installation,coalesce(device,operation) AS panel,at_utc,payload->'input'->'configuration' AS configuration
          FROM public.device_activity WHERE kind IN ('register','edit') ORDER BY coalesce(device,operation),revision DESC
        ) current_devices LEFT JOIN LATERAL (
          SELECT jsonb_array_length(j.body->'doors') AS n FROM public.access_journal j
          WHERE j.controller=current_devices.panel AND j.installation=current_devices.installation AND j.kind='policy'
          ORDER BY j.version DESC LIMIT 1
        ) configured ON true LEFT JOIN LATERAL (
          SELECT count(*) FILTER (WHERE state='5') AS revoked,count(*) FILTER (WHERE state='1') AS pending
          FROM (SELECT DISTINCT ON (s.mapping) s.body->>'status' AS state
            FROM public.access_settings s JOIN public.device_activity m ON m.tenant=s.tenant AND m.operation=s.mapping
            WHERE s.kind='enrollment' AND s.installation=current_devices.installation AND m.device=current_devices.panel
            ORDER BY s.mapping,s.version DESC) latest
        ) enroll ON true GROUP BY 1,2,3
        """).ToArrayAsync(w.Ct);
        return rows.Select(row=>DeviceCatalog.Profiles.Any(x=>(x.HikvisionPanel || x.DahuaPanel) && x.Vendor==row.Vendor && x.Model==row.Model)
            ? row with {Controllers=row.Count}:row).ToArray();
    }

    private static void MapAttendance(WebApplication app)
    {
        foreach (var devices in new[] { true, false })
        {
            var feature = devices ? "devices" : "attendance";
            var group = app.MapGroup("/api/v1/gym/" + feature).WithMetadata(new Realm(false)).RequireAuthorization(feature + ".view");
            group.MapGet("", (Guid branch, Guid? member, DateOnly? day, int? page, int? reviewPage,
                Guid? reviewDevice, DateOnly? reviewDay, IdentityStore store,
                RequestIdentity user, TimeProvider clock, CancellationToken ct) =>
                Run(store, user, clock, false, async (w, p, allowed) =>
                {
                    if (!allowed.Contains(branch) || p.Role == "Trainer") throw new AccessDenied();
                    if (page is < 1 or > 100000 || reviewPage is < 1 or > 100000) throw new InvalidInput();
                    var filterDevice = reviewDevice ?? Guid.Empty;
                    var filterDay = reviewDay?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "";
                    var rows = Activities(w).Where(x => x.Branch == branch);
                    rows = devices ? rows.Where(x => x.Kind == "register" || x.Kind == "edit" || x.Kind == "map" || x.Kind == "diagnose")
                        : rows.Where(x => x.Kind == "in" || x.Kind == "out" || x.Kind == "correct");
                    if (member.HasValue) rows = rows.Where(x => x.Member == member);
                    if (day.HasValue) rows = rows.Where(x => x.Day == day.Value);
                    var items = await rows.OrderByDescending(x => x.At).ThenBy(x => x.Operation)
                        .Skip(((page ?? 1) - 1) * 25).Take(25).ToArrayAsync(ct);
                    var today = DateOnly.FromDateTime(await LocalTime(w, clock.GetUtcNow()));
                    var selectedDay = day ?? today;
                    var zone = TimeZoneInfo.FindSystemTimeZoneById(await w.Db.Database.SqlQueryRaw<string>("""SELECT "Details_TimeZoneId" AS "Value" FROM public."Tenants" """).SingleAsync(ct));
                    var voids = Activities(w).Where(x => x.Branch == branch && x.Kind == "correct");
                    var corrections = (await voids.ToArrayAsync(ct)).Select(x => x.Decode().Input.Target).ToHashSet();
                    var visits = devices ? Array.Empty<ActivityResult>() :
                        (await rows.Where(x => x.Kind == "in" || x.Kind == "out").ToArrayAsync(ct))
                        .Select(x => x.Decode()).Where(x => x.Status is not ("Denied" or "Reentry") && !corrections.Contains(x.Input.Operation)).ToArray();
                    var entries = visits.Where(x => x.Input.Kind == "in").ToArray();
                    var daily = entries.Where(x => x.Day == selectedDay).ToArray();
                    var summary = new
                    {
                        selectedDay, checkIns = daily.Length, unique = daily.Select(x => x.Input.Member).Distinct().Count(),
                        checkOuts = visits.Count(x => x.Day == selectedDay && x.Input.Kind == "out"),
                        hours = daily.GroupBy(x => TimeZoneInfo.ConvertTime(x.At, zone).Hour).OrderBy(x => x.Key)
                            .Select(x => new { hour = x.Key, count = x.Count() }),
                        visits = entries.Length, last = entries.OrderByDescending(x => x.At).FirstOrDefault()?.At
                    };
                    var simulated = devices && p.Permissions.Contains("devices.configure") ?
                        await w.Db.Database.SqlQuery<int>($"""
                            SELECT count(*)::int AS "Value" FROM public.simulation_log WHERE branch={branch} AND kind='scan'
                            AND body->>'status'='1'
                            """).SingleAsync(ct) : (int?)null;
                    var receptions = devices && p.Permissions.Contains("devices.configure") ?
                        await w.Db.Database.SqlQuery<ReceptionRow>($"""
                            SELECT device AS "Device", recorded AS "Recorded",
                                   (body->>'receivedUtc')::timestamptz AS "Received",
                                   (body->>'eventUtc')::timestamptz AS "Occurred",
                                   body->'original'->>'wallTime' AS "WallTime"
                            FROM public.simulation_log WHERE tenant={w.Scope} AND branch={branch}
                            AND kind='scan' ORDER BY revision DESC LIMIT 25
                            """).ToArrayAsync(ct) : [];
                    var probes = devices && p.Permissions.Contains("devices.configure") ?
                        await w.Db.Database.SqlQuery<ProbeRow>($"""
                            SELECT device AS "Device",recorded AS "Received",(body->>'state')::int AS "State",
                            (body->>'durationMs')::float8 AS "Duration" FROM public.simulation_log
                            WHERE branch={branch} AND kind='result' ORDER BY revision DESC LIMIT 25
                            """).ToArrayAsync(ct) : [];
                    var review = devices && p.Permissions.Contains("devices.configure") ?
                        await w.Db.Database.SqlQuery<ReviewRow>($"""
                            SELECT s.installation AS "Installation", s.device AS "Device", s.operation AS "Operation",
                                   s.body->'original'->>'user' AS "Code", s.body->'original'->>'wallTime' AS "WallTime"
                            FROM public.simulation_log s
                            WHERE s.tenant={w.Scope} AND s.branch={branch} AND s.kind='scan' AND s.body->>'status'='1'
                              AND ({!reviewDevice.HasValue} OR s.device={filterDevice})
                              AND ({!reviewDay.HasValue} OR left(s.body->'original'->>'wallTime',10)={filterDay})
                              AND NOT EXISTS (SELECT FROM public.device_activity m WHERE m.tenant=s.tenant
                                AND m.branch=s.branch AND m.installation=s.installation AND m.device=s.device
                                AND m.kind='map' AND m.code=s.body->'original'->>'user')
                            ORDER BY s.revision DESC LIMIT 26 OFFSET {((reviewPage ?? 1)-1)*25}
                            """).ToArrayAsync(ct) : [];
                    return new { summary, simulated, probes, receptions, review = review.Take(25), moreReview = review.Length > 25,
                        total = await rows.CountAsync(ct), items = items.Select(x => x.Decode()) };
                }, ct, feature));

            group.MapPost("", (ActivityInput input, IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) =>
                Run(store, user, clock, true, async (w, p, allowed) =>
                {
                    var permission = devices ? "devices.configure" : input.Kind == "correct" || input.Override ? "attendance.update" : "attendance.create";
                    if (!allowed.Contains(input.Branch) || !p.Permissions.Contains(permission) ||
                        input.Override && p.Role != "GymOwner") throw new AccessDenied();
                    if (input.Operation == Guid.Empty || (devices ? input.Kind is not ("register" or "edit" or "map" or "diagnose")
                        : input.Kind is not ("in" or "out" or "correct"))) throw new InvalidInput();
                    await LockFees(w);
                    var previous = await Activities(w).SingleOrDefaultAsync(x => x.Operation == input.Operation, ct);
                    if (previous != null)
                    {
                        var prior = previous.Decode();
                        return prior.Actor == p.UserId && prior.Input == input ? prior : throw new DbUpdateConcurrencyException();
                    }
                    var now = clock.GetUtcNow();
                    var local = await LocalTime(w, now);
                    var today = DateOnly.FromDateTime(local);
                    var b = input.Branch;
                    string? decision = null;
                    string? number = null;
                    var status = "Recorded";
                    if (devices)
                    {
                        if (input.Installation is not Guid id || input.Override || input.Reason != null || input.Target != null)
                            throw new InvalidInput();
                        var active = await w.Db.Database.SqlQuery<Guid>($"""
                            SELECT i."Id" AS "Value" FROM public."Installations" i
                            JOIN public.installation_keys k ON k.tenant=i."TenantId" AND k.installation=i."Id"
                            WHERE i."TenantId"={w.Scope} AND i."BranchId"={b} AND i."Id"={id}
                            AND i."Status"=1 AND k.valid_until>{now}
                            """).ToArrayAsync(ct);
                        if (active.Length != 1) throw new AccessDenied();
                        if(input.Configuration?.MasterController is Guid master)
                        {
                            if(master==input.Device || master==input.Operation ||
                                !(await Panels(w,b)).Any(x=>x.Controller==master && x.Model=="DS-K2700" &&
                                    x.Installation==id && x.Enabled)) throw new AccessDenied();
                        }
                        if (input.Configuration is { Protocol: "TA Push" } push)
                        {
                            ValidateTerminal(push);
                            var identity = input.Device ?? input.Operation;
                            if (await w.Db.Database.SqlQuery<bool>($"""
                                SELECT EXISTS(SELECT FROM public.device_activity WHERE tenant={w.Scope}
                                  AND kind IN ('register','edit') AND coalesce(device,operation)<>{identity}
                                  AND upper(payload->'input'->'configuration'->>'serial')=upper({push.Serial!}))
                                  AS "Value"
                                """).SingleAsync(ct)) throw new DbUpdateConcurrencyException();
                        }
                        if (input.Kind is not ("diagnose" or "edit") && (input.Code is not { Length: > 0 and <= 32 } code ||
                            !code.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_'))) throw new InvalidInput();
                        if (input.Kind == "register")
                        {
                            if (input.Configuration == null || input.Device != null || input.Member != null ||
                                input.Code != input.Code?.ToUpperInvariant()) throw new InvalidInput();
                            ValidateTerminal(input.Configuration);
                            var plan = (await CommercialApi.Read(w, w.Scope, DateOnly.FromDateTime(now.UtcDateTime))).Single().Entitlement?.Plan;
                            if (plan == null || await Activities(w).CountAsync(x => x.Kind == "register", ct) >= plan.Devices) throw new AccessDenied();
                            status = "NotConfigured";
                        }
                        else
                        {
                            var device = await Activities(w).SingleOrDefaultAsync(x => x.Operation == input.Device && x.Kind == "register" && x.Branch == b, ct);
                            if (device?.Installation != id) throw new AccessDenied();
                            var edits = await Activities(w).Where(x => x.Kind == "edit" && x.Installation == id)
                                .OrderByDescending(x => x.Revision).ToArrayAsync(ct);
                            var current = edits.Select(x => x.Decode().Input).FirstOrDefault(x => x.Device == input.Device) ?? device.Decode().Input;
                            if (input.Kind == "edit")
                            {
                                if (current.Operation != input.Expected) throw new DbUpdateConcurrencyException();
                                if (input.Configuration == null || input.Code != null || input.Member != null) throw new InvalidInput();
                                if(current.Configuration is {} existing &&
                                    (existing.Model=="DS-K2700" || existing.MasterController!=input.Configuration.MasterController) &&
                                    (existing.Model!=input.Configuration.Model || existing.MasterController!=input.Configuration.MasterController))
                                    throw new DbUpdateConcurrencyException();
                                if(current.Configuration is {} priorPanel &&
                                    DeviceCatalog.Profiles.Any(x=>x.Model==priorPanel.Model && x.Vendor==priorPanel.Vendor && x.SupportsPlanning(priorPanel.Protocol)) &&
                                    (input.Configuration.Model!=priorPanel.Model || input.Configuration.Serial!=priorPanel.Serial ||
                                     input.Configuration.Protocol!=priorPanel.Protocol || input.Configuration.Vendor!=priorPanel.Vendor) &&
                                    await w.Db.Database.SqlQuery<bool>($"""
                                        SELECT EXISTS(SELECT FROM public.access_journal WHERE tenant={w.Scope}
                                        AND controller={input.Device} AND kind='policy') AS "Value"
                                        """).SingleAsync(ct)) throw new DbUpdateConcurrencyException();
                                if(current.Configuration is {} priorDevice &&
                                    (priorDevice.Model!=input.Configuration.Model || priorDevice.Vendor!=input.Configuration.Vendor ||
                                     priorDevice.Serial!=input.Configuration.Serial) &&
                                    await w.Db.Database.SqlQuery<bool>($"""
                                        SELECT EXISTS(SELECT FROM public.access_settings s JOIN public.device_activity m
                                          ON s.tenant=m.tenant AND s.mapping=m.operation
                                          WHERE s.tenant={w.Scope} AND s.branch={b} AND m.device={input.Device}
                                          AND s.kind='enrollment') AS "Value"
                                        """).SingleAsync(ct)) throw new DbUpdateConcurrencyException();
                                ValidateTerminal(input.Configuration);
                                status = input.Enabled ? "NotConfigured" : "Disabled";
                            }
                            else if (!current.Enabled || input.Configuration != null) throw new AccessDenied();
                            else if (input.Kind == "map") number = (await Get(w, input.Member ?? throw new InvalidInput(), [b])).Number;
                            else
                            {
                                if (input.Member != null || input.Code != null) throw new InvalidInput();
                                status = "Unsupported";
                            }
                        }
                    }
                    else
                    {
                        if (input.Member is not Guid member || input.Device != null || input.Installation != null ||
                            input.Configuration != null || input.Code != null || input.Override && input.Kind != "in") throw new InvalidInput();
                        MemberProfile.Field(input.Reason, 200, true);
                        number = (await Get(w, member, [b])).Number;
                        if (input.Kind == "correct")
                        {
                            if (!await Activities(w).AnyAsync(x => x.Operation == input.Target && x.Branch == b &&
                                x.Member == member && (x.Kind == "in" || x.Kind == "out"), ct)) throw new InvalidInput();
                            status = "Voided";
                        }
                        else if (input.Target != null) throw new InvalidInput();
                        else if (input.Kind == "in")
                        {
                            var account = await Get(w, member, [b]);
                            var balances = await Settled(w, b, member, today);
                            var periods = (await Events(w, b).ToArrayAsync(ct)).Select(x => x.Decode())
                                .Where(x => x.Member == member).Reverse().DistinctBy(x => x.Term!.Id).Select(x => x.Term!).ToArray();
                            var term = periods.FirstOrDefault(x => x.Status(today) == "Active") ?? periods.FirstOrDefault();
                            var check = term == null ? new MembershipEligibility(false, "no_membership") :
                                MembershipEligibility.Check(account, b, term, local, balances.TryGetValue(term.Id, out var balance) &&
                                (term.Plan.Settlement ?? new SettlementPolicy(0, 0, 0, 0)).Satisfied(balance, today));
                            decision = check.Reason;
                            if (!check.Allowed) status = input.Override ? "Overridden" : "Denied";
                            if (status!="Denied")
                            {
                                var visit=await CheckVisit(w,b,member,new(input.Operation,today,now));
                                if(visit!="eligible")
                                {
                                    decision=visit;
                                    status=visit=="reentry"?"Reentry":"Denied";
                                }
                            }
                        }
                    }
                    var result = new ActivityResult(input, p.UserId, now, today, status, decision, number);
                    var data = JsonSerializer.Serialize(result, Json);
                    await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO public.device_activity(tenant,branch,operation,kind,actor,at_utc,day,installation,device,member,target,code,payload)
                        VALUES({w.Scope},{b},{input.Operation},{input.Kind},{p.UserId},{now},{today},{input.Installation},
                          {input.Device},{input.Member},{input.Target},{input.Code},{data}::jsonb)
                        """, ct);
                    w.Record(feature + "." + input.Kind, input.Operation);
                    return result;
                }, ct, feature));
        }
    }
}
