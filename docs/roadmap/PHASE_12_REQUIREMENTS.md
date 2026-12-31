# Phase 12 requirements and continuation checklist

Project: Gymvoryn â€” Power Your Fitness Business.

Acceptance baseline: Prompt #50, supplied 2026-12-31. This file is the durable continuation source; it does not depend on the chat transcript.

## Status vocabulary

- **Implemented** â€” source behavior exists.
- **Unit verified** â€” meaningful automated tests passed for that software behavior.
- **Database verified** â€” execution passed against an approved isolated PostgreSQL environment.
- **Partially implemented** â€” some listed behavior exists; details and omissions are recorded.
- **Deferred** â€” known but not currently qualified or available.
- **Unavailable** â€” no implementation/provider/evidence exists.

Use `[x]` only for status supported by current source or actual verification. Skipped PostgreSQL tests are never passed tests. Update this checklist after each checkpoint.

## Verified starting state

- Start HEAD `6d9764a`, branch `main`; existing Phase 12 tranche is `a95ab64` plus report checkpoint `6d9764a`.
- Existing test baseline: backend 286 discovered / 244 passed / 42 PostgreSQL skipped; Gym Web 31 passed; SuperAdmin 18 passed; 335 discovered / 293 passed / 42 skipped / 0 failures. Release build 0 warnings/errors.
- Existing implementation: `Gymvoryn.Application/Reporting/BusinessAnalytics.cs`, `Gymvoryn.Infrastructure/Identity/ReportsApi.cs`, Gym Web `BusinessReports.tsx`, unit tests and initial docs. Only basic branch aggregates, memberships, recorded entry counts, permission-gated finance, daily table/chart and CSV export exist.
- Current checkout preserves modified `Gymvoryn.slnLaunch` and `docs/PHASE_10F_COMPLETION_REPORT.md`; private untracked `docs/GYMVORYN_HANDOVER.md`, `docs/GYMVORYN_USER_LOGINS.md`, and `.pdf` remain unread and untracked.
- Approved isolated PostgreSQL 17 has not been verified available. Do not provision repeatedly or use production.
- Preserve 17 solution projects and 74 device candidates (ZKTeco 36, Hikvision 21, Dahua 17).

## Progress checklist

### 7. Reporting architecture

- [ ] Report definitions and parameters: **Partially implemented** (fixed summary contract only).
- [ ] Metric definitions: **Partially implemented** (basic metrics documented).
- [ ] Date, tenant, branch scopes and authorization: **Partially implemented**; tenant/branch checks exist for single and comparison reports; PostgreSQL/RLS execution remains unverified.
- [ ] Aggregation, pagination, sorting and filtering: **Partially implemented**; server aggregation and date filter exist, no report pagination/sort/search.
- [ ] Export requests and audit history: **Partially implemented** (aggregate CSV/audit only).
- [ ] Saved report preferences: **Unavailable**.
- [ ] Scheduled report planning: **Unavailable**.
- [ ] Separate gym analytics from SaaS analytics: **Partially implemented** (gym only; platform analytics unavailable).

### 8. Date/time filters

- [ ] Today, yesterday, this/last week, this/last month, this quarter, this/last year, custom range: **Partially implemented** (custom inclusive dates only).
- [x] Previous equivalent period/month/year comparisons: **Implemented; new xUnit cases compiled but current VSTest did not execute**. Report API, manual saved execution, scheduled CSV/XLSX, Report Center, CSV, XLSX and PDF summary accept the comparison mode; current/previous financial, membership, attendance and package-balance metrics are permission-scoped.
- [ ] Authorized branch timezone, Asia/Karachi default, inclusive-start/exclusive-end rules: **Partially implemented** (tenant day and inclusive DateOnly endpoints; no preset boundary API).
- [ ] Midnight, overnight, month/leap-year/timezone changes and incomplete-period semantics: **Partially implemented** (daily dates only; no session attribution).
- [x] Never compare unequal period lengths as equivalent: **Implemented in source**; unequal calendar periods retain actual totals but withhold total percentage and provide normalized daily-average percentage. Historical data coverage is not independently attested.

### 9â€“11. Financial, P&L and cash flow

- [ ] Revenue/expense/collection/other income/refund/receivable/advance/account/opening/transfer/register/period reports and daily/month/year summaries: **Partially implemented**; range collections/refunds, invoice charges, other income, operating expense, management result, aggregate cash movement, capped due-date aging, account journal movements and recorded payment-method grouping are present. Closing balances, cashier attribution and period rollups remain unavailable.
- [ ] Exact decimals, append-only ledger, transfers excluded, opening balances excluded from period income, advances/refunds/reversals handled: **Unit verified** for the `BusinessAnalyticsTests` cases externally run by the owner (12 discovered/12 passed at checkpoint 12.10); database durability and accounting review remain unverified.
- [ ] P&L distinguishes cash, invoiced/recognized revenue, receivables, advances/deferred payments, refunds, operating costs and net operating result: **Partially implemented**; management result is invoice charges plus other income less operating expenses, with collections and refunds separate; statutory recognition and receivables/advances reconciliation are not implemented.
- [ ] Recognition rules and non-statutory/accounting-review limitation: **Partially implemented** in existing finance docs; Phase 12 definition needed.
- [ ] Cash inflows/outflows, opening/closing, net movement, account/branch movement and methods; internal transfers separate: **Partially implemented**; aggregate external cash movement excludes opening balances and internal transfers; opening/closing balances, account/branch detail and payment-method breakdown are not implemented.

### 12. Payments and receivables

- [ ] Paid/partial/unpaid/overdue invoice, refund, advance, balances, collections, payment method and cashier reports: **Partially implemented**; report now includes outstanding aging buckets only. Invoice status detail, advances, method and cashier report remain unavailable.
- [ ] Aging current / 1â€“30 / 31â€“60 / 61â€“90 / over 90 using actual due date or documented rule: **Implemented** from actual due dates and existing `MemberLedger` allocations, under a 2,000 source-event cap; over-cap data is explicitly unavailable. Direct database and xUnit verification remain pending.
- [ ] No fabricated overdue status: **Implemented** as a constraint; aging not implemented.

### 13â€“16. Membership, retention, growth and packages

- [ ] Registered, active, expired, frozen, suspended, cancelled, archived members; new registrations/memberships, renewals, expiries, duration, package distribution: **Partially implemented**; current account and membership statuses, assignments, renewals, active package counts and cumulative 7/15/30 day expiry counts from active versioned term dates exist; archived-member/duration metrics remain unavailable and new expiry test is not yet executed.
- [ ] Member-vs-membership counts and unique identity rules: **Partially implemented** (accounts and periods are separate; broader analysis incomplete).
- [ ] Expiry 7/15/30 days, renewal/retention/churn, returning/reactivated members and cohorts: **Partially implemented**; distinct-member 30-day renewal retention uses complete observation windows and returns unavailable for zero denominator. Its case passed in the owner-reported 12/12 external xUnit run. Churn, returning/reactivated cohorts remain unavailable; expiry is not churn.
- [ ] Growth by period/branch/package and net growth: **Partially implemented** (new registrations by day only; no branch comparison/net growth).
- [ ] Registration source only if data exists; no invented demographics: **Implemented** as a constraint; source metrics unavailable.
- [ ] Package popularity/sales/renewal/invoice/collection/outstanding/history using historical versions: **Partially implemented** (active membership counts by package code and stored historical version; sales, invoice/collection/outstanding and cohort comparisons remain unavailable).
- [ ] No invented package cost/profitability: **Implemented** as a constraint.

### 17â€“19. Attendance, time slots and capacity

- [ ] Daily/weekly/monthly, unique visitors, confirmed visits, entry/exit, manual/device, unknowns, duplicates, denied decisions, corrections: **Partially implemented**; daily eligible observations and unique members plus hour/weekday observation buckets in tenant timezone exist. Confirmed physical visits, source splits, unknown/duplicate/denial categories remain unavailable; the new time aggregate test is not yet executed.
- [ ] Separate observations from physical visits; scans/policy previews do not count as visits; synthetic excluded from production metrics: **Partially implemented** (entry rows with denied/reentry/corrections excluded, but synthetic provenance exclusion and full observation classes remain incomplete).
- [ ] Hour/weekday/slot heatmap/peak/quiet, assigned/eligible/visiting members, confirmed visits, package schedules, utilization, overnight: **Partially implemented**; backend response and accessible table include weekday/hour observations. Direct-member slot policy history reports assigned members at period end and attributed observations; package policies, eligibility, slot peak/quiet and physical confirmation remain unavailable. XLSX now includes heatmap and slot usage sheets.
- [ ] Multiple slots, overlaps and attribution without double counting: **Partially implemented**; policy revision is selected as of each observation, each observation maps to at most one open slot (shortest duration then slot ID), and the builder has direct-harness checks for overlap, overnight and history changes. New xUnit cases require external run.
- [ ] Assigned/eligible/visiting/confirmed/current occupancy distinct: **Unavailable** beyond basic wording; no occupancy inference from daily visits.
- [ ] Optional facility/session capacity, utilization and historical peak: **Unavailable**; no safety-certified occupancy claim.

### 20â€“21. Access and device analytics

- [ ] Authorization allow/deny and safe reason summaries, expiry/payment/slot/branch/door/visit-limit denials, pending deployment/revocation/stale revisions: **Unavailable** in reports.
- [ ] Synthetic provenance: **Partially implemented** in device foundation; no analytics integration.
- [ ] Device vendor/model, evidence-based availability/contact, processing/sync, unknown user, gaps, clock drift, enrollment, pending revisions, qualification and standalone capability: **Unavailable** as a report module.
- [ ] Never invent online or physical qualification: **Implemented** as a constraint.

### 22â€“24. Branch, staff and backup

- [ ] Authorized comparisons for revenue, expenses, collections, receivables, members, new/renewals, attendance/peak, device and backup health: **Partially implemented**; bounded API/UI comparison now covers home-branch member counts, visit-branch observations and journal financial totals. Receivables, renewals, peaks, device and backup comparisons remain unavailable.
- [ ] Authorized branch filtering and multi-branch member attribution (home vs visit): **Implemented in source**; endpoint requires each requested branch be in the caller’s authorized set, limits requests to 2–32 branches, and labels home vs visit attribution. Database/RLS authorization still requires PostgreSQL verification.
- [ ] Staff registration/renewal/collection/expense/correction activity: **Unavailable** as aggregate report.
- [ ] Trainer reporting only when real assignment/session data exists; no invented payroll: **Unavailable**; preserve constraint.
- [ ] Backup last success/verification/failures/overdue/destination/history/restore test/readiness: **Unavailable** in the Business Report Center; Phase 11 Backup Center remains separate.
- [ ] Do not label synthetic restore or planning RPO/RTO as actual: **Implemented** as a constraint.

### 25â€“27. Dashboard, visualizations and Report Center

- [ ] Owner KPIs (collections, defined revenue, expense, management result, receivables, members, expiry, renewal, today's confirmed visits, peak, sync and backup): **Partially implemented** (basic counts and income/expenses/collections only).
- [ ] Date/branch/comparison/drill-down, explanations, loading/empty/error/unavailable, refresh timestamp: **Partially implemented** (custom date, current branch, basic states; no comparison/drill-down/refresh timestamp).
- [ ] Revenue/expense/collection/member/package/branch/attendance/heatmap/payment/aging charts with accessible table alternatives, responsive/theme/locale and local assets: **Partially implemented** (entry bar chart plus table only).
- [ ] Report Center categories financial/membership/attendance/access/devices/branches/staff/backup, search/categories/filters/pagination/sort/drill-down/descriptions/export/print/saved preferences: **Partially implemented** (basic Reports page only).
- [ ] No sensitive report content in browser storage: **Implemented** (query cache only in-memory; verify any additions).

### 28â€“30. Export and print

- [ ] Genuine multipage branded PDF, metadata, pages, local fonts and Unicode: **Unavailable**.
- [ ] Urdu shaping only if verified: **Implemented** as a constraint; no verified PDF Urdu shaping.
- [ ] Genuine XLSX with typed cells, headings, totals, metadata, widths, freeze panes; licensing and formula safety: **Partially implemented**; aggregate workbook includes Summary, Daily activity, account movements, payment methods, a 168-cell attendance heatmap, and explicit time-slot availability/usage. Updated heatmap/time-slot cells passed direct harness invocation; xUnit and endpoint authorization are not yet verified for this update.
- [ ] CSV escaping, UTF-8, Unicode, stable columns, formula protection, scope; print and long report tests: **Partially implemented** (numeric/date aggregate CSV only; print/long Unicode export not available).

### 31â€“34. Performance, saved/scheduled, forecasting and platform analytics

- [ ] Bounded ranges/exports, server aggregation, pagination, sorting/filtering, cancellation, timeouts, concurrency and justified indexes: **Partially implemented** (366-day limit and server aggregation; no export row cap/timeout/pagination; performance unmeasured).
- [ ] Saved preferences, scheduled daily/weekly/monthly/expiry/overdue/backup reports and authorized delivery: **Unavailable**. No provider delivery claim.
- [ ] Transparent expiry, potential renewal, scheduled collections, receivables/trends forecasts: **Partially implemented**; 30-day renewal exposure uses stored package price for unambiguous active renewable terms and scheduled invoice exposure uses actual due dates and ledger balances. Historical collection trend and broader forecasting remain unavailable.
- [ ] Separate actuals and estimates; no AI or guaranteed revenue claims: **Implemented** as a constraint.
- [ ] SuperAdmin tenant/installation/plan/SaaS revenue/MRR/ARR/cancellations/growth/device/license/sync/backup KPIs with privacy: **Partially implemented**; actual tenant status and 12-month registration counts plus subscription counts, plan-version distribution, cancellation count and recurring MRR/ARR are shown from platform data. Installation/device utilization, aggregate license/sync/backup qualification and database execution remain open.

### 35â€“37. Security, offline and database

- [ ] Tenant/branch/RLS/runtime-role/MFA/role/licensing/audit protections: **Partially implemented** in existing foundations; report endpoint has branch checks but database qualification is deferred.
- [ ] Authorization at query/export boundaries; sensitive data exclusions; export audit: **Partially implemented** (existing API checks and aggregate CSV audit; DB verification deferred).
- [ ] Offline freshness, last sync, pending/incomplete/cloud-only and stale financial states: **Unavailable** in reports. Do not enable offline staff auth or disconnected financial posting.
- [ ] Reuse schemas; migrations/indexes only when necessary; cloud/local migration independence and forced RLS: **Deferred** (no Phase 12 migrations currently).

### 38. Device sync future requirement

- [ ] Persist `docs/architecture/BIDIRECTIONAL_DEVICE_SYNC.md` as mandatory future commercial release scope: **Deferred**.
- [ ] Document member ID/name/RFID/protected PIN, validity, multiple slots, weekdays, branch/door permission provisioning; renew/expiry/freeze/suspension/payment/schedule/revocation reconciliation; offline queue/retry/idempotency/readback; on-device biometric enrollment; no cross-vendor template assumptions/raw biometric sync; no unqualified writes: **Deferred documentation requirement**. Do not begin hardware integration in Phase 12.

### 39. Preserve Phase 11 blockers

- [ ] Real PostgreSQL backup/restore, branch importer/cutover, independent recovery custody/new-PC, category completeness, media, network/offsite, immutability, incremental/WAL/PITR and measured RPO/RTO: **Deferred**; preserve in release blockers.

### 40. Automated tests

- [ ] Decimal/refund/transfer/opening/advance/aging/zero denominator: **Partially implemented**; aging builder and tests are added, but xUnit did not connect to testhost so they are not executed; advance and zero-denominator tests remain absent.
- [ ] Unique counts, package historical versions, renewals/retention: **Partially implemented** (basic unique/renewal aggregation only).
- [ ] Date/leap/timezone, slot overlap/overnight/peak: **Partially implemented** (range and daily unit tests; no timezone/slot analytics).
- [ ] Duplicate/synthetic attendance, branch attribution, authorization/isolation: **Partially implemented** (no DB report auth run).
- [ ] PDF/XLSX/CSV/large limits/cancel/dashboard empty/unavailable/SuperAdmin/MRR/ARR: **Partially implemented**; CSV plus genuine XLSX. XLSX file structure/types/formula text handling verified by direct exporter harness; PostgreSQL endpoint authorization deferred. PDF and platform metrics remain unavailable.

### 41. Verification

- [ ] Full Release build and backend/Gym Web/SuperAdmin suites after each source tranche: **Partially implemented**; record new actual results below per checkpoint.
- [ ] Focused report/finance/member/attendance/access/device/backup suites: **Partially verified**; owner reports a normal VS Developer PowerShell xUnit run of `BusinessAnalyticsTests` with 12 discovered/12 passed/0 failed/0 skipped, xUnit adapter 3.1.4, .NET 10.0.16, 3.0667s. This predates the new slot tests and updated XLSX assertions. Codex VSTest still fails pre-discovery; do not count direct harness methods as xUnit.
- [ ] Gym Web 31/31 and SuperAdmin 18/18, both production builds and app ESLint checks passed for this increment. Existing offline npm audits reported 0 vulnerabilities per app. NuGet advisory scan is blocked by unavailable nuget.org. XLSX changes were direct-harness exercised; CSV file content, disconnected bundle and Chrome workflows remain unverified; PDF does not exist.
- [ ] Report discovered/executed/passed/failed/skipped without overlap; skips are not passes: **Implemented** as reporting requirement.

### 42. Checkpoints

- [x] Existing Phase 12 checkpoint `a95ab64` reporting foundation.
- [x] Existing verification record `6d9764a`.
- [x] 12.2 finance, 12.3 membership expiry, 12.4 attendance hour/weekday, and 12.5 capped receivable-aging foundations have local checkpoints with partial verification only.
- [ ] Remaining Phase 12: package sales/collections, logical multi-slot utilization, device/access and branch comparisons, full dashboard, PDF, saved/scheduled reports, forecasts, platform analytics and complete regression/handover.
- [ ] Stage explicit intended files, inspect staged names, no private files, no push.

### Continuation checkpoint 12.8 â€” package version reporting

- [x] Aggregate active memberships by package code and historical version snapshot (`Code@vN`). **Implemented; backend test-project Release build passed. New xUnit test compiles but was not executed.**
- [x] Display versioned active counts in an accessible Gym Web table; keep package membership counts distinct from invoice totals and collections. **Implemented; Gym Web 31/31 tests, build and ESLint passed.**
- [ ] Execute package-version regression test: **Deferred** because VSTest testhost failed to connect after 10 seconds; exit code 1, zero test cases executed.
- [ ] Verify report against isolated PostgreSQL, forced RLS and authorized branch data: **Deferred** (no approved environment).
- [ ] Continue remaining Phase 12 analytics, PDF/XLSX, scheduling and SuperAdmin scope: **Partially implemented / unavailable** as detailed above.
- Checkpoint hash: `f052264` (`Report active membership counts by package version`).
- Continuity record checkpoint: `c48a031`.
- Follow-up implementation after resume HEAD `a9a829e`: account journal movement table; complete-window 30-day renewal retention with explicit denominator and null zero-denominator; weekday-by-hour attendance observation heatmap; genuine XLSX download from the authorized endpoint. Source: `Gymvoryn.Application/Reporting/BusinessAnalytics.cs`, `Gymvoryn.Infrastructure/Identity/ReportsApi.cs`, `ReportXlsxExporter.cs`, `frontend/BusinessReports.tsx`, and `frontend/client.ts`.
- Verification: five focused C# test bodies passed via direct .NET harness; they are not xUnit tests-run. Backend test project Release build passed; VSTest still aborts before discovery. Full solution Release build passed 0 warnings/errors using process-local `NUGET_PACKAGES` to the cache containing the pinned JS SDK. Gym Web 31/31 and SuperAdmin 18/18 passed; both app builds and ESLint passed. Both offline npm audits reported 0 vulnerabilities. NuGet advisory scan remains unavailable due failed connection to `api.nuget.org:443`.
- Retention rate is not churn: numerator is distinct cohort members with a renewal start from expiry through 30 days; denominator is distinct members whose latest eligible expired membership ends in the report period and has 30 days of follow-up by report end. No eligible cohort returns null. Physical entry and logical time-slot membership attribution are not inferred by the heatmap.
- Database report endpoint authorization, PostgreSQL/RLS, export endpoint execution and NuGet advisory status remain deferred or unavailable. Source changes await explicit-file local checkpoint.
- Current follow-up adds external/opening/transfer account movement summaries, distinct-member 30-day renewal retention, weekday-hour attendance heat cells and authorized XLSX download. These source changes are **Implemented**; focused C# test bodies were directly invoked and passed (5 methods), but none count as xUnit execution. Gym Web latest suite passed 31/31; SuperAdmin latest suite passed 18/18. Full solution Release build passed with 0 warnings/errors using process-scoped `NUGET_PACKAGES=C:\Users\Techno One IT\.nuget\packages`.
- Testhost cause is now evidenced: host diagnostics show `SocketException (10013)` at `TestRequestHandler.InitializeCommunication` on the loopback handshake before test discovery. A normal user PowerShell run is required to determine whether this restriction is sandbox-specific. NuGet connectivity check exits 7 before TLS; audit remains unavailable.

### 43. Required documentation

- [x] `docs/roadmap/PHASE_12_REQUIREMENTS.md` â€” acceptance checklist exists and must be updated after each checkpoint.
- [ ] `docs/PHASE_12_COMPLETION_REPORT.md` â€” partial; continue updating current state and evidence.
- [x] `docs/architecture/REPORTING_ARCHITECTURE.md` â€” documented, with unavailable behavior explicit.
- [x] `docs/architecture/METRIC_DEFINITIONS.md` â€” metric definitions documented; unavailable metrics explicit.
- [x] `docs/architecture/FINANCIAL_REPORTING.md` â€” updated; accounting qualification remains open.
- [x] `docs/architecture/MEMBERSHIP_ANALYTICS.md` â€” documented; retention/package gaps remain.
- [x] `docs/architecture/ATTENDANCE_ANALYTICS.md` â€” updated; physical attendance is not inferred.
- [x] `docs/architecture/TIME_SLOT_ANALYTICS.md` â€” documented; slot attribution remains unavailable.
- [x] `docs/architecture/REPORT_EXPORTS.md` â€” CSV and genuine XLSX documented and exporter harness checked; PDF remains unavailable.
- [x] `docs/architecture/PLATFORM_ANALYTICS.md` â€” documented; SuperAdmin analytics remain unavailable.
- [x] `docs/architecture/BIDIRECTIONAL_DEVICE_SYNC.md` â€” mandatory future commercial release scope preserved; physical writes remain disabled.
- [x] `docs/security/REPORT_SECURITY.md` â€” documented; database/export qualification deferred.
- [x] `docs/frontend/REPORT_CENTER_GUIDE.md` â€” documented; current Report Center is partial.
- [x] `docs/frontend/BUSINESS_DASHBOARD_GUIDE.md` â€” documented; dashboard is partial.
- [x] `docs/operations/REPORTING_GUIDE.md` â€” documented; current workflow is partial.
- [x] `docs/RELEASE_BLOCKERS.md` â€” updated; previous blockers retained.
### 44â€“46. Release and handover

- [ ] Preserve PostgreSQL/migration/RLS/report query/performance/authenticated workflow/accounting/backup/recovery/device/vendor/offline/financial blockers: **Deferred** until actual evidence.
- [ ] Final report must contain HEAD, modules, definitions, all analytics categories, Gym Web/SuperAdmin, export verification, saved/scheduled status, security, results, checkpoint hashes, requirement-by-requirement state, gaps, deferred verification, blockers and Phase 13 start point: **Deferred** until final handover.
- [ ] No production-readiness claim; no Phase 13 implementation without authorization: **Implemented** as a constraint.

## Checkpoint progress log

| Checkpoint | Hash | Result | Requirement updates |
|---|---|---|---|
| 12.1 recovered reporting foundation | `a95ab64` | Branch-scoped accounts/memberships/attendance/finance summaries, CSV, daily chart; tests and build passed; PostgreSQL skipped | Initial implementation only |
| 12.1 verification note | `6d9764a` | Baseline verification documented | Prompt #50 supersedes prior partial checklist |
| 12.2 financial aggregation | `7dd447b` | Backend Release test-project build passed (0 warnings/errors); Gym Web 31/31 tests and lint passed; SuperAdmin 18/18 tests and lint passed. Full solution wrapper build failed because `Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494` is unavailable; focused xUnit host did not return a result. | Journal-based management P&L/cash movement service and API/UI, unit tests added but not executed; finance scope and documentation updated. Aging/account/method and accounting qualification remain open. |
| 12.3 membership expiry metrics | `35e6d80` | Backend Release test-project build passed (0 warnings/errors); Gym Web production build, 31/31 tests and lint passed; xUnit execution did not return a result | Added versioned active-term expiry counts to the branch response and owner view. Expiry unit case is present but unexecuted; renewal/retention denominators remain deferred. |
| 12.4 attendance time aggregates | `cdb03d7` | Backend Release test-project build passed (0 warnings/errors); Gym Web and SuperAdmin production builds, 31/31 and 18/18 tests, and both app ESLint checks passed; focused xUnit remains without a result | Aggregate eligible observations by tenant-local hour and ISO weekday with accessible tables; no slot attribution or occupancy inference. |
| 12.5 receivable aging | `7f102b3` | Backend Release test-project build passed (0 warnings/errors); Gym Web/SuperAdmin builds, 31/31 and 18/18 frontend tests, and app lint passed; aging xUnit case not executed | Actual due-date aging through `MemberLedger`, with a strict 2,000 source-event bound and explicit unavailable response above it. Database/RLS and totals remain unverified. Added AGENTS and master/task/progress/requirements continuity files. |

| 12.9 financial/retention/heatmap/XLSX continuation | `11c2a93` | Full solution Release build passed 0 warnings/errors using process-local NUGET_PACKAGES; backend Release build passed; 5 C# test bodies passed via direct harness (not xUnit); Gym Web 31/31 and SuperAdmin 18/18 passed; both app builds/lint passed; offline npm audits 0/0 | Account movement by journal category, 30-day retention, weekday-hour observation heatmap and genuine authorized XLSX export. VSTest 10013, NuGet advisory network, PostgreSQL, PDF and remaining Phase 12 scope remain open. |
| 12.10 payment method journal breakdown | `aa1c413` | Owner reports normal VS Developer PowerShell xUnit: 12 discovered, 12 passed, 0 failed/skipped, 3.0667s, adapter 3.1.4, .NET 10.0.16. This predates the new slot tests/XLSX assertions. Sandbox VSTest still fails before discovery. | Recorded-method finance summary included in API, XLSX and accessible Report Center. |
| 12.11 authorized branch comparison and time-slot/XLSX analytics | `53db68c` | Full solution Release build 0 warnings/errors; Gym Web 31/31 and SuperAdmin 18/18, both production builds/lint passed. Three slot test methods and updated XLSX method passed by direct invocation only. Owner reports backend 295 discovered, 253 passed, 42 skipped, 0 failed, `--no-build`; local checkpoint DLL includes the slot test class but exact binary identity is not proven. | Branch comparison has server-side per-branch authorization and bounded queries. Direct-member policy revision attribution, deterministic one-slot overlap attribution and richer XLSX sheets are implemented. PostgreSQL/RLS remains unverified. |
| 12.12 package-aware slots and invoice/payment reporting | `063d49a` | Full Release build 0/0; rebuilt backend xUnit 300 discovered, 258 passed, 42 PostgreSQL skips, 0 failed; Gym Web 31/31 and build/lint passed. | Exact package/version access groups use membership state at observation time and period end. Ledger status totals include invoice paid/partial/outstanding/overdue/credited and payment/refund/advance values. Ambiguous policy/door cases remain explicitly unavailable; finance history is bounded at 2,000. PostgreSQL/RLS remains unverified. |
| 12.13 historical package invoice performance and non-renewal cohort | `f915e07` | Full solution Release build 0 warnings/errors; rebuilt backend xUnit 301 discovered, 259 passed, 42 PostgreSQL skips, 0 failed; Gym Web 31/31 and SuperAdmin 18/18. | Invoice totals, ledger allocations, credits and balances use stored membership period package versions; unmapped invoices are unattributed. Complete 30-day non-renewal count is separate from confirmed churn. PostgreSQL/RLS and broader reporting scope remain open. |
| 12.14 transparent 30-day exposure indicators | `ff2690a` | Focused forecast xUnit 1/1; full backend xUnit 302 discovered, 260 passed, 42 PostgreSQL skips, 0 failed; full solution Release build 0 warnings/errors; Gym Web 31/31, SuperAdmin 18/18; both production builds and ESLint passed. | Renewal exposure uses stored package-version price for unambiguous active renewable memberships and is explicitly not guaranteed revenue. Scheduled invoice balance uses actual due dates and ledger allocations. XLSX includes a forecast assumptions sheet. PostgreSQL/RLS remains unverified. |
| 12.15 platform tenant and SaaS analytics | `38ef1c7` | Previously reported rebuilt backend xUnit: 303 discovered, 261 passed, 42 PostgreSQL skips, 0 failed; full solution Release build 0 warnings/errors. Resumed sandbox VSTest matched the test DLL but stalled after discovery for 60 seconds with no result. Gym Web 31/31; SuperAdmin 19/19; both React builds and app ESLint passed. | Tenant registration growth, subscription plan-version distribution, cancellation count and normalized MRR/ARR are displayed from platform-scoped records. Tenant-growth SQL and authorization remain PostgreSQL-unverified. |

## Additional owner requirement preserved for Phase 13

`docs/roadmap/THEME_AND_ANIMATION_REQUIREMENTS.md` contains the additional mandatory acceptance checklist for ten premium themes, tenant/branch/account preference precedence, durable database-backed preferences and offline synchronization, appearance settings, accessible animation modes, SuperAdmin separation and required tests. Status is **Deferred to Phase 13 / not implemented or verified**. It was not included as Phase 12 implementation and Phase 13 has not started.

Update this table and corresponding status bullets at every subsequent local checkpoint.

### Prompt 59 continuation � saved reports and schedule configuration

- [x] Persist account-owned report preferences with report type, branch scope, range/custom dates, comparison preference, currency, format and opaque-empty parameter object. **Implemented in source** in `Identity/SavedReportPreferences.cs` and cloud migration `20270107010001_CloudSavedReports`; database migration/RLS execution is **Deferred**. Create, edit (optimistic version), delete, list and run-preflight endpoints recheck current report/export grants and branch scope. The Run URL is for the existing single-branch CSV/XLSX exporter; saved comparison is persisted but not calculated. Preferences do not contain report contents.
- [x] Add persisted daily/weekly/monthly schedule configuration and timezone-aware next-occurrence planning with bounded retry metadata. **Partially implemented**: migration and authenticated owner-scoped read/create/update APIs exist, with account/report/branch ownership, timezone validation, cadence validation, optimistic version, retry bounds, and DST gap/ambiguity handling. No scheduled-report hosted worker, automatic run claim, persisted generated artifact, in-app generated history API, restart recovery or recipient delivery exists; the API explicitly returns `execution: not-configured`. Do not mark automatic scheduled execution complete.
- [ ] Execute new saved-report and schedule rule xUnit tests: **Deferred**. Full solution Release compilation succeeded, but bounded VSTest failed to connect to its data-collector process after 10 seconds; 0 test cases executed. Do not treat compilation or direct invocation as xUnit.
- [ ] Implement genuine PDF and inspect generated output: **Unavailable**. NuGet access prevented acquisition. Reviewed exact PDFsharp 6.2.4 listing/source reports MIT and net10 compatibility, but its minimum Pkcs dependency 8.0.1 has published advisories. Full transitive-license/advisory review and a patched compatible dependency graph are not established. Noto Latin-Greek-Cyrillic OFL assets do not cover Urdu; Urdu shaping remains unverified. No dependency, font, PDF file or PDF claim was added.
- [ ] Extend SuperAdmin installation/device/license/sync/backup metrics: **Partially implemented**; existing tenant growth, subscription plans/cancellations and SaaS MRR/ARR remain, but this increment did not add the missing operational aggregates.
- [x] Saved report frontend controls: **Implemented in source** for account-owned create/edit/delete/list/run of single-branch CSV/XLSX preferences; Gym Web suite passed 32/32 in this session. Schedule configuration controls and actual scheduled output/history remain unavailable.
- [ ] Verify cloud migration, tenant RLS, account/branch authorization and cross-tenant/branch behavior against approved isolated PostgreSQL: **Deferred**.
- Checkpoint source to follow after explicit staging review; preserve the schedule worker and PDF gaps in the release blockers.

| 12.16 saved report preferences and schedule configuration | `014adcb` | Full solution Release build 0 warnings/errors; Gym Web 32/32, SuperAdmin 19/19; both production builds and ESLint passed. VSTest focused attempt failed before executing cases (collector connection timeout, exit 1, 0 executed). | Cloud migration declares account-owned preferences, schedule configuration and run metadata with forced RLS. Saved report list/create/edit/delete/run-preflight and daily/weekly/monthly schedule configuration/next-occurrence planning exist. Actual migration execution, scheduled worker, run retrieval/history and PDF remain open. |

### Prompt 60 verification recovery update

- Owner's external full backend run at reported HEAD `33940cb`: **308 discovered, 265 passed, 1 failed, 42 skipped**. The failed case is `PersistenceTests.ModelsAndSecurityScriptsAreConsistent(local: false)`, assertion at source line 29 (cloud migration count expected 14, actual 15). These counts describe the pre-fix external assembly and are not results for the changed source below.
- Inspection confirms `20270107010001_CloudSavedReports` is a legitimate cloud-only migration after `CloudAccessSettings`. It leaves the local chain unchanged, uses raw SQL tables (therefore does not alter the EF business model snapshot), adds three forced-RLS tenant-scoped tables, and adds three tenant-scope policies. Expected inventories are now 11 local / 15 cloud; expected forced-RLS and tenant policy totals are 23 local / 32 cloud. Test assertions also pin the chain ordering.
- Inspection found additional defects the same regression guards: the migration used `ON DELETE CASCADE`, inconsistent with the no-cascade invariant; runtime grants included DELETE; and scheduled report records did not have ownership FKs. Source now uses RESTRICT FKs, composite schedule/report/account run references, no DELETE grants, partial unique indexes for active names/schedules, and soft-delete lifecycle updates. The consistency test now asserts local/cloud separation, inventory, order, RLS counts, expected runtime grants and ownership references.
- The full solution Release build after these changes passed with 0 warnings/errors. A bounded filtered VSTest attempt still failed connecting to the data collector after 10 seconds, exit 1, 0 test cases executed. The revised consistency test is therefore **not xUnit verified yet**; owner must rerun with a freshly rebuilt assembly. Keep the 42 PostgreSQL-dependent skips deferred.
- Owner reports normal PowerShell NuGet connectivity HTTP 200. This sandbox's restore of a separate temporary review project failed `NU1301` with socket 10013; no repo package files or caches were changed. Official NuGet metadata shows PDFsharp 6.2.4 direct minimum dependencies `Microsoft.Extensions.Logging.Abstractions >=8.0.3` and `System.Security.Cryptography.Pkcs >=8.0.1`, net10 compatible. Temporary review pins Pkcs, Logging.Abstractions, and its net10 DI abstraction dependency to 10.0.16. The official package pages mark these Microsoft dependencies MIT; Pkcs 10.0.16 is later than the published fixed-in-10.0.13 version. Actual restore, resolved graph, transitive advisory scan and package hash/signature review remain to be run in normal PowerShell.
- PDF generation remains unimplemented until isolated restore/audit and local font validation succeed. No Urdu shaping claim.

### Checkpoint 12.17 � persistence regression and report migration fix

- Source checkpoint `ec21e1c` (`Align persistence checks with cloud reporting migration`). It follows a rebuilt full solution Release build with 0 warnings/errors.
- Corrected the failed test's expectation only after verifying migration inventory: CloudSavedReports is a genuine registered migration, cloud chain count 15, local chain remains 11. The test now validates ordering/boundaries, raw SQL table presence by context, forced RLS/policy counts (cloud 32/local 23), safe grants, restrictive report ownership FKs, and no cascade.
- Fixed associated migration issues: no `ON DELETE CASCADE`, no runtime DELETE grants, composite foreign keys link future report runs to the matching schedule/report/account, preferences and schedules soft-delete, active-only uniqueness supports reuse after deletion.
- The latest owner xUnit result (308 discovered, 265 passed, 1 failed, 42 skipped) was from pre-fix HEAD `33940cb`. This turn's bounded test attempt failed during VSTest collector handshake and executed 0 tests. Thus the corrected regression is compiled but not yet xUnit verified. Preserve 42 database skips.
- Owner reports normal Developer PowerShell can reach NuGet (TCP 443, HTTP 200). Sandbox restore still fails with socket 10013. Exact isolated dependency review commands and the backend test rerun are recorded below/in this file. Do not alter security settings.

# Prompt 60 resumed status (supersedes earlier PDF dependency notes)

- PDF dependency review: owner reports exact PDFsharp 6.2.4 MIT identity, NuGet repository signature, SHA512 and no current advisory findings. The reviewed cache was used locally. This is not a complete product dependency audit.
- PDF endpoint: implemented; unit verification deferred. Existing tenant/branch/report permissions guard the response. Export includes gym/branch labels, period, generation time, filters, currency, financial summary, bounded daily rows, repeated headings and page numbers. Size is capped at 8 MiB. It uses local Windows Arial; no font bundled. Urdu shaping and non-Windows rendering are unqualified.
- Saved PDF format: implemented; database verification deferred. Cloud migration permits PDF in preferences and run metadata. Cloud count is 16; local remains 11. Migration/RLS are unverified.
- PDF tests: implemented, not executed in this sandbox. Multipage, Unicode metadata, font resource, row/page cap and cancellation tests compile. Focused VSTest data-collector connection timed out after 60 seconds; zero tests executed. External 308/266/0/42 was pre-PDF.
- Worker execution, generated report artifact history/download, Report Center PDF/schedule UI: deferred/unavailable. Schedule configuration only.
- Preserve prior statuses for all other requirements. PostgreSQL, platform analytics gaps, worker, UI, cross-branch export, authenticated browser workflows and measured performance remain open.
## Report Center PDF path update

- Direct backend PDF export and Gym Web PDF download/saved format selection are implemented. Frontend tests, builds and ESLint pass at this source state. Backend PDF xUnit tests remain unexecuted.
- PDF scope remains the current single-branch daily business report and summary. Multi-branch PDF, saved-report comparisons, schedules, generated-report history and authorized re-download are not implemented.
- Do not treat source wiring or frontend mocks as actual PDF endpoint/PostgreSQL verification.
Checkpoint 88389a8 records the Gym Web PDF action and saved PDF selection; frontend unit/build/lint passed. No background schedule execution or persisted artifact history was added.
### Prompt 61 continuation status

| Requirement | Status | Evidence / limitation |
|---|---|---|
| PDF summary, daily table, metadata, limits | Implemented | Updated source uses authorized report JSON; sample output structurally reopened by PDFsharp (3 pages, 87,899 bytes, title and font resource present). Desktop-reader visual check did not complete. |
| PDF xUnit verification | Deferred | Focused VSTest matched assembly, data collector loopback handshake failed after 90 seconds; zero cases executed. |
| Local font / Unicode | Partially implemented | Local Windows Arial resolution; no redistributed font. Unicode Café metadata present. Urdu shaping and visual glyph coverage not qualified. |
| Schedule CRUD | Implemented in source | New version-checked, tenant/account/branch scoped soft-delete route; create/update/enable/disable already existed. No PostgreSQL execution. |
| Schedule management UI | Implemented; Gym Web unit-verified | Frequency/time/timezone/day, save-enable, disable, delete, next planned time; clearly says execution/history unavailable. 33/33 frontend tests passed. |
| Hosted scheduler and generated history | Implemented but database-unverified | Later Prompt 62/63 source added worker execution, role-bound artifacts, history/download and expiry handling. PostgreSQL leases/RLS/concurrency/restart qualification remains open. |
| SuperAdmin operational analytics | Implemented but database-unverified | Later Prompt 64 source adds bounded installation/device/licensing/synchronization/backup aggregates and SuperAdmin UI; see Prompt 64 status delta below for exact fields and evidence limits. |
| Full solution build | Verified | Release build 0 warnings/errors with process-local package cache override. |
| PostgreSQL/RLS and report API | Deferred | No approved isolated PostgreSQL run; preserve migration, forced-RLS, tenant/branch and authorization blockers. |

Checkpoint follows source changes only after the staged diff is reviewed. Do not treat direct PDF harness output as xUnit or PostgreSQL evidence.

### Prompt 61 follow-up after checkpoint cda7ce2

- Added membership-state, expiry/retention, observation-provenance, logical-slot and receivable-aging details to the first PDF page. Extended the synthetic multipage PDF regression fixture to supply these fields; the current test assembly compiles, but VSTest did not execute it.
- Latest full solution Release rebuild: **5 NU1900 NuGet vulnerability-service connectivity warnings, 0 errors**. An earlier build for checkpoint cda7ce2 was 0 warnings/0 errors. Do not hide the audit warning. Gym Web remains 33/33, SuperAdmin 19/19; both application builds and ESLint checks passed.
- Current backend focused test attempt matched one assembly, then the VSTest blame data collector loopback connection timed out after 90 seconds (exit 1, zero tests executed). This is not an application test failure or pass. Fresh backend xUnit execution is required in normal Visual Studio Developer PowerShell.
- The PDF synthetic sample structural check is a direct harness result only. Desktop reader viewing remains unverified. The hosted report scheduler and protected report history/download are still unavailable.
Current reviewed code/test checkpoint: `e988312` (follows `cda7ce2`). Working tree changes shown at session handoff are only preserved unrelated `Gymvoryn.slnLaunch`, `docs/PHASE_10F_COMPLETION_REPORT.md`, and private untracked files. Resume Phase 12 with scheduler worker/history and SuperAdmin operational analytics; do not start Phase 13.
## Prompt 62 status update — scheduled report execution

- **Implemented / compiled:** cloud hosted background service; persisted due discovery; transaction-scoped `FOR UPDATE SKIP LOCKED` claiming; `(tenant,schedule,due_at)` duplicate key; recurrence using configured time zone; one catch-up run after missed occurrences; five-minute execution leases; two-minute generation deadline; restart/lease-expiry recovery; capped exponential retries; cancellation handling; safe diagnostic reason codes; schedule version and account/tenant/branch/permission/entitlement revalidation.
- **Implemented / compiled:** CSV, XLSX and existing PDF report generation from existing analytics; source and output bounds; Data Protection protected DB payload; SHA-256 integrity; 30-day expiry; owner/tenant/branch scoped paginated history; current permission/finance checks at download; no public URL/path; expiry cleanup. The migration includes execution state and a report-parameter JSON snapshot.
- **Implemented / frontend verified:** persisted schedule/last/next status, generated run list, explicit retry/running/completed/failed/expired display and downloads; external notification unavailable.
- **Unit test source added, not unit verified:** retry delay/limit logic and migration inventory checks. Backend VSTest executed 0 cases in sandbox.
- **Database verified:** none for this increment. Migration, forced RLS, DB claim atomicity, concurrent workers, restart, authorization, encrypted artifact storage, retention, cancellation and real run retrieval need approved isolated PostgreSQL.
- **Partially implemented / deferred:** shared `gym_cloud` runtime role is used for worker tenant-scoped operations; a separately provisioned worker-only role and grants are not available. Data Protection key-ring persistence across deployment hosts is not configured. XLSX/PDF synchronous rendering cannot be interrupted mid-render. Multi-branch schedules remain disabled by the existing execution contract. No external email/SMS/WhatsApp provider.

Checkpoint status: `fbd5c9c` committed the worker/run-history increment. Frontend verified; backend source compiled; backend xUnit and all database-backed requirements remain deferred as stated above.

Run-history query status: implemented bounded 50-row pagination (51-row lookahead) and a tenant/report/account/time index. Unit/database execution is still deferred; compilation and frontend tests/build/lint passed.

Verification checkpoint `39d4c16`: solution build and both frontends verified as recorded in CURRENT_TASK. Backend xUnit, all PostgreSQL, worker and database security behaviors remain unverified.

## Prompt 63 status delta (source after parent HEAD cb60600)

| Requirement | Status | Evidence / limitation |
|---|---|---|
| Owner backend baseline | Externally reported | Parent HEAD cb60600: 311 discovered, 269 passed, 0 failed, 42 PostgreSQL-dependent skipped; rebuilt in normal VS Developer PowerShell. Five NU1900 warnings; 21.2 seconds. Not evidence for later source changes. |
| Dedicated report-worker identity | Implemented, build verified | `ReportWorkerDatabase` only accepts `gym_report_worker`; scheduled tenant operations no longer use `gym_cloud`. Worker registration requires the dedicated identity and protected durable key configuration. xUnit and DB role verification pending. |
| Least-privilege report-worker grants | Implemented in migration source | New cloud-only migration extends existing tenant RLS policies and limits grants to required report source columns/tables. Requires privileged deployment to pre-provision a no-membership, non-inheriting, non-privileged login role. Migration not executed. |
| Durable Data Protection key ring | Partially implemented | Existing directory, SHA-256-pinned CurrentUser protector cert, app isolation, previous cert pins and shared-ring flag. No ACL changes. Restart, certificate rotation, host replacement and multi-host recovery not verified. |
| Permission revocation during report execution | Implemented in source; build verified | Account and custom role rechecked and locked before publication; branch, permission, financial entitlement and license revalidated. DB concurrency behavior unverified. |
| xUnit for Prompt 63 source | Not executed | Focused VSTest matched one assembly, then data-collector loopback connection timed out after 15 seconds; exit 1, 0 tests executed. Test assembly builds. |
| SuperAdmin operational aggregate | Implemented but unverified | Current source adds bounded platform aggregate analytics and dashboard views for installation/device quota, status, manufacturer/model/family evidence, license expiry/event trends, current sync checkpoints and backup coverage/failure/overdue indicators. Backend xUnit and PostgreSQL/RLS execution are still unverified. Synthetic provenance, physical configuration/verification, connectivity and restore qualification are explicitly unavailable. |
| PDF reader / crash follow-up | Deferred | Existing renderer preserved. No new desktop reader evidence; `PdfCheck.exe` exception origin remains unresolved. |
| PostgreSQL qualification | Deferred | Migration inventory source is now local 11 / cloud 18; no migration, RLS or worker test ran against approved isolated PostgreSQL. |

All other checklist entries retain their prior status. Do not interpret this delta as closing database, export authorization, hardware, backup/recovery or production release gates.

## Prompt 64 status delta — operational aggregates and cleanup

| Requirement | Status | Evidence / limitation |
|---|---|---|
| Installation aggregate | Implemented but unverified | Totals, active/suspended-or-pending/revoked/replaced, commercial quota consumption, and monthly registrations use platform tenant data. Quota consumption follows active + suspended + pending, matching `CommercialApi.RequireCapacity`; revoked/replaced do not consume quota. No PostgreSQL execution. |
| Device aggregate | Implemented but unverified | Persisted current device registration/configuration records, enabled/disabled/unknown states, manufacturer/model/family and catalog evidence, quota usage, monthly registration events. Model and tenant drilldowns have separate bounded pagination. Catalog candidates are not counted as registered integrations. |
| Physical/synthetic/device connectivity claims | Partially implemented | API/UI return explicit unavailable reasons; current persisted records cannot prove synthetic provenance, configured physical presence, physical qualification or current network connectivity. |
| License aggregate | Implemented but unverified | Active, expired, revoked, 7/15/30/90-day windows and monthly issue/revoke event counts are sourced from installation keys and license events. Counts are current-state windows; growth rows are event counts, not net license growth. |
| Synchronization aggregate | Implemented but unverified | Current checkpoint counts, pending/failure counters, 24-hour contact staleness and latest reported completion. Historical failure trend is unavailable because history is not persisted. |
| Backup/recovery aggregate | Implemented but unverified | Configured branch policies, reported states, failed/overdue counts and latest successful artifact timestamp. Restore qualification/recovery readiness remain unavailable pending real restore qualification. |
| SuperAdmin UI | Unit verified | Accessible summary cards, filter controls, tables for trend and manufacturer/model evidence, loading/error/unavailable/empty states and freshness. SuperAdmin 19/19 and Gym Web 34/34 pass on current frontend source. |
| Aggregate authorization and RLS | Implemented in source; database unverified | Platform route requires `tenants.view`, rejects tenant-scoped principals and bounds tenant fan-out. Platform console tenant discovery and scoped reads rely on existing DB identities/RLS. No approved isolated PostgreSQL was available; forced RLS and cross-tenant behavior remain release blockers. |
| Worker security review | Implemented in source; database unverified | Dedicated `gym_report_worker` connection/grants and RLS source remain fail-closed; existing execution-time checks are retained. Artifact expiry cleanup is now limited to 100 rows per worker pass using `FOR UPDATE SKIP LOCKED`. Database leases, grants, retention and concurrent behavior are unverified. |
| New backend unit tests | Implemented but unverified | Added status/quota and zero-filled monthly trend tests. Latest focused VSTest failed before test execution because the testhost did not connect within 10 seconds. Do not count these as passed. |
| Current verification | Partially verified | Full Release solution build 0 errors with 5 NU1900 advisory-source warnings. Gym Web 34/34 and SuperAdmin 19/19; both builds, both app ESLint and shared frontend ESLint pass. Offline production-only npm audits report 0 vulnerabilities. Backend xUnit executed 0 tests in the sandbox; PostgreSQL qualification remains deferred. |
| Phase 12 completion | Not complete | Remaining persisted reporting requirements and all database/security/export/hardware release gates remain open. Phase 13 has not started. |

## Prompt 66 consolidated source delta

The following source delta supersedes earlier rows that said saved multi-branch execution, branch timezone handling, or scheduled PDF were unsupported. It does not close xUnit or PostgreSQL gates.

| Acceptance item | Status | Source and evidence | Remaining limit |
|---|---|---|---|
| Saved report validation/persistence | Implemented, compiled | `Gymvoryn.Infrastructure/Identity/SavedReportPreferences.cs`; names, report type, up to 32 distinct branches, date modes, comparison, currency, format and bounded canonical JSON object are validated and persisted. | The currently supported `parameters` object is `{}` only; all other parameter keys are rejected until report generators consume a defined schema. Database/RLS and xUnit execution remain unverified. |
| Authorized multi-branch saved execution | Implemented, compiled | `SavedReportPreferences.cs`, `ReportsApi.cs`, `frontend/BusinessReports.tsx`; execution retains each branch and reauthorizes all selected branches. CSV, typed XLSX and PDF routes are present. | Query/export permission and branch isolation require PostgreSQL qualification; xUnit did not execute. |
| Multi-branch scheduled report output | Implemented, compiled | `ScheduledReports.cs`; claims carry a validated 1–32 branch scope, revalidate every branch and saved-report version before publication, and merge CSV/XLSX/PDF with bounded intermediate and final size. | Lease, retry, concurrent worker, generated file and download execution remain PostgreSQL-unverified. Schedules still execute the business summary export only. |
| Scheduled PDF schema support | Implemented, compiled | Existing migration `20270107010002_CloudSavedReportPdfFormat` already allows `pdf` for preferences and run records; `ScheduledReportFormatRules` accepts CSV/XLSX/PDF. | Migration execution, actual scheduled PDF creation, viewer inspection, local font redistributability and Urdu shaping are unverified. |
| Branch timezone persistence and comparisons | Implemented in source, database unverified | `Onboarding.cs`, `Directory.cs`, `ReportsApi.cs`, `SavedReportPreferences.cs`, cloud/local `20270108010001/2_*BranchTimeZones` migrations; branch-relative date defaults use the first selected branch timezone, with tenant fallback. Worker reads only the added timezone column. | Branch timezone UI editing is not present; exact cross-branch date-zone semantics use one selected anchor branch. Migration/RLS/role execution is deferred. |
| Historical coverage handling | Partially implemented | Reports now state that source-history coverage is unknown because no persisted coverage watermark exists. | Comparisons can return available source totals without proving that older imported history is complete. Add/qualify a real coverage attestation before treating them as complete. |
| Visit-limit utilization | Implemented in source; test compiled only | `VisitLimitUtilizationBuilder` calculates bounded capacity ratios from distinct qualifying attendance operations and configured daily/weekly/monthly limits; report records expose provenance. | It measures recorded qualifying attendance against configured capacity, not confirmed physical entries or current eligible membership. xUnit and database query execution remain unverified. |
| Device report analytics | Partially implemented | `ReportsApi.cs` groups actual branch registration configuration records by manufacturer/model and exposes last recorded event time. | Connectivity, synthetic/physical provenance and physical qualification are explicitly unavailable; no catalog count is treated as installed hardware. |
| Backup report analytics | Implemented in source; unverified | `ReportsApi.cs` reads authorized configured branch backup catalog status without exposing paths; branch backup export now includes branch timezone configuration. | Storage/key status, real restore qualification and backup worker accuracy require an approved environment. |
| Access decision analytics | Unavailable / not implemented | API reports the lack of a persisted authorization-decision stream. | Existing attendance observations and policy previews are not counted as access decisions or physical entry. |
| Staff activity reporting | Unavailable / not implemented | API reports unavailable branch attribution. | Existing audit facts do not reliably map activity to a branch; no cross-branch staff aggregation is exposed. |
| Dedicated report-worker fixture | Implemented, database unverified | `PostgresFixture.cs` consumes `GYM_TEST_CLOUD_REPORT_WORKER`; `ReportWorkerRoleTests.cs` checks role flags, narrow grants and tenant RLS. | Requires the approved dedicated loopback databases and pre-provisioned restricted login. No PostgreSQL endpoint was available. |
| Multi-format merge tests | Implemented, compiled only | `ScheduledMultiBranchExportTests.cs` covers CSV branch IDs, typed XLSX worksheets and readable merged PDF structure. | Current xUnit/VSTest execution did not reach a test result. |
| Current source verification | Partially verified | Full Release build succeeded with 0 errors/5 NU1900 warnings; Gym Web 34/34 and SuperAdmin 19/19; both app builds and lint plus shared frontend lint passed; production-only offline npm audits reported 0 vulnerabilities each. | Backend xUnit stalled before test execution; no current test count. PostgreSQL migrations/RLS/worker and actual exports remain unverified. |

### Verification after checkpoint 6154a2b

- Gym Web: 33/33 passed; production build and ESLint passed.
- SuperAdmin: 19/19 passed; production build and ESLint passed.
- Shared `frontend` has no package scripts of its own; its files are consumed from both application builds and covered by their ESLint invocation only where ESLint traverses the app project. A standalone shared-package lint command is unavailable.
- Full .NET Release build is on this source and passed with 0 errors, 5 NU1900 warnings (NuGet vulnerability metadata unavailable). The test project compiles. Focused VSTest had 1 assembly match, then a 15-second data-collector connection timeout and 0 executed tests.
- Git whitespace check passed. The checkpoint is local only; no remote push.

Current verified implementation source checkpoint: `7351ee8` (`Add platform operational analytics`). Its backend tests compiled but did not execute in the sandbox; frontend tests/builds/lint and solution build are recorded above. PostgreSQL remains unverified.

| Requirement | Status | Evidence / limitation |
|---|---|---|
| Operational trend charts and accessible values | Unit verified | Lightweight monthly bar visuals with role labels and exact-value semantic tables; Web 34/34 and SuperAdmin 19/19 after the chart change. Equivalent previous-period comparisons are not implemented. |
| Latest source checkpoint | Implemented | `5155d1a` includes the platform chart UI; analytics backend/security checkpoint is `7351ee8`. No PostgreSQL or current-source backend xUnit result is implied. |

## Prompt 65 comparison status delta

| Requirement | Status | Evidence / limit |
|---|---|---|
| Equal-length previous-equivalent/month/year ranges | Implemented; unit test source added, not executed | `ReportComparisonBuilder` resolves exact inclusive lengths; unsupported calendar dates return unavailable. Tenant timezone supplies report dates. Branch timezone is unavailable. |
| Financial comparisons | Implemented but unverified | Financial-permission-gated cash/net collections, invoice charges, other income, operating expenses and management result. Source dates are filtered per period. PostgreSQL and xUnit remain unverified. |
| Membership and registration comparisons | Implemented but unverified | New registrations, active membership snapshot, assignments and renewals only when associated permissions exist. |
| Attendance comparisons | Implemented but unverified | Eligible recorded entry observations and unique members with observations; not proof of physical entry/occupancy. |
| Package comparison | Partially implemented | Compares historical package-version outstanding balances at the two as-of dates. Historical invoice/collection flow by package period is not independently compared. |
| Report Center / exports | Implemented; frontend unit verified | Selection and table in the Report Center; authorized export query carries mode. CSV/XLSX comparison data; compact PDF comparison summary. Gym Web suite 34/34, builds/lint pass. Actual database-generated export not verified. |
| Saved and scheduled settings | Partially implemented | Manual saved execution carries saved comparison. Scheduled CSV/XLSX snapshots and restores mode on retries. Multi-branch manual execution remains unsupported; scheduled PDF is rejected by current schema. |
| Historical completeness | Partially implemented | Missing source facts return numeric zero; existing schemas lack coverage watermark to distinguish true zero from incomplete imported history. Report limitation explicitly recorded. |
| Current backend xUnit | Implemented but unverified | Test assembly builds. Focused VSTest ended before execution: collector connection timeout, 0 executed. |
| Phase 12 | Not complete | PostgreSQL/RLS, permission/export, worker, history-completeness, PDF font/reader, performance and inherited release blockers remain. |

### External owner verification correction

Separate, user-reported normal Developer PowerShell runs: `cb60600`: 311 discovered, 269 passed, 0 failed, 42 PostgreSQL-dependent skipped. `64d54fe`: 312 discovered, 270 passed, 0 failed, 42 skipped, 5 NU1900 connectivity warnings. Neither covers `559c6cf` or Prompt 65 source. Do not combine counts.

| Latest comparison checkpoint | Implemented; partially verified | `0dae1b8f79bf016e2c06f7d91c99ed1aa8283693`. Full solution compile, Gym Web 34/34 and SuperAdmin 19/19, both React production builds and lint passed. New backend xUnit source cases compiled but current VSTest executed 0; no PostgreSQL verification. |

Final-source xUnit qualification: the current Release assembly from `0dae1b8f79bf016e2c06f7d91c99ed1aa8283693` was matched; VSTest collector handshake timed out after 10 seconds (exit 1), zero cases executed. Diagnostic: `%TEMP%\Gymvoryn-prompt65-final-source.diag.log`. Mark backend tests **implemented but unverified**, not passed or failed.

## Prompt 66 completion classification (supersedes earlier Prompt 66 notes)

| Requirement | Status | Evidence / remaining limitation |
|---|---|---|
| Saved report validation and persistence | Partially implemented | Account/tenant-scoped JSONB preferences, up to 32 distinct branches, typed date/comparison/currency/format fields and optimistic version persist. `parameters` is validated/canonicalized and only `{}` is accepted because the current generator has no additional parameter contract. Source tests compile; xUnit unverified. |
| Authorized multi-branch saved/scheduled execution | Implemented; database unverified | Manual and scheduled CSV/XLSX/PDF generate from all authorized branches, snapshots include all branch IDs and saved-report version, and current scope is checked before/after generation and at history/download. Requires PostgreSQL/RLS verification. |
| Scheduled PDF compatibility | Implemented; output/database unverified | Existing report-run format constraint already permits PDF; existing renderer and scheduled merge are wired. No actual sample PDF was generated/inspected in this batch. |
| Visit-limit utilization | Implemented; unit/database unverified | Bounded utilization from deduplicated qualifying attendance observations; test source compiles. Not physical occupancy or proof of physical entry. |
| Device analytics | Partially implemented | Persisted registration/configuration summaries with explicit unknown synthetic/physical, connectivity and qualification evidence. No unsupported physical claims. |
| Backup health analytics | Partially implemented | Configured branch backup registry status and failures are exposed without paths; not actual backup/restore qualification. |
| Access decision/staff analytics | Unavailable, explicit | API reports unavailable because the persisted event/audit sources cannot support trustworthy access-decision or branch-attributed staff metrics. |
| Branch timezone comparisons | Implemented with limitation; database unverified | Optional branch timezone migration and validated owner update API; single-branch report defaults use branch zone. Multi-branch default ranges use first normalized branch as anchor. Per-branch distinct calendar windows are not implemented. |
| Historical coverage | Partially implemented | API marks coverage unknown; no persisted source-history watermark exists, so period results do not prove complete imports. |
| Report-worker fixture | Implemented; database unverified | Fixture consumes `GYM_TEST_CLOUD_REPORT_WORKER` and checks loopback test DB/login; test source checks least privilege, narrow grants and forced RLS. No isolated PostgreSQL was available. |

Current-source verification for Prompt 66: solution Release build succeeded with 0 errors and 5 NU1900 warnings; Gym Web 34/34, SuperAdmin 19/19, both production builds, applicable ESLint and shared frontend ESLint passed; offline production-only npm audits found 0 vulnerabilities per frontend app; `git diff --check` passed. Focused VSTest matched one assembly but yielded no discovery/result after about 35 seconds and was interrupted (exit 1); no backend xUnit tests are counted. PostgreSQL migrations, RLS, worker behavior and exports remain unverified. See `CURRENT_TASK.md` for the current external test command.

Consolidated source checkpoint: `19c2eae50761782400394b693a58e716b68d8061`.

## Prompt 67 regression and closeout status

| Item | Status | Evidence / limitation |
|---|---|---|
| Owner verification before visit-limit fixture correction | External run, pre-fix only | 333 discovered, 289 passed, 1 failed, 43 PostgreSQL-dependent skipped, 5 NU1900 warnings. Do not apply this result to corrected test source. |
| Visit-limit utilization regression root cause | Corrected fixture; current xUnit unverified | The original Dec 1–2, 2026 fixture crossed one Monday week and one calendar month, not two. Three distinct operation IDs imply 75% for daily/weekly and 37.5% monthly for its two-day scope. Corrected May 31–June 1 fixture crosses two weekly/monthly buckets and expects 75%/37.5%/18.75%; additional test keeps same-bucket 75%/75%/37.5%. Test source compiles. |
| Multi-branch calendar correctness | Partially implemented | Branch timezone is honored for single-branch defaults; multi-branch defaults share the first normalized branch timezone. Explicit date bounds remain common across selected branches. Distinct local windows per branch are not implemented. |
| Remaining report/security/scheduler source | Implemented where existing trustworthy data supports it; database unverified | Existing bounded queries, branch checks, schedule/version revalidation, permission checks and artifact limits remain in source. Worker claims, RLS, current grants, publication/download/retention require PostgreSQL. |
| PostgreSQL qualification procedure | Documented, not executed | `docs/development/DATABASE_SETUP.md` specifies two fresh loopback-only test databases, all eight secure `GYM_TEST_*` variables, the non-inheriting report-worker role, synthetic-only tests, migrations, and no automatic cleanup. No approved disposable pair is available. |

Prompt 67 post-correction verification: test-project build and full solution Release build succeeded, each with 0 errors and 5 NU1900 advisory-index warnings. Gym Web 34/34 and SuperAdmin 19/19 passed. A focused VSTest on the corrected assembly matched one DLL but produced no discovery/results for about 22 seconds, then was interrupted (exit 1); no xUnit tests are counted for the fix. Phase 12 remains **SOFTWARE FOUNDATION — PARTIAL VERIFICATION**.

Regression correction checkpoint: `41912b9c3a241c7980e8cfd80c86ac9af0d2e68f`.

## Prompt 68 closeout delta

| Requirement | Status | Source / evidence | Remaining boundary |
|---|---|---|---|
| Branch-local default calendar windows | Implemented; frontend/API source compiled | `BusinessAnalytics.cs` `BranchReportingWindowBuilder`; branch comparison route; 3 focused builder test cases compile | Current xUnit run stalled before discovery/results; database query unexecuted |
| Branch-local preset windows and comparison windows | Implemented | `ReportsApi.cs`; named range resolver is applied independently for each timezone; comparison resolves from each branch's range | Historical coverage watermark unavailable; data completeness remains unknown |
| Explicit multi-branch custom dates | Implemented | Builder retains explicit common calendar dates; test covers differing zones | PostgreSQL execution not verified |
| Branch display of timezone and local period | Implemented; unit-verified frontend | Gym Web branch table; 35/35 and SuperAdmin 20/20 passed on this tree | Authenticated browser/API workflow not run |
| Scheduled retry calendar stability | Implemented in source | `ScheduledReports.cs` persists bounded branch windows in run parameters and validates branch set on retry | PostgreSQL atomicity, RLS, restart and retry qualification deferred |
| Access-decision and trustworthy staff activity metrics | Unavailable | Existing docs and API explicit unavailable reasons | Required branch-attributed persisted decision/audit sources do not exist; do not fabricate |
| Phase 13 premium theme first slice | Implemented and frontend-tested | `frontend/theme.ts`, `ui.tsx`, `portal.css`, `checks.tsx` | Preference persistence and tenant/branch branding not implemented |

Phase 12 remains **SOFTWARE FOUNDATION — PARTIAL VERIFICATION**. Prompt 68 authorizes beginning Phase 13 only after this Phase 12 source closeout; no Phase 12 database or commercial qualification is implied.
