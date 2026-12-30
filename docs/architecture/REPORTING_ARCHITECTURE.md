# Reporting architecture

The reporting API is `GET /api/v1/gym/reports` in `Gymvoryn.Infrastructure/Identity/ReportsApi.cs`. It requires an authorized branch, the `reports.view` permission and commercial reports entitlement. Individual member, membership, attendance and finance sections are loaded only when their respective view permissions are present. Branch and date scope are enforced by backend queries; the browser is not an authorization boundary.

`Gymvoryn.Application/Reporting/BusinessAnalytics.cs` owns aggregation over typed facts. Date ranges are inclusive `DateOnly` endpoints, limited to 366 days, and the current default derives the tenant's configured timezone. The service returns aggregates without member identifiers. `FinancialAnalyticsBuilder` reads journal events in that same bounded range and keeps collections, invoice charges, other income and expenses distinct.

The current contract is a fixed branch summary. Reusable catalogued report definitions, comparison periods, cross-branch scope, server pagination/sorting/search, saved preferences, scheduled report jobs, platform analytics and query-performance qualification are not implemented. SQL execution and forced RLS remain PostgreSQL release gates.
