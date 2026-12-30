# Phase 12 requirements and continuation checklist

Project: Gymvoryn — Power Your Fitness Business.

Acceptance baseline: Prompt #50, supplied 2026-12-31. This file is the durable continuation source; it does not depend on the chat transcript.

## Status vocabulary

- **Implemented** — source behavior exists.
- **Unit verified** — meaningful automated tests passed for that software behavior.
- **Database verified** — execution passed against an approved isolated PostgreSQL environment.
- **Partially implemented** — some listed behavior exists; details and omissions are recorded.
- **Deferred** — known but not currently qualified or available.
- **Unavailable** — no implementation/provider/evidence exists.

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
- [ ] Date, tenant, branch scopes and authorization: **Partially implemented**; date range and branch auth exist; no comparison API.
- [ ] Aggregation, pagination, sorting and filtering: **Partially implemented**; server aggregation and date filter exist, no report pagination/sort/search.
- [ ] Export requests and audit history: **Partially implemented** (aggregate CSV/audit only).
- [ ] Saved report preferences: **Unavailable**.
- [ ] Scheduled report planning: **Unavailable**.
- [ ] Separate gym analytics from SaaS analytics: **Partially implemented** (gym only; platform analytics unavailable).

### 8. Date/time filters

- [ ] Today, yesterday, this/last week, this/last month, this quarter, this/last year, custom range: **Partially implemented** (custom inclusive dates only).
- [ ] Previous equivalent period/month/year comparisons: **Unavailable**.
- [ ] Authorized branch timezone, Asia/Karachi default, inclusive-start/exclusive-end rules: **Partially implemented** (tenant day and inclusive DateOnly endpoints; no preset boundary API).
- [ ] Midnight, overnight, month/leap-year/timezone changes and incomplete-period semantics: **Partially implemented** (daily dates only; no session attribution).
- [ ] Never compare unequal period lengths as equivalent: **Deferred** until comparison periods are implemented.

### 9–11. Financial, P&L and cash flow

- [ ] Revenue/expense/collection/other income/refund/receivable/advance/account/opening/transfer/register/period reports and daily/month/year summaries: **Partially implemented**; the API reports range collections/refunds, invoice charges, other income, operating expense, management result, aggregate cash movement and capped due-date receivable aging; balances by account, payment method and period rollups remain unavailable.
- [ ] Exact decimals, append-only ledger, transfers excluded, opening balances excluded from period income, advances/refunds/reversals handled: **Partially implemented**; unit cases were added for exact decimal journal totals, refund netting, transfer exclusion and opening balance exclusion; these tests are not yet verified because the focused test host did not return a result.
- [ ] P&L distinguishes cash, invoiced/recognized revenue, receivables, advances/deferred payments, refunds, operating costs and net operating result: **Partially implemented**; management result is invoice charges plus other income less operating expenses, with collections and refunds separate; statutory recognition and receivables/advances reconciliation are not implemented.
- [ ] Recognition rules and non-statutory/accounting-review limitation: **Partially implemented** in existing finance docs; Phase 12 definition needed.
- [ ] Cash inflows/outflows, opening/closing, net movement, account/branch movement and methods; internal transfers separate: **Partially implemented**; aggregate external cash movement excludes opening balances and internal transfers; opening/closing balances, account/branch detail and payment-method breakdown are not implemented.

### 12. Payments and receivables

- [ ] Paid/partial/unpaid/overdue invoice, refund, advance, balances, collections, payment method and cashier reports: **Partially implemented**; report now includes outstanding aging buckets only. Invoice status detail, advances, method and cashier report remain unavailable.
- [ ] Aging current / 1–30 / 31–60 / 61–90 / over 90 using actual due date or documented rule: **Implemented** from actual due dates and verified `MemberLedger` allocations, under a 2,000 source-event cap; over-cap data is explicitly unavailable. Unit verification remains pending.
- [ ] No fabricated overdue status: **Implemented** as a constraint; aging not implemented.

### 13–16. Membership, retention, growth and packages

- [ ] Registered, active, expired, frozen, suspended, cancelled, archived members; new registrations/memberships, renewals, expiries, duration, package distribution: **Partially implemented**; current account and membership statuses, assignments, renewals, active package counts and cumulative 7/15/30 day expiry counts from active versioned term dates exist; archived-member/duration metrics remain unavailable and new expiry test is not yet executed.
- [ ] Member-vs-membership counts and unique identity rules: **Partially implemented** (accounts and periods are separate; broader analysis incomplete).
- [ ] Expiry 7/15/30 days, renewal/retention/churn, returning/reactivated members and cohorts: **Unavailable**. Denominators, zero denominator, observation windows and non-equivalence of expiry/churn must be defined.
- [ ] Growth by period/branch/package and net growth: **Partially implemented** (new registrations by day only; no branch comparison/net growth).
- [ ] Registration source only if data exists; no invented demographics: **Implemented** as a constraint; source metrics unavailable.
- [ ] Package popularity/sales/renewal/invoice/collection/outstanding/history using historical versions: **Partially implemented** (active membership counts by package code and stored historical version; sales, invoice/collection/outstanding and cohort comparisons remain unavailable).
- [ ] No invented package cost/profitability: **Implemented** as a constraint.

### 17–19. Attendance, time slots and capacity

- [ ] Daily/weekly/monthly, unique visitors, confirmed visits, entry/exit, manual/device, unknowns, duplicates, denied decisions, corrections: **Partially implemented**; daily eligible observations and unique members plus hour/weekday observation buckets in tenant timezone exist. Confirmed physical visits, source splits, unknown/duplicate/denial categories remain unavailable; the new time aggregate test is not yet executed.
- [ ] Separate observations from physical visits; scans/policy previews do not count as visits; synthetic excluded from production metrics: **Partially implemented** (entry rows with denied/reentry/corrections excluded, but synthetic provenance exclusion and full observation classes remain incomplete).
- [ ] Hour/weekday/slot heatmap/peak/quiet, assigned/eligible/visiting members, confirmed visits, package schedules, utilization, overnight: **Partially implemented** for local-hour and ISO-weekday observation aggregates with earliest-hour tie break; logical time-slot attribution, heatmap, peak/quiet policies, assigned/eligible counts, package utilization and overnight reporting remain unavailable.
- [ ] Multiple slots, overlaps and attribution without double counting: **Deferred**; document attribution policy before implementation.
- [ ] Assigned/eligible/visiting/confirmed/current occupancy distinct: **Unavailable** beyond basic wording; no occupancy inference from daily visits.
- [ ] Optional facility/session capacity, utilization and historical peak: **Unavailable**; no safety-certified occupancy claim.

### 20–21. Access and device analytics

- [ ] Authorization allow/deny and safe reason summaries, expiry/payment/slot/branch/door/visit-limit denials, pending deployment/revocation/stale revisions: **Unavailable** in reports.
- [ ] Synthetic provenance: **Partially implemented** in device foundation; no analytics integration.
- [ ] Device vendor/model, evidence-based availability/contact, processing/sync, unknown user, gaps, clock drift, enrollment, pending revisions, qualification and standalone capability: **Unavailable** as a report module.
- [ ] Never invent online or physical qualification: **Implemented** as a constraint.

### 22–24. Branch, staff and backup

- [ ] Authorized comparisons for revenue, expenses, collections, receivables, members, new/renewals, attendance/peak, device and backup health: **Unavailable** (current report is one branch only).
- [ ] Authorized branch filtering and multi-branch member attribution (home vs visit): **Partially implemented** only for one selected branch; no cross-branch person aggregation.
- [ ] Staff registration/renewal/collection/expense/correction activity: **Unavailable** as aggregate report.
- [ ] Trainer reporting only when real assignment/session data exists; no invented payroll: **Unavailable**; preserve constraint.
- [ ] Backup last success/verification/failures/overdue/destination/history/restore test/readiness: **Unavailable** in the Business Report Center; Phase 11 Backup Center remains separate.
- [ ] Do not label synthetic restore or planning RPO/RTO as actual: **Implemented** as a constraint.

### 25–27. Dashboard, visualizations and Report Center

- [ ] Owner KPIs (collections, defined revenue, expense, management result, receivables, members, expiry, renewal, today's confirmed visits, peak, sync and backup): **Partially implemented** (basic counts and income/expenses/collections only).
- [ ] Date/branch/comparison/drill-down, explanations, loading/empty/error/unavailable, refresh timestamp: **Partially implemented** (custom date, current branch, basic states; no comparison/drill-down/refresh timestamp).
- [ ] Revenue/expense/collection/member/package/branch/attendance/heatmap/payment/aging charts with accessible table alternatives, responsive/theme/locale and local assets: **Partially implemented** (entry bar chart plus table only).
- [ ] Report Center categories financial/membership/attendance/access/devices/branches/staff/backup, search/categories/filters/pagination/sort/drill-down/descriptions/export/print/saved preferences: **Partially implemented** (basic Reports page only).
- [ ] No sensitive report content in browser storage: **Implemented** (query cache only in-memory; verify any additions).

### 28–30. Export and print

- [ ] Genuine multipage branded PDF, metadata, pages, local fonts and Unicode: **Unavailable**.
- [ ] Urdu shaping only if verified: **Implemented** as a constraint; no verified PDF Urdu shaping.
- [ ] Genuine XLSX with typed cells, headings, totals, metadata, widths, freeze panes; licensing and formula safety: **Unavailable**.
- [ ] CSV escaping, UTF-8, Unicode, stable columns, formula protection, scope; print and long report tests: **Partially implemented** (numeric/date aggregate CSV only; print/long Unicode export not available).

### 31–34. Performance, saved/scheduled, forecasting and platform analytics

- [ ] Bounded ranges/exports, server aggregation, pagination, sorting/filtering, cancellation, timeouts, concurrency and justified indexes: **Partially implemented** (366-day limit and server aggregation; no export row cap/timeout/pagination; performance unmeasured).
- [ ] Saved preferences, scheduled daily/weekly/monthly/expiry/overdue/backup reports and authorized delivery: **Unavailable**. No provider delivery claim.
- [ ] Transparent expiry, potential renewal, scheduled collections, receivables/trends forecasts: **Unavailable**.
- [ ] Separate actuals and estimates; no AI or guaranteed revenue claims: **Implemented** as a constraint.
- [ ] SuperAdmin tenant/installation/plan/SaaS revenue/MRR/ARR/cancellations/growth/device/license/sync/backup KPIs with privacy: **Unavailable** in Phase 12; SaaS revenue must exclude one-time fees and gym finance.

### 35–37. Security, offline and database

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
- [ ] PDF/XLSX/CSV/large limits/cancel/dashboard empty/unavailable/SuperAdmin/MRR/ARR: **Partially implemented** (CSV permission UI and empty/unavailable checks; no PDF/XLSX/platform reports).

### 41. Verification

- [ ] Full Release build and backend/Gym Web/SuperAdmin suites after each source tranche: **Partially implemented**; record new actual results below per checkpoint.
- [ ] Focused report/finance/member/attendance/access/device/backup suites: **Not executed for current backend changes**; VSTest testhost connection failure is documented in the completion report. Compilation is not test execution; previous database skips remain skipped.
- [ ] Both front production builds/tests/lint passed for the latest UI change; `npm audit --offline` reported 0 for each app. Shared lint is unavailable from the shared folder (no applicable config); NuGet advisory scan failed with NU1301 due blocked nuget.org. CSV file inspection, disconnected bundle and Chrome workflows are not current-source verified; PDF/XLSX do not exist.
- [ ] Report discovered/executed/passed/failed/skipped without overlap; skips are not passes: **Implemented** as reporting requirement.

### 42. Checkpoints

- [x] Existing Phase 12 checkpoint `a95ab64` reporting foundation.
- [x] Existing verification record `6d9764a`.
- [x] 12.2 finance, 12.3 membership expiry, 12.4 attendance hour/weekday, and 12.5 capped receivable-aging foundations have local checkpoints with partial verification only.
- [ ] Remaining Phase 12: membership/package performance and retention, time-slot utilization, device/access and branch comparisons, full dashboard, PDF/XLSX, saved/scheduled reports, forecasts, platform analytics and complete regression/handover.
- [ ] Stage explicit intended files, inspect staged names, no private files, no push.

### Continuation checkpoint 12.8 — package version reporting

- [x] Aggregate active memberships by package code and historical version snapshot (`Code@vN`). **Implemented; backend test-project Release build passed. New xUnit test compiles but was not executed.**
- [x] Display versioned active counts in an accessible Gym Web table; keep package membership counts distinct from invoice totals and collections. **Implemented; Gym Web 31/31 tests, build and ESLint passed.**
- [ ] Execute package-version regression test: **Deferred** because VSTest testhost failed to connect after 10 seconds; exit code 1, zero test cases executed.
- [ ] Verify report against isolated PostgreSQL, forced RLS and authorized branch data: **Deferred** (no approved environment).
- [ ] Continue remaining Phase 12 analytics, PDF/XLSX, scheduling and SuperAdmin scope: **Partially implemented / unavailable** as detailed above.
- Checkpoint hash: `f052264` (`Report active membership counts by package version`).
- Continuity record checkpoint: `c48a031`.

### 43. Required documentation

- [x] `docs/roadmap/PHASE_12_REQUIREMENTS.md` — acceptance checklist exists and must be updated after each checkpoint.
- [ ] `docs/PHASE_12_COMPLETION_REPORT.md` — partial; continue updating current state and evidence.
- [x] `docs/architecture/REPORTING_ARCHITECTURE.md` — documented, with unavailable behavior explicit.
- [x] `docs/architecture/METRIC_DEFINITIONS.md` — metric definitions documented; unavailable metrics explicit.
- [x] `docs/architecture/FINANCIAL_REPORTING.md` — updated; accounting qualification remains open.
- [x] `docs/architecture/MEMBERSHIP_ANALYTICS.md` — documented; retention/package gaps remain.
- [x] `docs/architecture/ATTENDANCE_ANALYTICS.md` — updated; physical attendance is not inferred.
- [x] `docs/architecture/TIME_SLOT_ANALYTICS.md` — documented; slot attribution remains unavailable.
- [x] `docs/architecture/REPORT_EXPORTS.md` — documented; PDF/XLSX remain unavailable.
- [x] `docs/architecture/PLATFORM_ANALYTICS.md` — documented; SuperAdmin analytics remain unavailable.
- [x] `docs/architecture/BIDIRECTIONAL_DEVICE_SYNC.md` — mandatory future commercial release scope preserved; physical writes remain disabled.
- [x] `docs/security/REPORT_SECURITY.md` — documented; database/export qualification deferred.
- [x] `docs/frontend/REPORT_CENTER_GUIDE.md` — documented; current Report Center is partial.
- [x] `docs/frontend/BUSINESS_DASHBOARD_GUIDE.md` — documented; dashboard is partial.
- [x] `docs/operations/REPORTING_GUIDE.md` — documented; current workflow is partial.
- [x] `docs/RELEASE_BLOCKERS.md` — updated; previous blockers retained.
### 44–46. Release and handover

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

## Additional owner requirement preserved for Phase 13

`docs/roadmap/THEME_AND_ANIMATION_REQUIREMENTS.md` contains the additional mandatory acceptance checklist for ten premium themes, tenant/branch/account preference precedence, durable database-backed preferences and offline synchronization, appearance settings, accessible animation modes, SuperAdmin separation and required tests. Status is **Deferred to Phase 13 / not implemented or verified**. It was not included as Phase 12 implementation and Phase 13 has not started.

Update this table and corresponding status bullets at every subsequent local checkpoint.
