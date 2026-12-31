using Gymvoryn.Backup;
using Gymvoryn.Billing;
using Gymvoryn.Domain.Organizations;
using Gymvoryn.Devices.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Gymvoryn.Infrastructure.Identity;

internal sealed record PlatformTenantMetric(Guid Tenant, int Status, DateTimeOffset CreatedAt,
    int TotalInstallations, int ActiveInstallations, int InactiveInstallations, int RevokedInstallations,
    int ReplacedInstallations, int? InstallationQuota, int RegisteredDevices, int? DeviceQuota,
    int EnabledDevices, int DisabledDevices, int UnknownDeviceStates,
    int ActiveLicenses, int ExpiredLicenses, int RevokedLicenses, int Expiring7, int Expiring15,
    int Expiring30, int Expiring90, int Checkpoints, int PendingSync, int FailedSync, int StaleSync,
    DateTimeOffset? LastSuccessfulSync, int BackupBranches, int ConfiguredBackups, int ReportedBackups,
    int FailedBackups, int OverdueBackups, DateTimeOffset? LastSuccessfulBackup,
    PlatformDeviceModel[] DeviceModels, PlatformMonth[] InstallationGrowth,
    PlatformMonth[] DeviceGrowth, PlatformMonth[] LicenseGrowth);
internal sealed record PlatformDeviceModel(string Vendor, string Model, string Family, string Evidence,
    int Registered, int Enabled, int Disabled, int StateUnknown);
internal sealed record PlatformMonth(DateOnly Month, int Count);
internal sealed record PlatformInstallationCounts(int Active, int Inactive, int Revoked, int Replaced, int QuotaUsed);
internal sealed record PlatformTenantRow(Guid Id, int Status, DateTimeOffset CreatedAt);
internal sealed record PlatformInstallationRow(int Status, DateTimeOffset CreatedAt,
    DateTimeOffset? LastSeen, DateTimeOffset? ValidUntil);
internal sealed record PlatformLicenseRow(int Status, string? Action, DateTimeOffset? ValidUntil);
internal sealed record PlatformSyncRow(DateTimeOffset? Contact, DateTimeOffset? Completed,
    int? Pending, int? Failures);
internal sealed record PlatformDeviceRow(string Vendor, string Model, int Registered,
    int Enabled, int Disabled, int StateUnknown);

internal static class PlatformOperationalAnalytics
{
    private const int TenantLimit = 1000;
    private const int DeviceHistoryLimit = 100_000;
    private const int CheckpointFreshnessHours = 24;

    internal static void Map(RouteGroupBuilder platform) => platform.MapGet("/analytics/operations",
        (DateOnly? from, DateOnly? to, int? tenantStatus, string? manufacturer, int? page, int? devicePage,
            IdentityStore store, RequestIdentity identity, BackupRegistry backups, TimeProvider clock,
            CancellationToken ct) => Read(store, identity, backups, clock, from, to, tenantStatus,
                manufacturer, page ?? 1, devicePage ?? 1, ct)).RequireAuthorization("tenants.view");

    internal static async Task<IResult> Read(IdentityStore store, RequestIdentity identity,
        BackupRegistry backups, TimeProvider clock, DateOnly? from, DateOnly? to,
        int? tenantStatus, string? manufacturer, int page, int devicePage, CancellationToken ct)
    {
        var vendors = DeviceCatalog.Profiles.Select(x => x.Vendor).Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal).ToArray();
        if (identity.Principal is not { TenantId: null } || page is < 1 or > 40 || devicePage is < 1 or > 40 ||
            tenantStatus is < 1 or > 4 || from > to || manufacturer is { Length: > 80 } ||
            manufacturer is not null && !vendors.Contains(manufacturer, StringComparer.Ordinal))
            return Results.BadRequest();

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var start = from ?? today.AddDays(-89);
        var end = to ?? today;
        if (start > end || end.DayNumber - start.DayNumber >= 366)
            return Results.BadRequest();

        var tenants = await store.Run(Guid.Empty, identity.OperationId, async w =>
            await w.Db.Database.SqlQuery<PlatformTenantRow>($"""
                SELECT "Id" AS "Id","Status" AS "Status","CreatedAtUtc" AS "CreatedAt"
                FROM public."Tenants"
                WHERE ({tenantStatus}::integer IS NULL OR "Status"={tenantStatus})
                ORDER BY "Id" LIMIT {TenantLimit + 1}
                """).ToArrayAsync(w.Ct), ct);
        if (tenants.Length > TenantLimit)
            return Results.Ok(new { available = false, reason = "tenant_aggregate_bound_exceeded",
                maximumTenants = TenantLimit, refreshedAt = clock.GetUtcNow() });

        using var throttle = new SemaphoreSlim(8, 8);
        var tasks = tenants.Select(async tenant =>
        {
            await throttle.WaitAsync(ct);
            try { return await Tenant(store, backups, tenant, start, end, clock.GetUtcNow(), ct); }
            finally { throttle.Release(); }
        });
        var metrics = await Task.WhenAll(tasks);
        var models = metrics.SelectMany(x => x.DeviceModels)
            .GroupBy(x => (x.Vendor, x.Model, x.Family, x.Evidence))
            .Select(g => new PlatformDeviceModel(g.Key.Vendor, g.Key.Model, g.Key.Family, g.Key.Evidence,
                g.Sum(x => x.Registered), g.Sum(x => x.Enabled), g.Sum(x => x.Disabled), g.Sum(x => x.StateUnknown)))
            .OrderBy(x => x.Vendor, StringComparer.Ordinal).ThenBy(x => x.Model, StringComparer.Ordinal).ToArray();
        var visibleModels = models.Where(x => manufacturer is null || x.Vendor == manufacturer).ToArray();
        var current = metrics.Sum(x => x.TotalInstallations);
        var installationQuotaUsed = metrics.Sum(x => x.ActiveInstallations + x.InactiveInstallations);
        var registeredDevices = models.Sum(x => x.Registered);
        var quota = metrics.All(x => x.InstallationQuota.HasValue)
            ? metrics.Sum(x => x.InstallationQuota!.Value) : (int?)null;
        var deviceQuota = metrics.All(x => x.DeviceQuota.HasValue)
            ? metrics.Sum(x => x.DeviceQuota!.Value) : (int?)null;

        return Results.Ok(new
        {
            available = true,
            scope = new { tenantCount = tenants.Length, tenantStatus, from = start, to = end,
                manufacturer, page, devicePage, pageSize = 25 },
            refreshedAt = clock.GetUtcNow(),
            installations = new
            {
                totalRegistered = current,
                active = metrics.Sum(x => x.ActiveInstallations),
                inactive = metrics.Sum(x => x.InactiveInstallations),
                revoked = metrics.Sum(x => x.RevokedInstallations),
                replaced = metrics.Sum(x => x.ReplacedInstallations),
                quota = quota is null ? null : new { used = installationQuotaUsed, limit = quota,
                    utilizationPercent = quota == 0 ? (decimal?)null : Math.Round(installationQuotaUsed * 100m / quota.Value, 1) },
                growth = Months(metrics.SelectMany(x => x.InstallationGrowth), start, end)
            },
            devices = new
            {
                registered = registeredDevices, enabled = models.Sum(x => x.Enabled),
                disabled = models.Sum(x => x.Disabled), stateUnknown = models.Sum(x => x.StateUnknown),
                quota = deviceQuota is null ? null : new { used = registeredDevices, limit = deviceQuota,
                    utilizationPercent = deviceQuota == 0 ? (decimal?)null :
                        Math.Round(registeredDevices * 100m / deviceQuota.Value, 1) },
                byModel = Page(visibleModels, devicePage, 25), totalModels = visibleModels.Length,
                byManufacturer = visibleModels.GroupBy(x => x.Vendor).Select(g => new { vendor = g.Key,
                    registered = g.Sum(x => x.Registered), enabled = g.Sum(x => x.Enabled),
                    disabled = g.Sum(x => x.Disabled), stateUnknown = g.Sum(x => x.StateUnknown) })
                    .OrderBy(x => x.vendor, StringComparer.Ordinal).ToArray(),
                synthetic = new { available = false, reason = "registration records do not persist synthetic provenance" },
                configuredPhysical = new { available = false, reason = "configuration records do not prove physical installation" },
                physicallyVerified = new { available = false, reason = "no physical verification evidence is persisted" },
                connectivity = new { available = false, reason = "device connectivity is not independently observed" },
                growth = Months(metrics.SelectMany(x => x.DeviceGrowth), start, end)
            },
            licensing = new
            {
                active = metrics.Sum(x => x.ActiveLicenses), expired = metrics.Sum(x => x.ExpiredLicenses),
                revoked = metrics.Sum(x => x.RevokedLicenses), expiringWithin7Days = metrics.Sum(x => x.Expiring7),
                expiringWithin15Days = metrics.Sum(x => x.Expiring15), expiringWithin30Days = metrics.Sum(x => x.Expiring30),
                expiringWithin90Days = metrics.Sum(x => x.Expiring90),
                growth = Months(metrics.SelectMany(x => x.LicenseGrowth), start, end)
            },
            synchronization = new
            {
                checkpoints = metrics.Sum(x => x.Checkpoints), pending = metrics.Sum(x => x.PendingSync),
                failed = metrics.Sum(x => x.FailedSync), staleInstallations = metrics.Sum(x => x.StaleSync),
                lastReportedSuccessfulSync = metrics.Where(x => x.LastSuccessfulSync.HasValue)
                    .Max(x => x.LastSuccessfulSync),
                readiness = metrics.Sum(x => x.Checkpoints) == 0 ? "unavailable" :
                    metrics.Sum(x => x.FailedSync) > 0 || metrics.Sum(x => x.StaleSync) > 0 ? "attention-required" :
                    metrics.Sum(x => x.PendingSync) > 0 ? "pending" : "recorded-checkpoints-current",
                historicalFailureTrend = new { available = false, reason = "only current checkpoint counters are persisted" }
            },
            backup = new
            {
                branchCount = metrics.Sum(x => x.BackupBranches), configured = metrics.Sum(x => x.ConfiguredBackups),
                reported = metrics.Sum(x => x.ReportedBackups), failed = metrics.Sum(x => x.FailedBackups),
                overdue = metrics.Sum(x => x.OverdueBackups),
                policyCoveragePercent = metrics.Sum(x => x.BackupBranches) == 0 ? (decimal?)null :
                    Math.Round(metrics.Sum(x => x.ConfiguredBackups) * 100m / metrics.Sum(x => x.BackupBranches), 1),
                lastSuccessfulBackup = metrics.Where(x => x.LastSuccessfulBackup.HasValue)
                    .Max(x => x.LastSuccessfulBackup),
                restoreQualification = new { available = false, status = "unqualified",
                    reason = "no real isolated database restore qualification is recorded" },
                recoveryReadiness = new { available = false, reason = "database restore qualification is outstanding" }
            },
            tenants = Page(metrics.Select(x => new { x.Tenant, x.Status, x.TotalInstallations,
                x.ActiveInstallations, x.InactiveInstallations, x.RevokedInstallations,
                x.RegisteredDevices, x.ActiveLicenses, x.ExpiredLicenses, x.RevokedLicenses,
                x.PendingSync, x.FailedSync, x.StaleSync, x.ConfiguredBackups, x.FailedBackups, x.OverdueBackups })
                .OrderBy(x => x.Tenant).ToArray(), page, 25),
            totalTenantRows = metrics.Length
        });
    }

    private static async Task<PlatformTenantMetric> Tenant(IdentityStore store, BackupRegistry backups,
        PlatformTenantRow tenant, DateOnly from, DateOnly to, DateTimeOffset now, CancellationToken ct) =>
        await store.Run(tenant.Id, Guid.NewGuid(), async w =>
        {
            var installs = await w.Db.Database.SqlQuery<PlatformInstallationRow>($"""
                SELECT i."Status" AS "Status",i."CreatedAtUtc" AS "CreatedAt",
                    k.last_seen AS "LastSeen",k.valid_until AS "ValidUntil"
                FROM public."Installations" i LEFT JOIN public.installation_keys k
                  ON k.tenant=i."TenantId" AND k.installation=i."Id"
                WHERE i."TenantId"={tenant.Id}
                ORDER BY i."Id" LIMIT 100001
                """).ToArrayAsync(w.Ct);
            if (installs.Length > 100_000) throw new InvalidDataException("installation_aggregate_limit");
            var installationCounts = SummarizeInstallations(installs
                .Where(x => Enum.IsDefined(typeof(InstallationStatus), x.Status))
                .Select(x => (InstallationStatus)x.Status));

            var deviceEventCount = await w.Db.Database.SqlQuery<int>($"""
                SELECT count(*)::integer AS "Value" FROM public.device_activity
                WHERE tenant={tenant.Id} AND kind IN ('register','edit')
                """).SingleAsync(w.Ct);
            if (deviceEventCount > DeviceHistoryLimit) throw new InvalidDataException("device_aggregate_limit");
            var deviceRows = await w.Db.Database.SqlQuery<PlatformDeviceRow>($"""
                WITH events AS (
                  SELECT installation,coalesce(device,operation) AS device_id,revision,
                    payload->'input'->'configuration' AS configuration,
                    nullif(payload->'input'->>'enabled','')::boolean AS enabled
                  FROM public.device_activity WHERE tenant={tenant.Id} AND kind IN ('register','edit')
                ), current_state AS (
                  SELECT DISTINCT ON (installation,device_id) installation,device_id,enabled
                  FROM events ORDER BY installation,device_id,revision DESC
                ), current_config AS (
                  SELECT DISTINCT ON (installation,device_id) installation,device_id,configuration
                  FROM events WHERE configuration IS NOT NULL AND configuration<>'null'::jsonb
                  ORDER BY installation,device_id,revision DESC
                )
                SELECT c.configuration->>'vendor' AS "Vendor",c.configuration->>'model' AS "Model",
                    count(*)::integer AS "Registered",
                    count(*) FILTER (WHERE s.enabled IS TRUE)::integer AS "Enabled",
                    count(*) FILTER (WHERE s.enabled IS FALSE)::integer AS "Disabled",
                    count(*) FILTER (WHERE s.enabled IS NULL)::integer AS "StateUnknown"
                FROM current_config c JOIN current_state s USING(installation,device_id)
                WHERE c.configuration->>'vendor' IS NOT NULL AND c.configuration->>'model' IS NOT NULL
                GROUP BY 1,2
                """).ToArrayAsync(w.Ct);
            var deviceModels = deviceRows.Select(x =>
            {
                var profile = DeviceCatalog.Profiles.FirstOrDefault(p => p.Vendor == x.Vendor && p.Model == x.Model);
                return new PlatformDeviceModel(x.Vendor, x.Model, profile?.Family ?? "Unknown",
                    profile is null ? "unknown-catalog-model" : profile.Evidence.ToString(),
                    x.Registered, x.Enabled, x.Disabled, x.StateUnknown);
            }).ToArray();

            var licenseRows = await w.Db.Database.SqlQuery<PlatformLicenseRow>($"""
                SELECT i."Status" AS "Status",latest.action AS "Action",k.valid_until AS "ValidUntil"
                FROM public."Installations" i
                LEFT JOIN public.installation_keys k ON k.tenant=i."TenantId" AND k.installation=i."Id"
                LEFT JOIN LATERAL (SELECT e.action FROM public.license_events e
                    WHERE e.tenant=i."TenantId" AND e.installation=i."Id"
                      AND e.action IN ('approve','issue','revoke')
                    ORDER BY e.serial DESC LIMIT 1) latest ON true
                WHERE i."TenantId"={tenant.Id}
                """).ToArrayAsync(w.Ct);
            var activeLicenses = licenseRows.Where(x => x.Status == (int)InstallationStatus.Active &&
                x.Action == "issue" && x.ValidUntil > now).ToArray();
            var licenseEvents = await w.Db.Database.SqlQuery<PlatformMonth>($"""
                SELECT date_trunc('month',created AT TIME ZONE 'UTC')::date AS "Month",count(*)::integer AS "Count"
                FROM public.license_events WHERE tenant={tenant.Id} AND created>={from.ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc)}
                    AND created<{to.AddDays(1).ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc)}
                    AND action IN ('issue','revoke')
                GROUP BY 1 ORDER BY 1
                """).ToArrayAsync(w.Ct);
            var installGrowth = installs.Where(x => x.CreatedAt >= from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) &&
                    x.CreatedAt < to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc))
                .GroupBy(x => new DateOnly(x.CreatedAt.Year, x.CreatedAt.Month, 1))
                .Select(g => new PlatformMonth(g.Key, g.Count())).ToArray();
            var deviceGrowth = await w.Db.Database.SqlQuery<PlatformMonth>($"""
                SELECT date_trunc('month',at_utc AT TIME ZONE 'UTC')::date AS "Month",count(*)::integer AS "Count"
                FROM public.device_activity WHERE tenant={tenant.Id} AND kind='register'
                  AND at_utc>={from.ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc)}
                  AND at_utc<{to.AddDays(1).ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc)}
                GROUP BY 1 ORDER BY 1
                """).ToArrayAsync(w.Ct);

            var sync = await w.Db.Database.SqlQuery<PlatformSyncRow>($"""
                SELECT contact AS "Contact",completed AS "Completed",pending AS "Pending",failures AS "Failures"
                FROM public."Checkpoints" WHERE "TenantId"={tenant.Id}
                """).ToArrayAsync(w.Ct);
            var branches = await w.Branches();
            var configured = 0; var reported = 0; var failed = 0; var overdue = 0;
            DateTimeOffset? lastBackup = null;
            foreach (var branch in branches)
            {
                var binding = backups.Find(tenant.Id, branch);
                if (binding is null) continue;
                configured++;
                try
                {
                    var state = binding.Store().Read();
                    reported++;
                    failed += state.Jobs.Count(j => j.Stage == Stage.Failed || j.Code == "integrity_failure");
                    if (state.Overdue(now)) overdue++;
                    var success = state.Jobs.Where(j => j.Stage is Stage.Completed or Stage.RestoreTested &&
                        j.Code != "integrity_failure").Select(j => (DateTimeOffset?)j.At).Max();
                    if (success > lastBackup) lastBackup = success;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
                { failed++; }
            }

            var statement = (await CommercialApi.Read(w, tenant.Id, DateOnly.FromDateTime(now.UtcDateTime))).Single();
            int? installationQuota = statement.Entitlement?.Plan.Installations;
            int? deviceQuota = statement.Entitlement?.Plan.Devices;
            var revoked = licenseRows.Count(x => x.Action == "revoke");
            var expired = licenseRows.Count(x => x.Action == "issue" && x.ValidUntil <= now);
            int Expiring(int days) => activeLicenses.Count(x => x.ValidUntil > now && x.ValidUntil <= now.AddDays(days));
            return new PlatformTenantMetric(tenant.Id, tenant.Status, tenant.CreatedAt,
                installs.Length, installationCounts.Active, installationCounts.Inactive,
                installationCounts.Revoked, installationCounts.Replaced, installationQuota,
                deviceModels.Sum(x => x.Registered), deviceQuota, deviceModels.Sum(x => x.Enabled),
                deviceModels.Sum(x => x.Disabled), deviceModels.Sum(x => x.StateUnknown), activeLicenses.Length,
                expired, revoked, Expiring(7), Expiring(15), Expiring(30), Expiring(90), sync.Length,
                sync.Sum(x => x.Pending ?? 0), sync.Sum(x => x.Failures ?? 0),
                sync.Count(x => x.Contact is null || x.Contact < now.AddHours(-CheckpointFreshnessHours)),
                sync.Where(x => x.Completed.HasValue).Select(x => x.Completed).Max(), branches.Length,
                configured, reported, failed, overdue, lastBackup, deviceModels, installGrowth, deviceGrowth, licenseEvents);
        }, ct);

    internal static PlatformInstallationCounts SummarizeInstallations(IEnumerable<InstallationStatus> statuses)
    {
        var values = statuses.ToArray();
        var active = values.Count(x => x == InstallationStatus.Active);
        var inactive = values.Count(x => x is InstallationStatus.Suspended or InstallationStatus.Pending);
        var revoked = values.Count(x => x == InstallationStatus.Revoked);
        var replaced = values.Count(x => x == InstallationStatus.Replaced);
        // Capacity reservation follows CommercialApi.RequireCapacity: revoked and
        // replaced registrations no longer consume the active installation quota.
        return new(active, inactive, revoked, replaced, active + inactive);
    }

    internal static PlatformMonth[] Months(IEnumerable<PlatformMonth> source, DateOnly from, DateOnly to)
    {
        var totals = source.GroupBy(x => x.Month).ToDictionary(g => g.Key, g => g.Sum(x => x.Count));
        var first = new DateOnly(from.Year, from.Month, 1);
        var last = new DateOnly(to.Year, to.Month, 1);
        var count = Math.Max(1, (last.Year - first.Year) * 12 + last.Month - first.Month + 1);
        return Enumerable.Range(0, count).Select(i => first.AddMonths(i))
            .Select(month => new PlatformMonth(month, totals.GetValueOrDefault(month))).ToArray();
    }

    private static T[] Page<T>(T[] rows, int page, int size) => rows.Skip((page - 1) * size).Take(size).ToArray();
}
