# Report Center guide

The Reports view includes custom date filters, a permission-filtered branch report, daily activity, tenant-local hour/weekday/weekday-hour observation tables, journal-based finance summaries, capped due-date aging, recorded payment-method totals, aggregate CSV and genuine XLSX downloads. The XLSX includes the accessible-data-equivalent attendance heatmap and a time-slot usage sheet. Receivable aging is unavailable when its bounded history source exceeds the configured cap.

Operators with multiple authorized branches can select a 2–32 branch comparison. The backend rechecks authorization for every branch. Member account totals use each member's stored home branch, attendance uses visit branch, and a member who visits multiple branches appears in each relevant row. Missing permission or source cap results display unavailable rather than zero.

Logical time-slot analytics use direct-member access policy slots with policy revision as of the recorded observation. Each observation counts toward at most one overlapping slot. Package-based, inherited/restrict and incomplete history cases are explicitly unavailable. These are software observations and desired-policy correlations; they do not prove physical attendance, device enforcement or current occupancy.

The report endpoint returns backend data; the browser does not create production figures. Saved reports, scheduling, PDF, forecasts, platform analytics, detailed access/device/staff reports, pagination/drill-down and real PostgreSQL/RLS qualification remain open.

## Saved and scheduled reports (current boundary)

Users with report-view permission can save, edit, list, delete and run account-owned settings for one branch. Every operation checks tenant, account, current branch grants and relevant report/export permissions. Stored preferences include report type, branch, date preset/custom range, comparison preference, currency, output format and an empty-only parameter object; they do not store report rows. A run resolves the range using the tenant timezone and then calls the existing CSV/XLSX export path. The comparison is not yet calculated.

Schedule records can be configured with daily, weekly or monthly cadence, a timezone, local time, weekday or month day, enabled state and bounded retry metadata. The service calculates a next occurrence with DST-gap handling. Automatic execution is not implemented. There is no due-job worker, retry state machine, durable artifact/run retrieval, schedule page, or external delivery. Do not use the schedule configuration API as evidence of scheduled output. PostgreSQL migration/RLS and account authorization require isolated database verification.
