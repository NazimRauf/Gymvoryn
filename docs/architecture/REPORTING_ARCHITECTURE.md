# Reporting architecture

The reporting API is `GET /api/v1/gym/reports` in `Gymvoryn.Infrastructure/Identity/ReportsApi.cs`. It requires an authorized branch, the `reports.view` permission and commercial reports entitlement. Individual member, membership, attendance and finance sections are loaded only when their respective view permissions are present. Branch and date scope are enforced by backend queries; the browser is not an authorization boundary.

`Gymvoryn.Application/Reporting/BusinessAnalytics.cs` owns aggregation over typed facts. Date ranges are inclusive `DateOnly` endpoints, limited to 366 days, and the current default derives the tenant's configured timezone. The service returns aggregates without member identifiers. `FinancialAnalyticsBuilder` reads journal events in that same bounded range and keeps collections, invoice charges, other income and expenses distinct.

The current contract is a fixed branch summary. Reusable catalogued report definitions, comparison periods, cross-branch scope, server pagination/sorting/search, saved preferences, scheduled report jobs, platform analytics and query-performance qualification are not implemented. SQL execution and forced RLS remain PostgreSQL release gates.

## Saved report and scheduled report boundary

Saved report preferences are owned by an account within a tenant, carry bounded branch IDs, date-range/comparison/output settings and are reauthorized when accessed. Report data is generated through the existing authorized CSV/XLSX endpoint. At this increment, only a single-branch execution is supported, comparison is stored but not computed, and custom parameters must be empty.

A cloud migration declares forced-RLS preference, schedule and run tables with tenant/account/branch references. The migration has not been executed against PostgreSQL. Schedule configuration supports daily, weekly and monthly cadence, timezone validation, next-occurrence planning, enabled state and bounded retry metadata. There is no worker to claim due schedules, generate reports, retry, recover after restart, or publish generated in-app run history. It must remain marked `not-configured` until those components and their database behavior exist.

## PDF dependency decision

PDFsharp 6.2.4 is identified by its NuGet listing and source tag as MIT licensed and compatible with .NET 10. The package declares a minimum `System.Security.Cryptography.Pkcs` dependency at 8.0.1, for which published advisories exist. NuGet reachability prevented package acquisition, complete transitive license/advisory review, and validation of a patched compatible dependency graph. No PDF library or font was added. Noto Latin-Greek-Cyrillic coverage does not establish Urdu glyph/shaping support. No PDF output is implemented or verified.

### Migration count and security script correction

`20270107010001_CloudSavedReports` is a legitimate cloud migration, ordered after `20270106010001_CloudAccessSettings`; there is no corresponding local migration. The local and cloud migration inventories are 11 and 15 respectively. It adds three custom raw SQL tables with forced RLS and tenant policies; the EF model snapshot does not include these SQL-managed tables because no EF entity model was changed. The persistence consistency test now checks this inventory/order and 23/32 local/cloud RLS and tenant-policy counts. It also checks the tenant/account/schedule ownership references and role grants.

The initial migration's cascade and DELETE grants conflicted with the existing security consistency assertions. The source now uses RESTRICT FKs, no DELETE grant, partial active-record indexes, and soft deletion for preferences and schedules. Report-run FKs keep schedule/report/account ownership linked. Database execution remains unverified.

The persistence test was corrected for the registered cloud-only report migration, but external test execution against the new source remains required. `ec21e1c` contains the fix and passed a full Release solution build. The prior owner result failed before the fix; the sandbox testhost still fails collector communication before test execution.
