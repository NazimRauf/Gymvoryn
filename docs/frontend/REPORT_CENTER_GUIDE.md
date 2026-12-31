# Report Center guide

The Reports view includes custom date filters, a permission-filtered branch report, daily activity, tenant-local hour/weekday/weekday-hour observation tables, journal-based finance summaries, capped due-date aging, recorded payment-method totals, aggregate CSV and genuine XLSX downloads. The XLSX includes the accessible-data-equivalent attendance heatmap and a time-slot usage sheet. Receivable aging is unavailable when its bounded history source exceeds the configured cap.

Operators with multiple authorized branches can select a 2–32 branch comparison. The backend rechecks authorization for every branch. Member account totals use each member's stored home branch, attendance uses visit branch, and a member who visits multiple branches appears in each relevant row. Missing permission or source cap results display unavailable rather than zero.

Logical time-slot analytics use direct-member access policy slots with policy revision as of the recorded observation. Each observation counts toward at most one overlapping slot. Package-based, inherited/restrict and incomplete history cases are explicitly unavailable. These are software observations and desired-policy correlations; they do not prove physical attendance, device enforcement or current occupancy.

The report endpoint returns backend data; the browser does not create production figures. Saved reports, scheduling, PDF, forecasts, platform analytics, detailed access/device/staff reports, pagination/drill-down and real PostgreSQL/RLS qualification remain open.
