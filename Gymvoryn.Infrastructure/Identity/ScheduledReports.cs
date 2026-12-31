using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gymvoryn.Application.Reporting;
using Gymvoryn.Application.Security;
using Gymvoryn.Domain.Members;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Gymvoryn.Infrastructure.Persistence;
using ClosedXML.Excel;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record ScheduledReportJob(Guid Tenant, Guid Run, Guid Schedule, Guid Report, Guid Account,
    Guid[] Branches,BranchReportingWindow[] BranchWindows,Guid Branch,DateTimeOffset DueAt,
    int ScheduleVersion,int ReportVersion,DateOnly From,DateOnly To,string DateRange,string Currency,
    string Format, string Comparison, int Attempts, Guid Lease);
internal sealed record DueSchedule(Guid Id, Guid Report, Guid Account, DateTimeOffset DueAt, int Version,
    int ReportVersion,string Cadence, TimeOnly LocalTime, string TimeZone, int? Weekday, int? MonthDay,
    Guid[] Branches, string DateRange, DateOnly? From, DateOnly? To, string Currency, string Format,
    string Comparison, string Parameters);
internal sealed record RetryReport(Guid Id, Guid Schedule, Guid Report, Guid Account, Guid[] Branches, Guid Branch,
    DateTimeOffset DueAt, int ScheduleVersion,int ReportVersion,DateOnly From, DateOnly To,string Parameters,
    string Currency,string Format,string Comparison,int Attempts);
internal sealed record GeneratedScheduledReport(byte[] Bytes, string ContentType, string FileName, bool ContainsFinancialData);
internal sealed record ReportRunView(Guid Id, Guid Schedule, Guid Report, Guid Account, Guid Branch,
    DateTimeOffset DueAt, string State, DateOnly From, DateOnly To, string Currency, string Format,
    string? Failure, int Attempts, DateTimeOffset CreatedAt, DateTimeOffset? GeneratedAt,
    long? FileSize, DateTimeOffset? ExpiresAt, bool ContainsFinancialData);
internal sealed record ReportRunDelete(Guid Version);
internal sealed record ReportWorkerAccount(bool Active, DateTimeOffset? LockedUntil, string Role, Guid? CustomId);

internal sealed class ScheduledReportWorker(IServiceScopeFactory scopes, TimeProvider clock,
    IDataProtectionProvider protection, ILogger<ScheduledReportWorker> log) : BackgroundService
{
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ExecutionLimit = TimeSpan.FromMinutes(2);
    private const int ArtifactCleanupBatchSize = 100;
    private readonly IDataProtector _protector = protection.CreateProtector("Gymvoryn.ScheduledReportArtifact.v1");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var didWork = false;
            try
            {
                using var scope = scopes.CreateScope();
                var store = scope.ServiceProvider.GetRequiredService<IdentityStore>();
                var tenants = await store.Run(Guid.Empty, Guid.NewGuid(), w => w.Db.Database.SqlQuery<Guid>($"""
                    SELECT "Id" AS "Value" FROM public."Tenants" ORDER BY "Id"
                    """).ToArrayAsync(w.Ct), stoppingToken);
                foreach (var tenant in tenants)
                {
                    for (var count = 0; count < 16 && !stoppingToken.IsCancellationRequested; count++)
                    {
                        var job = await Claim(store, tenant, stoppingToken);
                        if (job is null) break;
                        didWork = true;
                        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                        deadline.CancelAfter(ExecutionLimit);
                        try { await Execute(store, job, deadline.Token); }
                        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                        {
                            await FailBestEffort(store, job, "execution_cancelled", stoppingToken);
                            return;
                        }
                        catch (OperationCanceledException)
                        {
                            await FailBestEffort(store, job, "execution_timeout", stoppingToken);
                        }
                        catch (ReportExecutionRejected ex)
                        {
                            await FailBestEffort(store, job, ex.Code, stoppingToken, permanent: true);
                        }
                        catch (Exception ex)
                        {
                            // Do not persist or log exception text; providers may include SQL or user data.
                            log.LogWarning("Scheduled report failed. Tenant {Tenant} run {Run} category {Category}",
                                tenant, job.Run, ex.GetType().Name);
                            await FailBestEffort(store, job, "report_execution_failed", stoppingToken);
                        }
                    }
                    await ExpireArtifacts(store, tenant, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                log.LogWarning("Scheduled report scan unavailable. Error category {Category}", ex.GetType().Name);
            }
            await Task.Delay(didWork ? TimeSpan.FromSeconds(1) : TimeSpan.FromSeconds(15), stoppingToken);
        }
    }

    private async Task<ScheduledReportJob?> Claim(IdentityStore store, Guid tenant, CancellationToken ct) =>
        await store.RunReportWorker<ScheduledReportJob?>(tenant, Guid.NewGuid(), async w =>
        {
            if (!await w.ActiveTenant()) return null;
            var now = clock.GetUtcNow();
            await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public.report_runs r SET state='failed',next_attempt_at=NULL,failure_reason='schedule_revoked'
                WHERE r.tenant={tenant} AND r.state='retry_wait' AND EXISTS(
                    SELECT FROM public.report_schedules s WHERE s.tenant=r.tenant AND s.id=r.schedule_id
                      AND (NOT s.enabled OR s.deleted_at IS NOT NULL OR s.version<>r.schedule_version))
                """,w.Ct);
            var expired = await w.Db.Database.SqlQuery<ReportRunView>($"""
                SELECT id AS "Id",schedule_id AS "Schedule",report_id AS "Report",account AS "Account",
                    branch AS "Branch",due_at AS "DueAt",state AS "State",from_day AS "From",to_day AS "To",
                    currency AS "Currency",output_format AS "Format",failure_reason AS "Failure",attempts AS "Attempts",
                    created_at AS "CreatedAt",generated_at AS "GeneratedAt",file_size AS "FileSize",
                    expires_at AS "ExpiresAt",contains_financial_data AS "ContainsFinancialData"
                FROM public.report_runs WHERE tenant={tenant} AND state='running' AND lease_until<={now}
                ORDER BY lease_until,id LIMIT 1 FOR UPDATE SKIP LOCKED
                """).SingleOrDefaultAsync(w.Ct);
            if (expired is not null)
            {
                var retryMinutes = await w.Db.Database.SqlQuery<int>($"""
                    SELECT retry_minutes::int AS "Value" FROM public.report_schedules
                    WHERE tenant={tenant} AND id={expired.Schedule}
                    """).SingleOrDefaultAsync(w.Ct);
                var maxAttempts = await w.Db.Database.SqlQuery<int>($"""
                    SELECT max_attempts::int AS "Value" FROM public.report_schedules
                    WHERE tenant={tenant} AND id={expired.Schedule}
                    """).SingleOrDefaultAsync(w.Ct);
                if (!ReportRetryPolicy.ShouldRetry(maxAttempts,expired.Attempts))
                {
                    await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE public.report_runs SET state='failed',lease_token=NULL,lease_until=NULL,
                            next_attempt_at=NULL,failure_reason='retry_exhausted'
                        WHERE tenant={tenant} AND id={expired.Id} AND state='running'
                        """, w.Ct);
                    await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE public.report_schedules SET last_status='retry-exhausted',failure_reason='retry_exhausted',
                            updated_at=clock_timestamp() WHERE tenant={tenant} AND id={expired.Schedule}
                        """, w.Ct);
                }
                else
                {
                    var delay = ReportRetryPolicy.Delay(retryMinutes, expired.Attempts);
                    await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE public.report_runs SET state='retry_wait',lease_token=NULL,lease_until=NULL,
                            next_attempt_at={now + delay},failure_reason='worker_lease_expired'
                        WHERE tenant={tenant} AND id={expired.Id} AND state='running'
                        """, w.Ct);
                    await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE public.report_schedules SET last_status='retry-pending',failure_reason='worker_lease_expired',
                            updated_at=clock_timestamp() WHERE tenant={tenant} AND id={expired.Schedule}
                        """, w.Ct);
                }
            }

            var retry = await w.Db.Database.SqlQuery<RetryReport>($"""
                SELECT id AS "Id",schedule_id AS "Schedule",report_id AS "Report",account AS "Account",
                    branch AS "Branch",coalesce((SELECT array_agg(v::uuid ORDER BY v::uuid) FROM jsonb_array_elements_text(parameters->'branches') AS b(v)),ARRAY[branch]::uuid[]) AS "Branches",
                    due_at AS "DueAt",schedule_version AS "ScheduleVersion",coalesce((parameters->>'reportVersion')::int,0) AS "ReportVersion",from_day AS "From",
                    to_day AS "To",parameters::text AS "Parameters",currency AS "Currency",output_format AS "Format",
                    coalesce(parameters->>'comparison','none') AS "Comparison",attempts AS "Attempts"
                FROM public.report_runs WHERE tenant={tenant} AND state='retry_wait' AND next_attempt_at<={now}
                ORDER BY next_attempt_at,id LIMIT 1 FOR UPDATE SKIP LOCKED
                """).SingleOrDefaultAsync(w.Ct);
            if (retry is not null)
            {
                var lease = Guid.NewGuid();
                var updated = await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public.report_runs SET state='running',attempts=attempts+1,lease_token={lease},
                        lease_until={now + Lease},next_attempt_at=NULL,failure_reason=NULL
                    WHERE tenant={tenant} AND id={retry.Id} AND state='retry_wait'
                    """, w.Ct);
                if (updated != 1) return null;
                await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public.report_schedules SET last_status='running',last_at={now},attempts=attempts+1,
                        updated_at=clock_timestamp()
                    WHERE tenant={tenant} AND id={retry.Schedule}
                    """, w.Ct);
                var retryWindows=ReadBranchWindowSnapshot(retry.Parameters,retry.Branches,retry.From,retry.To,retry.Comparison);
                return new(tenant,retry.Id,retry.Schedule,retry.Report,retry.Account,retry.Branches,retryWindows,retry.Branch,retry.DueAt,
                    retry.ScheduleVersion,retry.ReportVersion,retry.From,retry.To,
                    ReadDateRange(retry.Parameters),retry.Currency,retry.Format,retry.Comparison,retry.Attempts+1,lease);
            }

            var due = await w.Db.Database.SqlQuery<DueSchedule>($"""
                SELECT s.id AS "Id",s.report_id AS "Report",s.account AS "Account",s.next_at AS "DueAt",
                    s.version AS "Version",s.cadence AS "Cadence",s.local_time AS "LocalTime",s.timezone AS "TimeZone",
                    s.iso_weekday AS "Weekday",s.month_day AS "MonthDay",r.version AS "ReportVersion",r.branch_ids AS "Branches",
                    r.date_range AS "DateRange",r.from_day AS "From",r.to_day AS "To",r.currency AS "Currency",
                    r.output_format AS "Format",r.comparison AS "Comparison",r.parameters::text AS "Parameters"
                FROM public.report_schedules s JOIN public.report_preferences r
                  ON r.tenant=s.tenant AND r.id=s.report_id AND r.account=s.account
                WHERE s.tenant={tenant} AND s.enabled AND s.deleted_at IS NULL AND s.next_at<={now}
                  AND r.deleted_at IS NULL
                ORDER BY s.next_at,s.id LIMIT 1 FOR UPDATE OF s SKIP LOCKED
                """).SingleOrDefaultAsync(w.Ct);
            if (due is null) return null;
            if (due.Branches is not { Length: > 0 and <= 32 } || due.Branches.Distinct().Count()!=due.Branches.Length)
                throw new InvalidDataException("Saved report branch scope is invalid.");
            if (!ScheduledReportFormatRules.IsSupported(due.Format))
                throw new InvalidDataException("Unsupported stored report format.");
            var tenantZoneId=await w.Db.Database.SqlQuery<string>($"""
                SELECT "Details_TimeZoneId" AS "Value" FROM public."Tenants" WHERE "Id"={tenant}
                """).SingleAsync(w.Ct);
            var branchZones=await w.Db.Database.SqlQuery<ReportBranchTimeZone>($"""
                SELECT "Id" AS "Branch",time_zone_id AS "TimeZoneId" FROM public."Branches"
                WHERE "TenantId"={tenant} AND "Id"=ANY({due.Branches}) AND "Status"=1
                """).ToArrayAsync(w.Ct);
            if(branchZones.Length!=due.Branches.Length) throw new ReportExecutionRejected("branch_scope_unavailable");
            Func<DateOnly,(DateOnly From,DateOnly To)>? resolveSavedRange=due.DateRange is "custom"
                ? null : today=>SavedReportRules.Resolve(due.DateRange,today,null,null);
            var branchWindows=BranchReportingWindowBuilder.Build(branchZones,tenantZoneId,due.From,due.To,
                now,due.Comparison,resolveSavedRange).ToArray();
            var range=new AnalyticsRange(branchWindows.Min(x=>x.Current.From),branchWindows.Max(x=>x.Current.To));
            var runId = Guid.NewGuid();
            var leaseToken = Guid.NewGuid();
            var runParameters=JsonSerializer.Serialize(new
            {
                comparison=due.Comparison,branches=due.Branches,reportVersion=due.ReportVersion,dateRange=due.DateRange,
                branchWindows
            },JsonSerializerOptions.Web);
            // Coalesce missed occurrences after an outage into one catch-up run, then resume from now.
            var next = SavedReportScheduleRules.Next(new(due.Cadence,due.LocalTime,due.TimeZone,due.Weekday,due.MonthDay,true),now);
            await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.report_runs(tenant,id,schedule_id,report_id,account,branch,due_at,state,
                    from_day,to_day,currency,output_format,schedule_version,attempts,lease_token,lease_until,parameters)
                VALUES({tenant},{runId},{due.Id},{due.Report},{due.Account},{due.Branches[0]},{due.DueAt},'running',
                    {range.From},{range.To},{due.Currency},{due.Format},{due.Version},1,{leaseToken},{now + Lease},
                    {runParameters}::jsonb)
                """, w.Ct);
            var advanced = await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public.report_schedules SET next_at={next},last_at={now},last_status='running',
                    failure_reason=NULL,attempts=1,updated_at=clock_timestamp()
                WHERE tenant={tenant} AND id={due.Id} AND version={due.Version} AND enabled AND deleted_at IS NULL
                """, w.Ct);
            if (advanced != 1) throw new DbUpdateConcurrencyException();
            return new(tenant,runId,due.Id,due.Report,due.Account,due.Branches,branchWindows,due.Branches[0],due.DueAt,
                due.Version,due.ReportVersion,range.From,range.To,due.DateRange,due.Currency,due.Format,due.Comparison,1,leaseToken);
        },ct);

    private static string ReadDateRange(string parameters)
    {
        using var json=JsonDocument.Parse(parameters);
        return json.RootElement.TryGetProperty("dateRange",out var range)&&range.ValueKind==JsonValueKind.String
            ? range.GetString()! : "custom";
    }

    private static BranchReportingWindow[] ReadBranchWindowSnapshot(string parameters,Guid[] branches,
        DateOnly from,DateOnly to,string comparison)
    {
        using var json=JsonDocument.Parse(parameters);
        if(json.RootElement.TryGetProperty("branchWindows",out var windowsElement))
        {
            var windows=windowsElement.Deserialize<BranchReportingWindow[]>(JsonSerializerOptions.Web);
            if(windows is { Length: >0 and <=32 } && windows.Select(x=>x.Branch).Distinct().Count()==windows.Length &&
                windows.Select(x=>x.Branch).Order().SequenceEqual(branches.Order())) return windows;
            throw new InvalidDataException("Stored branch calendar snapshot is invalid.");
        }
        // Pre-snapshot runs keep their original shared date bounds when retried.
        var current=new AnalyticsRange(from,to);
        var (previous,reason)=ReportComparisonBuilder.Resolve(current,comparison);
        return branches.Select(branch=>new BranchReportingWindow(branch,"UTC",current,previous,reason)).ToArray();
    }

    private async Task Execute(IdentityStore store, ScheduledReportJob job, CancellationToken ct)
    {
        await store.RunReportWorker(job.Tenant, job.Run, async w =>
        {
            if (!await w.ActiveTenant()) throw new ReportExecutionRejected("tenant_unavailable");
            var schedule = await w.Db.Database.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT FROM public.report_schedules s JOIN public.report_preferences r
                  ON r.tenant=s.tenant AND r.id=s.report_id AND r.account=s.account
                WHERE s.tenant={job.Tenant} AND s.id={job.Schedule} AND s.report_id={job.Report}
                  AND s.account={job.Account} AND s.version={job.ScheduleVersion} AND s.enabled
                  AND s.deleted_at IS NULL AND r.deleted_at IS NULL AND r.branch_ids={job.Branches})
                AS "Value"
                """).SingleAsync(w.Ct);
            if (!schedule) throw new ReportExecutionRejected("schedule_or_report_revoked");
            var account = await w.Db.Database.SqlQuery<ReportWorkerAccount>($"""
                SELECT "Active" AS "Active","LockedUntil" AS "LockedUntil","Role" AS "Role","CustomId" AS "CustomId"
                FROM public."Accounts" WHERE "ScopeId"={job.Tenant} AND "Id"={job.Account} FOR SHARE
                """).SingleOrDefaultAsync(w.Ct);
            if (account is null || !account.Active || account.LockedUntil > clock.GetUtcNow())
                throw new ReportExecutionRejected("account_unavailable");
            var customGrants = account.CustomId is Guid custom
                ? await w.Db.Database.SqlQuery<string[]>($"""
                    SELECT "Grants" AS "Value" FROM public."CustomRoles"
                    WHERE "ScopeId"={job.Tenant} AND "Id"={custom}
                    """).SingleOrDefaultAsync(w.Ct)
                : null;
            var permissions = account.CustomId.HasValue
                ? customGrants?.Where(AccessRules.CanDelegate).ToArray() ?? []
                : AccessRules.Grants(account.Role);
            var branches = await w.Branches();
            if (account.Role != "GymOwner")
            {
                var granted = await w.Db.Set<BranchGrant>().Where(x=>x.ScopeId==job.Tenant && x.UserId==job.Account && x.Enabled)
                    .Select(x=>x.BranchId).ToArrayAsync(w.Ct);
                branches = branches.Intersect(granted).ToArray();
            }
            if (job.Branches.Length is <1 or >32 || job.Branches.Any(x=>!branches.Contains(x))) throw new ReportExecutionRejected("branch_access_revoked");
            if (!permissions.Contains("reports.view") || !permissions.Contains("reports.export"))
                throw new ReportExecutionRejected("report_permission_revoked");
            var license = LicenseApi.Policy(await LicenseApi.Load(w,job.Tenant));
            var commercial = (await CommercialApi.Read(w,job.Tenant,DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))).Single();
            if (license?.Features.Contains("reports") != true || commercial.Entitlement?.Plan.Features.Contains("reports") != true)
                throw new ReportExecutionRejected("report_entitlement_unavailable");

            var financialPermission = permissions.Contains("finance.reports");
            var generated = await ScheduledBusinessReportGenerator.Generate(w,job,permissions,financialPermission,clock.GetUtcNow(),ct);
            if (generated.Bytes.Length is < 1 or > 8*1024*1024) throw new ReportExecutionRejected("artifact_size_limit");
            // Revalidate live ownership and grants after potentially expensive generation and before publication.
            var latest = await w.Db.Database.SqlQuery<ReportWorkerAccount>($"""
                SELECT "Active" AS "Active","LockedUntil" AS "LockedUntil","Role" AS "Role","CustomId" AS "CustomId"
                FROM public."Accounts" WHERE "ScopeId"={job.Tenant} AND "Id"={job.Account} FOR SHARE
                """).SingleOrDefaultAsync(w.Ct);
            if (latest is null || !latest.Active || latest.LockedUntil > clock.GetUtcNow())
                throw new ReportExecutionRejected("account_revoked_during_execution");
            var latestCustom = latest.CustomId is Guid latestCustomId
                ? await w.Db.Database.SqlQuery<string[]>($"""
                    SELECT "Grants" AS "Value" FROM public."CustomRoles"
                    WHERE "ScopeId"={job.Tenant} AND "Id"={latestCustomId} FOR SHARE
                    """).SingleOrDefaultAsync(w.Ct)
                : null;
            var latestPermissions = latest.CustomId.HasValue
                ? latestCustom?.Where(AccessRules.CanDelegate).ToArray() ?? []
                : AccessRules.Grants(latest.Role);
            if (!latestPermissions.Contains("reports.view") || !latestPermissions.Contains("reports.export") ||
                generated.ContainsFinancialData && !latestPermissions.Contains("finance.reports"))
                throw new ReportExecutionRejected("report_permission_revoked_during_execution");
            var tenantStillActive = await w.ActiveTenant();
            var latestBranches = await w.Db.Database.SqlQuery<Guid>($"""
                SELECT "Id" AS "Value" FROM public."Branches"
                WHERE "TenantId"={job.Tenant} AND "Status"=1 FOR SHARE
                """).ToArrayAsync(w.Ct);
            if (latest.Role != "GymOwner")
            {
                var granted = await w.Db.Database.SqlQuery<Guid>($"""
                    SELECT "BranchId" AS "Value" FROM public."BranchGrants"
                    WHERE "ScopeId"={job.Tenant} AND "UserId"={job.Account} AND "Enabled" FOR SHARE
                    """).ToArrayAsync(w.Ct);
                latestBranches = latestBranches.Intersect(granted).ToArray();
            }
            if (!tenantStillActive || job.Branches.Any(x=>!latestBranches.Contains(x)))
                throw new ReportExecutionRejected("branch_or_tenant_revoked_during_execution");
            var unchanged=await w.Db.Database.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT FROM public.report_schedules s JOIN public.report_preferences r
                  ON r.tenant=s.tenant AND r.id=s.report_id AND r.account=s.account
                WHERE s.tenant={job.Tenant} AND s.id={job.Schedule} AND s.report_id={job.Report}
                  AND s.account={job.Account} AND s.version={job.ScheduleVersion} AND s.enabled
                  AND s.deleted_at IS NULL AND r.deleted_at IS NULL AND r.version={job.ReportVersion}
                  AND r.branch_ids={job.Branches} AND r.currency={job.Currency} AND r.output_format={job.Format}
                  AND r.comparison={job.Comparison}) AS "Value"
                """).SingleAsync(w.Ct);
            if(!unchanged) throw new ReportExecutionRejected("saved_report_changed_during_execution");
            var latestLicense = LicenseApi.Policy(await LicenseApi.Load(w, job.Tenant));
            var latestCommercial = (await CommercialApi.Read(w, job.Tenant, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))).Single();
            if (latestLicense?.Features.Contains("reports") != true || latestCommercial.Entitlement?.Plan.Features.Contains("reports") != true)
                throw new ReportExecutionRejected("report_entitlement_revoked_during_execution");
            var protectedBytes = _protector.Protect(generated.Bytes);
            var hash = Convert.ToHexString(SHA256.HashData(generated.Bytes));
            var now = clock.GetUtcNow();
            var completed = await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public.report_runs SET state='completed',lease_token=NULL,lease_until=NULL,next_attempt_at=NULL,
                    generated_at={now},file_size={generated.Bytes.Length},integrity_sha256={hash},
                    protected_content={protectedBytes},expires_at={now.AddDays(30)},contains_financial_data={generated.ContainsFinancialData},
                    failure_reason=NULL
                WHERE tenant={job.Tenant} AND id={job.Run} AND state='running' AND lease_token={job.Lease}
                  AND schedule_version={job.ScheduleVersion}
                  AND EXISTS(SELECT FROM public.report_schedules s WHERE s.tenant={job.Tenant} AND s.id={job.Schedule}
                    AND s.version={job.ScheduleVersion} AND s.enabled AND s.deleted_at IS NULL)
                  AND EXISTS(SELECT FROM public."Accounts" a WHERE a."ScopeId"={job.Tenant} AND a."Id"={job.Account}
                    AND a."Active")
                """,ct);
            if (completed != 1) throw new DbUpdateConcurrencyException();
            await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public.report_schedules SET last_status='completed',failure_reason=NULL,updated_at=clock_timestamp()
                WHERE tenant={job.Tenant} AND id={job.Schedule} AND version={job.ScheduleVersion}
                """,ct);
            w.Actor=job.Account;
            w.Record("reports.schedule.completed",job.Run);
            return true;
        },ct);
    }

    private async Task FailBestEffort(IdentityStore store, ScheduledReportJob job, string reason,
        CancellationToken stoppingToken, bool permanent=false)
    {
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            await store.RunReportWorker(job.Tenant,job.Run,async w=>
            {
                var limits=await w.Db.Database.SqlQuery<int>($"""
                    SELECT max_attempts::int AS "Value" FROM public.report_schedules
                    WHERE tenant={job.Tenant} AND id={job.Schedule} AND account={job.Account}
                    """).SingleOrDefaultAsync(w.Ct);
                var exhausted=!ReportRetryPolicy.ShouldRetry(limits,job.Attempts,permanent);
                if (exhausted)
                {
                    var status = permanent ? "failed" : "retry-exhausted";
                    await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE public.report_runs SET state='failed',lease_token=NULL,lease_until=NULL,next_attempt_at=NULL,
                            failure_reason={reason} WHERE tenant={job.Tenant} AND id={job.Run} AND state='running' AND lease_token={job.Lease}
                        """,w.Ct);
                    await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE public.report_schedules SET last_status={status},
                            failure_reason={reason},attempts={job.Attempts},updated_at=clock_timestamp()
                        WHERE tenant={job.Tenant} AND id={job.Schedule} AND version={job.ScheduleVersion}
                          AND enabled AND deleted_at IS NULL
                        """,w.Ct);
                }
                else
                {
                    var retryMinutes=await w.Db.Database.SqlQuery<int>($"""
                        SELECT retry_minutes::int AS "Value" FROM public.report_schedules
                        WHERE tenant={job.Tenant} AND id={job.Schedule}
                        """).SingleAsync(w.Ct);
                    var next=clock.GetUtcNow()+ReportRetryPolicy.Delay(retryMinutes,job.Attempts);
                    await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE public.report_runs SET state='retry_wait',lease_token=NULL,lease_until=NULL,
                            next_attempt_at={next},failure_reason={reason}
                        WHERE tenant={job.Tenant} AND id={job.Run} AND state='running' AND lease_token={job.Lease}
                        """,w.Ct);
                    await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE public.report_schedules SET last_status='retry-pending',failure_reason={reason},
                            attempts={job.Attempts},updated_at=clock_timestamp() WHERE tenant={job.Tenant} AND id={job.Schedule}
                              AND version={job.ScheduleVersion} AND enabled AND deleted_at IS NULL
                        """,w.Ct);
                }
                w.Actor=job.Account;
                w.Record("reports.schedule.failed",job.Run);
                return true;
            },timeout.Token);
        }
        catch (Exception ex)
        {
            log.LogWarning("Scheduled report state update deferred to lease recovery. Run {Run} category {Category}",
                job.Run,ex.GetType().Name);
        }
    }

    private async Task ExpireArtifacts(IdentityStore store, Guid tenant, CancellationToken ct)
    {
        await store.RunReportWorker(tenant,Guid.NewGuid(),async w=>
        {
            await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
                WITH expired AS (
                    SELECT id FROM public.report_runs
                    WHERE tenant={tenant} AND state='completed' AND expires_at<={clock.GetUtcNow()}
                    ORDER BY expires_at,id LIMIT {ArtifactCleanupBatchSize} FOR UPDATE SKIP LOCKED
                )
                UPDATE public.report_runs r SET state='expired',protected_content=NULL
                FROM expired e WHERE r.tenant={tenant} AND r.id=e.id
                """,w.Ct);
            return true;
        },ct);
    }
}

internal sealed class ReportExecutionRejected(string code) : Exception
{
    internal string Code { get; } = code;
}

internal static class ReportRetryPolicy
{
    internal static bool ShouldRetry(int maxAttempts,int attempts,bool permanent=false) =>
        !permanent && maxAttempts is >=1 and <=5 && attempts>=1 && attempts<maxAttempts;

    internal static TimeSpan Delay(int retryMinutes, int attempts)
    {
        if (retryMinutes is < 1 or > 60 || attempts is < 1 or > 5) throw new ArgumentOutOfRangeException();
        var multiplier=1 << Math.Min(attempts-1,4);
        return TimeSpan.FromMinutes(Math.Min(60,retryMinutes*multiplier));
    }
}

internal static class ScheduledReportFormatRules
{
    internal static bool IsSupported(string? format) => format is "csv" or "xlsx" or "pdf";
}

internal static class ScheduledBusinessReportGenerator
{
    private const int SourceLimit=100_000;
    internal static async Task<GeneratedScheduledReport> Generate(IdentityWork w,ScheduledReportJob job,
        string[] permissions,bool hasFinance,DateTimeOffset now,CancellationToken ct)
    {
        if(job.Branches is not { Length: >0 and <=32 } || job.Branches.Distinct().Count()!=job.Branches.Length ||
            job.BranchWindows is not { Length: >0 and <=32 } ||
            !job.Branches.Order().SequenceEqual(job.BranchWindows.Select(x=>x.Branch).Order()))
            throw new ReportExecutionRejected("branch_scope_invalid");
        if(job.Branches.Length==1)
        {
            var window=job.BranchWindows.Single(x=>x.Branch==job.Branches[0]);
            return await GenerateSingle(w,job with { Branch=job.Branches[0],From=window.Current.From,To=window.Current.To },
                permissions,hasFinance,now,ct);
        }
        var pieces=new List<(Guid Branch,GeneratedScheduledReport Report)>();
        long aggregate=0;
        foreach(var window in job.BranchWindows.OrderBy(x=>x.Branch))
        {
            ct.ThrowIfCancellationRequested();
            var branch=window.Branch;
            var one=await GenerateSingle(w,job with { Branch=branch,From=window.Current.From,To=window.Current.To },
                permissions,hasFinance,now,ct);
            aggregate+=one.Bytes.Length;
            if(aggregate>16L*1024*1024) throw new ReportExecutionRejected("branch_source_limit");
            pieces.Add((branch,one));
        }
        var merged=job.Format switch
        {
            "csv"=>CombineCsv(pieces),
            "xlsx"=>CombineXlsx(pieces),
            "pdf"=>CombinePdf(pieces),
            _=>throw new ReportExecutionRejected("unsupported_report_format")
        };
        if(merged.Length>8*1024*1024) throw new ReportExecutionRejected("artifact_size_limit");
        return new(merged,pieces[0].Report.ContentType,$"scheduled-report-{job.Run:N}.{job.Format}",pieces.Any(x=>x.Report.ContainsFinancialData));
    }

    private static async Task<GeneratedScheduledReport> GenerateSingle(IdentityWork w,ScheduledReportJob job,
        string[] permissions,bool hasFinance,DateTimeOffset now,CancellationToken ct)
    {
        var zoneId=await w.Db.Database.SqlQuery<string>($"""
            SELECT coalesce(nullif(b.time_zone_id,''),t."Details_TimeZoneId") AS "Value"
            FROM public."Tenants" t JOIN public."Branches" b ON b."TenantId"=t."Id"
            WHERE t."Id"={job.Tenant} AND b."Id"={job.Branch}
            """).SingleAsync(ct);
        var zone=TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var range=new AnalyticsRange(job.From,job.To);
        var (previousRange,comparisonReason)=ReportComparisonBuilder.Resolve(range,job.Comparison);
        var sourceStart=previousRange is { } priorPeriod && priorPeriod.From<job.From?priorPeriod.From:job.From;
        var hasMembers=permissions.Contains("members.view");
        var hasAttendance=permissions.Contains("attendance.view");
        AnalyticsMember[] members=[];
        if(hasMembers)
        {
            var rows=await MemberApi.Rows(w).Where(x=>x.Branch==job.Branch).Take(SourceLimit+1).ToArrayAsync(ct);
            if(rows.Length>SourceLimit) throw new ReportExecutionRejected("member_source_limit");
            members=rows.Select(x=>new AnalyticsMember(x.Id,x.Registered,x.Status==(int)MemberStatus.Active)).ToArray();
        }
        ActivityResult[] activities=[];
        HashSet<Guid> corrected=[];
        if(hasAttendance)
        {
            var rows=await MemberApi.Activities(w.Db).Where(x=>x.Branch==job.Branch && x.Kind=="in" && x.Day>=sourceStart && x.Day<=job.To)
                .OrderBy(x=>x.Revision).Take(SourceLimit+1).ToArrayAsync(ct);
            if(rows.Length>SourceLimit) throw new ReportExecutionRejected("attendance_source_limit");
            activities=rows.Select(x=>x.Decode()).ToArray();
            var operations=activities.Select(x=>x.Input.Operation).ToArray();
            corrected=operations.Length==0?[]:(await w.Db.Database.SqlQuery<Guid>($"""
                SELECT target AS "Value" FROM public.device_activity WHERE tenant={job.Tenant} AND branch={job.Branch}
                  AND kind='correct' AND target=ANY({operations})
                """).ToArrayAsync(ct)).ToHashSet();
        }
        var visits=activities.Where(x=>x.Input.Member.HasValue && x.Status is not ("Denied" or "Reentry") &&
                !corrected.Contains(x.Input.Operation))
            .Select(x=>new AnalyticsVisit(x.Input.Operation,x.Input.Member!.Value,x.Day,true,
                TimeZoneInfo.ConvertTime(x.At,zone).Hour)).ToArray();
        var feeRows=hasFinance?await w.Db.Database.SqlQuery<FeeRow>($"""
            SELECT revision AS "Revision",data::text AS "Data" FROM public.member_finance
            WHERE branch={job.Branch} AND business_day>={sourceStart} AND business_day<={job.To}
              AND currency={job.Currency}
            ORDER BY revision LIMIT {SourceLimit+1}
            """).ToArrayAsync(ct):[];
        if(feeRows.Length>SourceLimit) throw new ReportExecutionRejected("finance_source_limit");
        var financialEvents=feeRows.Select(x=>x.Decode()).Where(x=>x.Command.Currency==job.Currency).ToArray();
        var financial=hasFinance?FinancialAnalyticsBuilder.Build(range,financialEvents,job.Currency):null;
        var ledger=financialEvents.Select(x=>
        {
            var day=FinancialAnalyticsBuilder.Build(new(x.Day,x.Day),[x],job.Currency);
            return new AnalyticsLedger(x.Command.Operation,x.Day,job.Currency,day.NetCollections,day.OtherIncome,day.OperatingExpenses);
        }).ToArray();
        var summary=AnalyticsBuilder.Build(range,members,visits,ledger,job.Currency);
        var attendance=hasAttendance?AttendanceTimeAnalyticsBuilder.Build(range,visits):null;
        ReportPeriodComparison comparison;
        if(previousRange is { } previous)
        {
            var previousSummary=AnalyticsBuilder.Build(previous,members,visits,ledger,job.Currency);
            var currentMetrics=new Dictionary<string,decimal>(StringComparer.Ordinal);
            var previousMetrics=new Dictionary<string,decimal>(StringComparer.Ordinal);
            if(hasMembers) { currentMetrics["members.newRegistrations"]=summary.NewMembers; previousMetrics["members.newRegistrations"]=previousSummary.NewMembers; }
            if(hasAttendance)
            {
                currentMetrics["attendance.recordedEligibleEntries"]=summary.ConfirmedEntries;
                previousMetrics["attendance.recordedEligibleEntries"]=previousSummary.ConfirmedEntries;
                currentMetrics["attendance.uniqueMembersWithObservations"]=summary.UniqueVisitors;
                previousMetrics["attendance.uniqueMembersWithObservations"]=previousSummary.UniqueVisitors;
            }
            if(hasFinance)
            {
                var previousFinance=FinancialAnalyticsBuilder.Build(previous,financialEvents,job.Currency);
                currentMetrics["finance.netCollections"]=financial!.NetCollections; previousMetrics["finance.netCollections"]=previousFinance.NetCollections;
                currentMetrics["finance.invoicedCharges"]=financial.InvoicedCharges; previousMetrics["finance.invoicedCharges"]=previousFinance.InvoicedCharges;
                currentMetrics["finance.otherIncome"]=financial.OtherIncome; previousMetrics["finance.otherIncome"]=previousFinance.OtherIncome;
                currentMetrics["finance.operatingExpenses"]=financial.OperatingExpenses; previousMetrics["finance.operatingExpenses"]=previousFinance.OperatingExpenses;
                currentMetrics["finance.managementOperatingResult"]=financial.ManagementOperatingResult;
                previousMetrics["finance.managementOperatingResult"]=previousFinance.ManagementOperatingResult;
            }
            comparison=ReportComparisonBuilder.Build(range,job.Comparison,currentMetrics,previousMetrics,comparisonReason);
        }
        else comparison=ReportComparisonBuilder.Build(range,job.Comparison,null,null,comparisonReason);
        var output=job.Format switch
        {
            "csv"=>CreateCsv(summary,hasMembers,hasAttendance,hasFinance,comparison),
            "xlsx"=>await CreateXlsx(w,job,summary,financial,attendance,now,comparison,ct),
            "pdf"=>await CreatePdf(w,job,summary,financial,attendance,now,comparison,ct),
            _=>throw new ReportExecutionRejected("unsupported_report_format")
        };
        if(output.Bytes.Length>8*1024*1024) throw new ReportExecutionRejected("artifact_size_limit");
        return output with {ContainsFinancialData=hasFinance};
    }

    internal static byte[] CombineCsv(IReadOnlyList<(Guid Branch,GeneratedScheduledReport Report)> pieces)
    {
        using var output=new MemoryStream(); using var writer=new StreamWriter(output,new UTF8Encoding(false),leaveOpen:true);
        writer.WriteLine("Branch,"+Encoding.UTF8.GetString(pieces[0].Report.Bytes).Split("\r\n",StringSplitOptions.None)[0]);
        foreach(var (branch,report) in pieces)
        {
            using var reader=new StringReader(Encoding.UTF8.GetString(report.Bytes)); _=reader.ReadLine();
            while(reader.ReadLine() is { } line)
                if(line.Length>0) writer.WriteLine(branch.ToString("D")+","+line);
        }
        writer.Flush(); return output.ToArray();
    }

    internal static byte[] CombineXlsx(IReadOnlyList<(Guid Branch,GeneratedScheduledReport Report)> pieces)
    {
        using var output=new XLWorkbook();
        foreach(var (branch,report) in pieces)
        {
            using var input=new MemoryStream(report.Bytes,false); using var source=new XLWorkbook(input);
            foreach(var origin in source.Worksheets)
            {
                var used=origin.RangeUsed(); if(used is null) continue;
                var sheet=output.Worksheets.Add(("B-"+branch.ToString("N")[..10]+"-"+origin.Name)[..Math.Min(31,12+origin.Name.Length)]);
                foreach(var cell in used.Cells())
                {
                    var target=sheet.Cell(cell.Address.RowNumber,cell.Address.ColumnNumber);
                    target.Value=cell.Value; target.Style.NumberFormat.Format=cell.Style.NumberFormat.Format;
                    target.Style.Font.Bold=cell.Style.Font.Bold;
                }
                sheet.SheetView.FreezeRows(Math.Min(7,used.RangeAddress.LastAddress.RowNumber));
                sheet.Columns().AdjustToContents();
            }
        }
        using var bytes=new MemoryStream(); output.SaveAs(bytes); return bytes.ToArray();
    }

    internal static byte[] CombinePdf(IReadOnlyList<(Guid Branch,GeneratedScheduledReport Report)> pieces)
    {
        using var output=new PdfDocument();
        foreach(var (_,report) in pieces)
        {
            using var input=new MemoryStream(report.Bytes,false);
            using var source=PdfReader.Open(input,PdfDocumentOpenMode.Import);
            foreach(var page in source.Pages) output.AddPage(page);
        }
        using var bytes=new MemoryStream(); output.Save(bytes); return bytes.ToArray();
    }

    private static GeneratedScheduledReport CreateCsv(BusinessAnalytics summary,bool members,bool attendance,bool finance,
        ReportPeriodComparison comparison)
    {
        var text=new StringBuilder("Date,New members,Recorded eligible entries,Unique members");
        if(finance) text.Append(",Net collections,Other income,Operating expenses");
        text.Append("\r\n");
        foreach(var day in summary.Daily)
        {
            text.Append(day.Day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)).Append(',')
                .Append(members?day.NewMembers.ToString(CultureInfo.InvariantCulture):"").Append(',')
                .Append(attendance?day.ConfirmedEntries.ToString(CultureInfo.InvariantCulture):"").Append(',')
                .Append(attendance?day.UniqueMembers.ToString(CultureInfo.InvariantCulture):"");
            if(finance) text.Append(',').Append(day.Collections.ToString("0.00",CultureInfo.InvariantCulture))
                .Append(',').Append(day.Income.ToString("0.00",CultureInfo.InvariantCulture))
                .Append(',').Append(day.Expenses.ToString("0.00",CultureInfo.InvariantCulture));
            text.Append("\r\n");
        }
        if(comparison.Available)
        {
            text.Append("\r\nComparison metric,Current,Previous,Absolute change,Percentage change,Daily average percentage change\r\n");
            foreach(var (name,value) in comparison.Metrics.OrderBy(x=>x.Key,StringComparer.Ordinal))
                text.Append('"').Append(name.Replace("\"","\"\"",StringComparison.Ordinal)).Append("\",")
                    .Append(value.Current.ToString("0.00",CultureInfo.InvariantCulture)).Append(',')
                    .Append(value.Previous.ToString("0.00",CultureInfo.InvariantCulture)).Append(',')
                    .Append(value.AbsoluteChange.ToString("0.00",CultureInfo.InvariantCulture)).Append(',')
                    .Append(value.PercentageChange is { } percent?percent.ToString("0.00",CultureInfo.InvariantCulture)+"%":"")
                    .Append(',').Append(value.DailyAveragePercentageChange is { } dailyPercent?
                        dailyPercent.ToString("0.00",CultureInfo.InvariantCulture)+"%":"")
                    .Append("\r\n");
        }
        return new(new UTF8Encoding(true).GetBytes(text.ToString()),"text/csv; charset=utf-8","scheduled-report.csv",finance);
    }

    private static async Task<GeneratedScheduledReport> CreateXlsx(IdentityWork w,ScheduledReportJob job,BusinessAnalytics summary,
        FinancialAnalytics? financial,AttendanceTimeAnalytics? attendance,DateTimeOffset now,
        ReportPeriodComparison comparison,CancellationToken ct)
    {
        var gymName=await w.Db.Database.SqlQueryRaw<string>("""SELECT "Details_Name" AS "Value" FROM public."Tenants"""
            ).SingleAsync(ct);
        var branchName=await w.Db.Database.SqlQuery<string>($"""
            SELECT "Name" AS "Value" FROM public."Branches" WHERE "TenantId"={job.Tenant} AND "Id"={job.Branch}
            """).SingleAsync(ct);
        var bytes=ReportXlsxExporter.Create(gymName,job.Branch,new(job.From,job.To),job.Currency,summary,financial,null,
            attendance,now,new(false,"scheduled_slot_history_not_loaded",0,[]),paymentAnalyticsAvailable:false,
            packagePerformanceAvailable:false,forecastAvailable:false,branchName:branchName,comparison:comparison);
        return new(bytes,"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet","scheduled-report.xlsx",financial is not null);
    }

    private static async Task<GeneratedScheduledReport> CreatePdf(IdentityWork w,ScheduledReportJob job,BusinessAnalytics summary,
        FinancialAnalytics? financial,AttendanceTimeAnalytics? attendance,DateTimeOffset now,
        ReportPeriodComparison comparison,CancellationToken ct)
    {
        var gymName=await w.Db.Database.SqlQueryRaw<string>("""SELECT "Details_Name" AS "Value" FROM public."Tenants"""
            ).SingleAsync(ct);
        var branchName=await w.Db.Database.SqlQuery<string>($"""
            SELECT "Name" AS "Value" FROM public."Branches" WHERE "TenantId"={job.Tenant} AND "Id"={job.Branch}
            """).SingleAsync(ct);
        var report=new
        {
            daily=summary.Daily.Select(x=>new {day=x.Day,newMembers=x.NewMembers,confirmedEntries=x.ConfirmedEntries,
                uniqueMembers=x.UniqueMembers,collections=x.Collections,income=x.Income,expenses=x.Expenses}),
            members=new {registered=summary.Registered,active=summary.Active,newMembers=summary.NewMembers},
            attendance=attendance is null?null:new {confirmedEntries=attendance.RecordedEntries,uniqueVisitors=attendance.UniqueMembers,peakHour=attendance.PeakHour},
            memberships=(object?)null,timeSlots=new {available=false,slots=Array.Empty<object>()},
            finance=financial is null?null:new {collections=financial.NetCollections,expenses=financial.OperatingExpenses,
                managementOperatingResult=financial.ManagementOperatingResult,receivables=(object?)null},comparison
        };
        using var document=JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(report,MemberApi.Json));
        var bytes=ReportPdfExporter.Create(gymName,branchName,job.Branch,new(job.From,job.To),job.Currency,now,
            document.RootElement,["scheduled report",$"branch {branchName}"],ct);
        return new(bytes,"application/pdf","scheduled-report.pdf",financial is not null);
    }
}

internal static partial class MemberApi
{
    private static void MapScheduledReportRuns(WebApplication app)
    {
        var root="/api/v1/gym/reports/saved";
        app.MapGet(root+"/{id:guid}/runs",(Guid id,int? page,IdentityStore store,RequestIdentity user,
            TimeProvider clock,CancellationToken ct)=>Run<object>(store,user,clock,false,async(w,p,allowed)=>
        {
            if(!p.Permissions.Contains("reports.view")||id==Guid.Empty||page is <1 or >10000) throw new AccessDenied();
            var offset=((page??1)-1)*50;
            var rows=await w.Db.Database.SqlQuery<ReportRunView>($"""
                SELECT id AS "Id",schedule_id AS "Schedule",report_id AS "Report",account AS "Account",
                  branch AS "Branch",due_at AS "DueAt",state AS "State",from_day AS "From",to_day AS "To",
                  currency AS "Currency",output_format AS "Format",failure_reason AS "Failure",attempts AS "Attempts",
                  created_at AS "CreatedAt",generated_at AS "GeneratedAt",file_size AS "FileSize",
                  expires_at AS "ExpiresAt",contains_financial_data AS "ContainsFinancialData"
                FROM public.report_runs WHERE tenant={w.Scope} AND report_id={id} AND account={p.UserId}
                  AND coalesce((SELECT array_agg(v::uuid) FROM jsonb_array_elements_text(parameters->'branches') AS b(v)),ARRAY[branch]::uuid[]) <@ {allowed}
                  AND (NOT contains_financial_data OR {p.Permissions.Contains("finance.reports")})
                  ORDER BY created_at DESC,id LIMIT 51 OFFSET {offset}
                """).ToArrayAsync(ct);
            return new {page=page??1,pageSize=50,hasMore=rows.Length>50,serverNow=clock.GetUtcNow(),items=rows.Take(50).ToArray()};
        },ct,"reports"));

        app.MapGet(root+"/runs/{run:guid}/download",(Guid run,IdentityStore store,RequestIdentity user,
            TimeProvider clock,IDataProtectionProvider protection,CancellationToken ct)=>Run<IResult>(store,user,clock,false,async(w,p,allowed)=>
        {
            if(!p.Permissions.Contains("reports.view")||!p.Permissions.Contains("reports.export")||run==Guid.Empty)
                throw new AccessDenied();
            var item=await w.Db.Database.SqlQuery<ReportRunView>($"""
                SELECT id AS "Id",schedule_id AS "Schedule",report_id AS "Report",account AS "Account",
                  branch AS "Branch",due_at AS "DueAt",state AS "State",from_day AS "From",to_day AS "To",
                  currency AS "Currency",output_format AS "Format",failure_reason AS "Failure",attempts AS "Attempts",
                  created_at AS "CreatedAt",generated_at AS "GeneratedAt",file_size AS "FileSize",
                  expires_at AS "ExpiresAt",contains_financial_data AS "ContainsFinancialData"
                FROM public.report_runs WHERE tenant={w.Scope} AND id={run} AND account={p.UserId}
                  AND coalesce((SELECT array_agg(v::uuid) FROM jsonb_array_elements_text(parameters->'branches') AS b(v)),ARRAY[branch]::uuid[]) <@ {allowed}
                """).SingleOrDefaultAsync(ct)??throw new AccessDenied();
            if(item.State!="completed"||item.ExpiresAt<=clock.GetUtcNow()||item.ContainsFinancialData&&!p.Permissions.Contains("finance.reports"))
                throw new AccessDenied();
            var protectedBytes=await w.Db.Database.SqlQuery<byte[]>($"""
                SELECT protected_content AS "Value" FROM public.report_runs WHERE tenant={w.Scope} AND id={run}
                  AND account={p.UserId} AND coalesce((SELECT array_agg(v::uuid) FROM jsonb_array_elements_text(parameters->'branches') AS b(v)),ARRAY[branch]::uuid[]) <@ {allowed} AND state='completed'
                """).SingleAsync(ct);
            var protector=protection.CreateProtector("Gymvoryn.ScheduledReportArtifact.v1");
            byte[] bytes;
            try { bytes=protector.Unprotect(protectedBytes); }
            catch (CryptographicException) { throw new AccessDenied(); }
            var expected=Convert.FromHexString(await w.Db.Database.SqlQuery<string>($"""
                SELECT integrity_sha256 AS "Value" FROM public.report_runs WHERE tenant={w.Scope} AND id={run}
                """).SingleAsync(ct));
            if(bytes.Length!=item.FileSize||!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes),expected))
                throw new AccessDenied();
            var extension=item.Format switch {"csv"=>"csv","xlsx"=>"xlsx","pdf"=>"pdf",_=>throw new AccessDenied()};
            var contentType=item.Format switch {"csv"=>"text/csv; charset=utf-8","xlsx"=>"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "pdf"=>"application/pdf",_=>throw new AccessDenied()};
            w.Record("reports.scheduled_download",run);
            return Results.File(bytes,contentType,$"scheduled-report-{run:N}.{extension}");
        },ct,"reports"));
    }
}
