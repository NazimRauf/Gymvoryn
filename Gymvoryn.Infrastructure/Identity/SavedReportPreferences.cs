using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record SavedReportCommand(string Name, string Type, Guid[] Branches, string DateRange,
    DateOnly? From, DateOnly? To, string Comparison, string Currency, string Format,
    JsonElement Parameters, int Version = 0);
internal sealed record SavedReportDelete(int Version);
internal sealed record SavedReportScheduleDelete(int Version);
internal sealed record SavedReportScheduleCommand(string Cadence, TimeOnly LocalTime, string TimeZone,
    int? Weekday, int? MonthDay, bool Enabled, int MaxAttempts = 3, int RetryMinutes = 5, int Version = 0);
internal sealed record SavedReportScheduleRow(Guid Id, Guid ReportId, string Cadence, TimeOnly LocalTime,
    string TimeZone, int? Weekday, int? MonthDay, bool Enabled, DateTimeOffset? Next,
    DateTimeOffset? Last, string Status, string? Failure, int Attempts, int MaxAttempts,
    int RetryMinutes, int Version);
internal sealed record SavedReportRow(Guid Id, Guid Account, string Name, string Type, Guid[] Branches,
    string DateRange, DateOnly? From, DateOnly? To, string Comparison, string Currency,
    string Format, string Parameters, int Version, DateTimeOffset Created, DateTimeOffset Updated);

internal static class SavedReportRules
{
    internal static readonly string[] Ranges =
        ["today", "yesterday", "this-week", "last-week", "this-month", "last-month",
         "this-quarter", "this-year", "last-year", "last-30-days", "custom"];
    internal static readonly string[] Comparisons =
        ["none", "previous-equivalent", "previous-month", "previous-year"];

    internal static SavedReportCommand Validate(SavedReportCommand input)
    {
        var name = input.Name?.Trim() ?? "";
        var parameters = NormalizeParameters(input.Parameters);
        if (name.Length is < 1 or > 80 || input.Type != "business" || input.Branches is not { Length: > 0 and <= 32 } ||
            input.Branches.Any(x => x == Guid.Empty) || input.Branches.Distinct().Count() != input.Branches.Length ||
            !Ranges.Contains(input.DateRange, StringComparer.Ordinal) ||
            !Comparisons.Contains(input.Comparison, StringComparer.Ordinal) ||
            input.Currency is not { Length: 3 } || !input.Currency.All(char.IsAsciiLetterUpper) ||
            input.Format is not ("csv" or "xlsx" or "pdf") || input.Version < 0)
            throw new InvalidInput();

        if (input.DateRange == "custom")
        {
            if (input.From is not { } from || input.To is not { } to || from > to || to.DayNumber - from.DayNumber >= 366)
                throw new InvalidInput();
        }
        else if (input.From is not null || input.To is not null) throw new InvalidInput();

        return input with { Name = name, Branches = input.Branches.Order().ToArray(), Parameters = parameters };
    }

    private static JsonElement NormalizeParameters(JsonElement parameters)
    {
        if (parameters.ValueKind != JsonValueKind.Object) throw new InvalidInput();
        var raw = parameters.GetRawText();
        if (raw.Length > 4096 || parameters.EnumerateObject().Any()) throw new InvalidInput();
        using var canonical = JsonDocument.Parse("{}");
        return canonical.RootElement.Clone();
    }

    internal static (DateOnly From, DateOnly To) Resolve(string range, DateOnly today, DateOnly? customFrom, DateOnly? customTo)
    {
        var month = new DateOnly(today.Year, today.Month, 1);
        var week = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var result = range switch
        {
            "today" => (From: today, To: today),
            "yesterday" => (From: today.AddDays(-1), To: today.AddDays(-1)),
            "this-week" => (From: week, To: today),
            "last-week" => (From: week.AddDays(-7), To: week.AddDays(-1)),
            "this-month" => (From: month, To: today),
            "last-month" => (From: month.AddMonths(-1), To: month.AddDays(-1)),
            "this-quarter" => (From: new DateOnly(today.Year, ((today.Month - 1) / 3) * 3 + 1, 1), To: today),
            "this-year" => (From: new DateOnly(today.Year, 1, 1), To: today),
            "last-year" => (From: new DateOnly(today.Year - 1, 1, 1), To: new DateOnly(today.Year - 1, 12, 31)),
            "last-30-days" => (From: today.AddDays(-29), To: today),
            "custom" when customFrom.HasValue && customTo.HasValue => (From: customFrom.Value, To: customTo.Value),
            _ => throw new InvalidInput()
        };
        if (result.To < result.From || result.To.DayNumber - result.From.DayNumber >= 366) throw new InvalidInput();
        return result;
    }
}

internal static class SavedReportScheduleRules
{
    internal static SavedReportScheduleCommand Validate(SavedReportScheduleCommand input)
    {
        if (input.Cadence is not ("daily" or "weekly" or "monthly") ||
            string.IsNullOrWhiteSpace(input.TimeZone) || input.TimeZone.Length > 80 ||
            input.MaxAttempts is < 1 or > 5 || input.RetryMinutes is < 1 or > 60 || input.Version < 0)
            throw new InvalidInput();
        try { _ = TimeZoneInfo.FindSystemTimeZoneById(input.TimeZone); }
        catch (TimeZoneNotFoundException) { throw new InvalidInput(); }
        catch (InvalidTimeZoneException) { throw new InvalidInput(); }
        if (input.Cadence == "daily" && (input.Weekday is not null || input.MonthDay is not null) ||
            input.Cadence == "weekly" && (input.Weekday is < 1 or > 7 || input.MonthDay is not null) ||
            input.Cadence == "monthly" && (input.Weekday is not null || input.MonthDay is < 1 or > 31))
            throw new InvalidInput();
        return input;
    }

    internal static DateTimeOffset Next(SavedReportScheduleCommand input, DateTimeOffset after)
    {
        input = Validate(input);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(input.TimeZone);
        var localAfter = TimeZoneInfo.ConvertTime(after, zone).DateTime;
        var day = DateOnly.FromDateTime(localAfter);
        for (var i = 0; i < 370; i++)
        {
            var candidateDay = day.AddDays(i);
            if (input.Cadence == "weekly" && ((int)candidateDay.DayOfWeek + 6) % 7 + 1 != input.Weekday) continue;
            if (input.Cadence == "monthly" && candidateDay.Day != Math.Min(input.MonthDay!.Value,
                    DateTime.DaysInMonth(candidateDay.Year, candidateDay.Month))) continue;
            var local = candidateDay.ToDateTime(input.LocalTime, DateTimeKind.Unspecified);
            if (local <= DateTime.SpecifyKind(localAfter, DateTimeKind.Unspecified)) continue;
            // A spring-forward gap has no valid wall clock instant. Move to the first valid minute.
            for (var minute = 0; minute <= 180 && zone.IsInvalidTime(local); minute++) local = local.AddMinutes(1);
            if (zone.IsInvalidTime(local)) continue;
            var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
            var result = new DateTimeOffset(local, offset).ToUniversalTime();
            if (result > after) return result;
        }
        throw new InvalidInput();
    }
}

internal static partial class MemberApi
{
    private static void MapSavedReportPreferences(WebApplication app)
    {
        var root = "/api/v1/gym/reports/saved";
        app.MapGet(root, (int? page, IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) =>
            Run<object>(store, user, clock, false, async (w, p, allowed) =>
            {
                if (!p.Permissions.Contains("reports.view")) throw new AccessDenied();
                if (page is < 1 or > 10000) throw new InvalidInput();
                var offset = ((page ?? 1) - 1) * 50;
                var total = await w.Db.Database.SqlQuery<int>($"""
                    SELECT count(*)::int AS "Value" FROM public.report_preferences
                    WHERE tenant={w.Scope} AND account={p.UserId} AND branch_ids <@ {allowed} AND deleted_at IS NULL
                    """).SingleAsync(ct);
                var rows = await w.Db.Database.SqlQuery<SavedReportRow>($"""
                    SELECT id AS "Id",account AS "Account",name AS "Name",report_type AS "Type",
                        branch_ids AS "Branches",date_range AS "DateRange",from_day AS "From",to_day AS "To",
                        comparison AS "Comparison",currency AS "Currency",output_format AS "Format",
                        parameters::text AS "Parameters",version AS "Version",created_at AS "Created",updated_at AS "Updated"
                    FROM public.report_preferences WHERE tenant={w.Scope} AND account={p.UserId}
                        AND branch_ids <@ {allowed} AND deleted_at IS NULL
                    ORDER BY updated_at DESC,id LIMIT 50 OFFSET {offset}
                    """).ToArrayAsync(ct);
                return new { total, page = page ?? 1, pageSize = 50, items = rows };
            }, ct, "reports"));

        app.MapPost(root, (SavedReportCommand input, IdentityStore store, RequestIdentity user,
            TimeProvider clock, CancellationToken ct) => Run<IResult>(store, user, clock, true, async (w, p, allowed) =>
            {
                if (!p.Permissions.Contains("reports.view")) throw new AccessDenied();
                var value = SavedReportRules.Validate(input);
                if (value.Version != 0 || value.Branches.Any(x => !allowed.Contains(x))) throw new AccessDenied();
                var id = Guid.NewGuid();
                var parameters = value.Parameters.GetRawText();
                await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO public.report_preferences(tenant,id,account,name,report_type,branch_ids,date_range,
                        from_day,to_day,comparison,currency,output_format,parameters)
                    VALUES({w.Scope},{id},{p.UserId},{value.Name},{value.Type},{value.Branches},{value.DateRange},
                        {value.From},{value.To},{value.Comparison},{value.Currency},{value.Format},{parameters}::jsonb)
                    """, ct);
                w.Record("reports.preference.create", id);
                return Results.Created($"{root}/{id}", new { id, version = 1 });
            }, ct, "reports"));

        app.MapPost(root + "/{id:guid}", (Guid id, SavedReportCommand input, IdentityStore store,
            RequestIdentity user, TimeProvider clock, CancellationToken ct) => Run<IResult>(store, user, clock, true,
            async (w, p, allowed) =>
            {
                if (!p.Permissions.Contains("reports.view")) throw new AccessDenied();
                var value = SavedReportRules.Validate(input);
                if (id == Guid.Empty || value.Version < 1 || value.Branches.Any(x => !allowed.Contains(x))) throw new AccessDenied();
                var parameters = value.Parameters.GetRawText();
                var changed = await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public.report_preferences SET name={value.Name},report_type={value.Type},branch_ids={value.Branches},
                        date_range={value.DateRange},from_day={value.From},to_day={value.To},comparison={value.Comparison},
                        currency={value.Currency},output_format={value.Format},parameters={parameters}::jsonb,
                        version=version+1,updated_at=clock_timestamp()
                    WHERE tenant={w.Scope} AND id={id} AND account={p.UserId} AND version={value.Version}
                        AND branch_ids <@ {allowed} AND deleted_at IS NULL
                    """, ct);
                if (changed != 1) throw new DbUpdateConcurrencyException();
                w.Record("reports.preference.update", id);
                return Results.Ok(new { id, version = value.Version + 1 });
            }, ct, "reports"));

        app.MapPost(root + "/{id:guid}/delete", (Guid id, SavedReportDelete input, IdentityStore store,
            RequestIdentity user, TimeProvider clock, CancellationToken ct) => Run<IResult>(store, user, clock, true,
            async (w, p, allowed) =>
            {
                if (!p.Permissions.Contains("reports.view") || id == Guid.Empty || input.Version < 1) throw new AccessDenied();
                await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public.report_schedules SET enabled=false,next_at=NULL,deleted_at=clock_timestamp(),
                        last_status='cancelled',version=version+1,updated_at=clock_timestamp()
                    WHERE tenant={w.Scope} AND report_id={id} AND account={p.UserId} AND deleted_at IS NULL;
                    """, ct);
                var changed = await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public.report_preferences SET deleted_at=clock_timestamp(),version=version+1,
                        updated_at=clock_timestamp() WHERE tenant={w.Scope} AND id={id} AND account={p.UserId}
                        AND version={input.Version} AND branch_ids <@ {allowed} AND deleted_at IS NULL
                    """, ct);
                if (changed != 1) throw new DbUpdateConcurrencyException();
                w.Record("reports.preference.delete", id);
                return Results.NoContent();
            }, ct, "reports"));

        app.MapGet(root + "/{id:guid}/execute", (Guid id, IdentityStore store, RequestIdentity user,
            TimeProvider clock, CancellationToken ct) => Run<IResult>(store, user, clock, false, async (w, p, allowed) =>
            {
                if (!p.Permissions.Contains("reports.view") || !p.Permissions.Contains("reports.export"))
                    throw new AccessDenied();
                var saved = await w.Db.Database.SqlQuery<SavedReportRow>($"""
                    SELECT id AS "Id",account AS "Account",name AS "Name",report_type AS "Type",
                        branch_ids AS "Branches",date_range AS "DateRange",from_day AS "From",to_day AS "To",
                        comparison AS "Comparison",currency AS "Currency",output_format AS "Format",
                        parameters::text AS "Parameters",version AS "Version",created_at AS "Created",updated_at AS "Updated"
                    FROM public.report_preferences WHERE tenant={w.Scope} AND id={id} AND account={p.UserId}
                        AND branch_ids <@ {allowed} AND deleted_at IS NULL
                    """).SingleOrDefaultAsync(ct) ?? throw new AccessDenied();
                if (saved.Type != "business" || saved.Branches is not { Length: > 0 and <= 32 } ||
                    saved.Branches.Distinct().Count() != saved.Branches.Length || saved.Branches.Any(x => !allowed.Contains(x)))
                    throw new AccessDenied();
                string resource;
                if(saved.Branches.Length==1)
                {
                    var zoneId=await w.Db.Database.SqlQuery<string>($"""
                        SELECT coalesce(nullif(time_zone_id,''),t."Details_TimeZoneId") AS "Value"
                        FROM public."Tenants" t JOIN public."Branches" b ON b."TenantId"=t."Id"
                        WHERE t."Id"={w.Scope} AND b."Id"={saved.Branches[0]}
                        """).SingleAsync(ct);
                    var zone=TimeZoneInfo.FindSystemTimeZoneById(zoneId);
                    var today=DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(),zone).DateTime);
                    var range=SavedReportRules.Resolve(saved.DateRange,today,saved.From,saved.To);
                    resource=$"gym/reports?branch={saved.Branches[0]}&from={range.From:yyyy-MM-dd}&to={range.To:yyyy-MM-dd}";
                }
                else
                {
                    resource="gym/reports/branches?"+string.Join("&",saved.Branches.Select(x=>$"branches={x:D}"))+
                        $"&dateRange={Uri.EscapeDataString(saved.DateRange)}";
                    if(saved.DateRange=="custom") resource+=$"&from={saved.From:yyyy-MM-dd}&to={saved.To:yyyy-MM-dd}";
                }
                resource+=$"&currency={saved.Currency}&comparison={saved.Comparison}&export=true&format={saved.Format}";
                w.Record("reports.preference.execute", id);
                return Results.Ok(new { url = resource, saved.Name, saved.Comparison,
                    comparisonRequested = saved.Comparison != "none" });
            }, ct, "reports"));

        app.MapGet(root + "/{id:guid}/schedule", (Guid id, IdentityStore store, RequestIdentity user,
            TimeProvider clock, ReportWorkerAvailability worker, CancellationToken ct) => Run<object>(store, user, clock, false, async (w, p, allowed) =>
            {
                if (!p.Permissions.Contains("reports.view") || id == Guid.Empty) throw new AccessDenied();
                var row = await w.Db.Database.SqlQuery<SavedReportScheduleRow>($"""
                    SELECT id AS "Id",report_id AS "ReportId",cadence AS "Cadence",local_time AS "LocalTime",
                        timezone AS "TimeZone",iso_weekday AS "Weekday",month_day AS "MonthDay",enabled AS "Enabled",
                        next_at AS "Next",last_at AS "Last",last_status AS "Status",failure_reason AS "Failure",
                        attempts AS "Attempts",max_attempts AS "MaxAttempts",retry_minutes AS "RetryMinutes",version AS "Version"
                    FROM public.report_schedules WHERE tenant={w.Scope} AND report_id={id} AND account={p.UserId}
                        AND deleted_at IS NULL AND EXISTS(SELECT FROM public.report_preferences r
                            WHERE r.tenant={w.Scope} AND r.id=report_id AND r.account={p.UserId} AND r.branch_ids <@ {allowed})
                    """).SingleOrDefaultAsync(ct);
                return new { schedule = row, automaticDelivery = false,
                    execution = worker.Enabled ? "hosted-worker" : "unavailable",
                    executionReason = worker.Reason, externalDelivery = "unavailable" };
            }, ct, "reports"));

        app.MapPost(root + "/{id:guid}/schedule", (Guid id, SavedReportScheduleCommand input,
            IdentityStore store, RequestIdentity user, TimeProvider clock, ReportWorkerAvailability worker, CancellationToken ct) =>
            Run<IResult>(store, user, clock, true, async (w, p, allowed) =>
            {
                if (!worker.Enabled) return Results.Problem(statusCode: 503, title: "Scheduled report execution unavailable",
                    extensions: new Dictionary<string, object?> { ["reason"] = worker.Reason });
                if (!p.Permissions.Contains("reports.view") || !p.Permissions.Contains("reports.export") || id == Guid.Empty) throw new AccessDenied();
                var value = SavedReportScheduleRules.Validate(input);
                var report = await w.Db.Database.SqlQuery<Guid>($"""
                    SELECT id AS "Value" FROM public.report_preferences WHERE tenant={w.Scope} AND id={id}
                        AND account={p.UserId} AND branch_ids <@ {allowed} AND deleted_at IS NULL
                    """).SingleOrDefaultAsync(ct);
                if (report == Guid.Empty) throw new AccessDenied();
                var next = value.Enabled ? SavedReportScheduleRules.Next(value, clock.GetUtcNow()) : (DateTimeOffset?)null;
                if (value.Version == 0)
                {
                    var scheduleId = Guid.NewGuid();
                    await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO public.report_schedules(tenant,id,report_id,account,cadence,local_time,timezone,
                            iso_weekday,month_day,enabled,next_at,max_attempts,retry_minutes)
                        VALUES({w.Scope},{scheduleId},{id},{p.UserId},{value.Cadence},{value.LocalTime},{value.TimeZone},
                            {value.Weekday},{value.MonthDay},{value.Enabled},{next},{value.MaxAttempts},{value.RetryMinutes})
                        """, ct);
                    w.Record("reports.schedule.create", scheduleId);
                    return Results.Created($"{root}/{id}/schedule", new { id = scheduleId, version = 1, next });
                }
                if (value.Version < 1) throw new InvalidInput();
                var changed = await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public.report_schedules SET cadence={value.Cadence},local_time={value.LocalTime},timezone={value.TimeZone},
                        iso_weekday={value.Weekday},month_day={value.MonthDay},enabled={value.Enabled},next_at={next},
                        max_attempts={value.MaxAttempts},retry_minutes={value.RetryMinutes},attempts=0,last_status='scheduled',
                        failure_reason=NULL,version=version+1,updated_at=clock_timestamp()
                    WHERE tenant={w.Scope} AND report_id={id} AND account={p.UserId} AND version={value.Version}
                        AND deleted_at IS NULL
                    """, ct);
                if (changed != 1) throw new DbUpdateConcurrencyException();
                w.Record("reports.schedule.update", id);
                return Results.Ok(new { id, version = value.Version + 1, next });
            }, ct, "reports"));

        app.MapPost(root + "/{id:guid}/schedule/delete", (Guid id, SavedReportScheduleDelete input,
            IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) =>
            Run<IResult>(store, user, clock, true, async (w, p, allowed) =>
            {
                if (!p.Permissions.Contains("reports.view") || !p.Permissions.Contains("reports.export") || id == Guid.Empty || input.Version < 1)
                    throw new AccessDenied();
                var changed = await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public.report_schedules SET enabled=false,next_at=NULL,deleted_at=clock_timestamp(),
                        last_status='cancelled',failure_reason=NULL,version=version+1,updated_at=clock_timestamp()
                    WHERE tenant={w.Scope} AND report_id={id} AND account={p.UserId} AND version={input.Version}
                        AND deleted_at IS NULL AND EXISTS(SELECT FROM public.report_preferences r
                            WHERE r.tenant={w.Scope} AND r.id=report_id AND r.account={p.UserId}
                                AND r.branch_ids <@ {allowed} AND r.deleted_at IS NULL)
                    """, ct);
                if (changed != 1) throw new DbUpdateConcurrencyException();
                w.Record("reports.schedule.delete", id);
                return Results.NoContent();
            }, ct, "reports"));
    }
}
