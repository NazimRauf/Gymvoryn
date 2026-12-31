# Report Center guide

The Reports view includes custom date filters, a permission-filtered branch report, daily activity, tenant-local hour/weekday/weekday-hour observation tables, journal-based finance summaries, capped due-date aging, recorded payment-method totals, aggregate CSV and genuine XLSX downloads. The XLSX includes the accessible-data-equivalent attendance heatmap and a time-slot usage sheet. Receivable aging is unavailable when its bounded history source exceeds the configured cap.

Operators with multiple authorized branches can select a 2–32 branch comparison. The backend rechecks authorization for every branch. Member account totals use each member's stored home branch, attendance uses visit branch, and a member who visits multiple branches appears in each relevant row. Missing permission or source cap results display unavailable rather than zero.

Logical time-slot analytics use direct-member access policy slots with policy revision as of the recorded observation. Each observation counts toward at most one overlapping slot. Package-based, inherited/restrict and incomplete history cases are explicitly unavailable. These are software observations and desired-policy correlations; they do not prove physical attendance, device enforcement or current occupancy.

The report endpoint returns backend data; the browser does not create production figures. Saved reports, scheduling, PDF, forecasts, platform analytics, detailed access/device/staff reports, pagination/drill-down and real PostgreSQL/RLS qualification remain open.

## Saved and scheduled reports (current boundary)

Users with report-view permission can save, edit, list, delete and run account-owned settings for one branch. Every operation checks tenant, account, current branch grants and relevant report/export permissions. Stored preferences include report type, branch, date preset/custom range, comparison preference, currency, output format and an empty-only parameter object; they do not store report rows. A run resolves the range using the tenant timezone and then calls the existing CSV/XLSX export path. The comparison is not yet calculated.

Schedule records can be configured with daily, weekly or monthly cadence, a timezone, local time, weekday or month day, enabled state and bounded retry metadata. The service calculates a next occurrence with DST-gap handling. Automatic execution is not implemented. There is no due-job worker, retry state machine, durable artifact/run retrieval, schedule page, or external delivery. Do not use the schedule configuration API as evidence of scheduled output. PostgreSQL migration/RLS and account authorization require isolated database verification.

## Prompt 60 status

The owner-reported failure was a migration inventory assertion, not an application data test: after `CloudSavedReports` was added, cloud migration count is 15 rather than 14; local remains 11. The revised persistence test also protects cloud-only order, forced RLS/policy totals, no cascading deletes, restricted grants, and report ownership FKs. Owner must rerun after rebuild because sandbox VSTest again executed zero tests.

PDFsharp 6.2.4's official NuGet metadata says MIT/net10, with minimum Logging.Abstractions 8.0.3 and Pkcs 8.0.1. The isolated review set pins both relevant Microsoft dependencies and Logging's net10 dependency to 10.0.16. Keep this review in a temporary project; do not modify application dependencies until the owner-run restore and advisory scan are clear. No PDF has yet been generated.

## Current verification

At the pre-fix `33940cb` revision, owner-reported backend results were 308 discovered, 265 passed, 1 failed, 42 skipped. The failure was migration inventory expected 14/found 15. `ec21e1c` updates the test and migration boundaries; the full Release build passed, but there is not yet an xUnit result for this fix. Do not present scheduled reporting or PDF as available. See `docs/roadmap/CURRENT_TASK.md` for the exact normal PowerShell commands.
