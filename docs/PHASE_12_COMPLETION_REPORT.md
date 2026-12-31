# Phase 12 completion report

## Recovered continuation

The initial implementation checkpoint was `6d9764a` on `main`. Prompt #50 now provides the complete Phase 12 acceptance baseline, persisted at `docs/roadmap/PHASE_12_REQUIREMENTS.md`. This report must be updated as source work proceeds; Phase 12 is not complete.

## Implemented in this tranche

- Added a pure `AnalyticsBuilder` and `MembershipAnalyticsBuilder` in `Gymvoryn.Application/Reporting` with inclusive date windows (maximum 366 days), daily account registrations, current active account count, eligible recorded entry counts, distinct visitor counts, separate collections/income/expense aggregates, membership states, assignments/renewals and active package counts.
- Added branch-scoped read-only `GET /api/v1/gym/reports`. It uses the existing identity transaction, branch authorization, tenant timezone and reports commercial entitlement. Member, membership, attendance and financial sections each require their existing permission. Member aggregate SQL does not load profile data. Financial source rows are filtered by tenant, branch, currency and business date.
- Added aggregate-only CSV export requiring `reports.export`, with an audit event, and replaced the Gym Web Reports placeholder with date filters, accessible daily table/chart and permission-filtered report sections. The dashboard links to Reports.
- Attendance output is explicitly a software observation, not proof of physical entry. Collections are distinct from recognized income and expenses. No member identifier or personal detail is returned by the report contract.

## Verification to complete

At the `6d9764a` baseline, focused analytics tests: 3 passed. Full backend: 286 discovered, 244 passed, 42 PostgreSQL-dependent skipped, 0 failed. Gym Web: 31 passed. SuperAdmin: 18 passed. Combined: 335 discovered, 293 passed, 42 skipped, 0 executed failures. Full `.slnx` Release build passed with 0 warnings and 0 errors. Both frontend production builds, both application ESLint checks and shared frontend ESLint passed. Disconnected bundle verification passed; local Chrome API-outage/theme workflows passed for both apps. Final NuGet scan found no vulnerable packages across all 15 C# projects. Both npm audits reported 0 vulnerabilities. Git whitespace check passed. These are baseline results only and predate all changes beginning with checkpoint `7dd447b`.

PostgreSQL-dependent tests remain deferred under the Phase 11 environment blocker; no real report query, report export endpoint against a database, or authenticated report browser workflow has been executed.

## Remaining work and blockers

Prompt #50's remaining work includes advanced receivable/payments reporting beyond the capped aging view, cross-branch comparisons, saved/custom report definitions, scheduled delivery, PDF/XLSX export, plan churn/retention cohorts, forecasts, a reporting warehouse, platform SuperAdmin analytics, and measured large-dataset query performance. Those features are not complete and must not be claimed as available.

## Phase 12.2 financial reporting in progress

`FinancialAnalyticsBuilder` aggregates the existing balanced journal events for an authorized branch and bounded currency/date window. It returns cash received, refunds, net collections, invoice charges, other income, operating expenses, a management invoice-basis result, and aggregate cash inflow/outflow/net movement. Opening and transfer operations are excluded from period income/cash movement. The report API and Gym Web financial summary are connected to these values. No member-level finance facts are returned.

New unit cases cover invoices, collections, refunds, income, expenses, internal transfers, opening balances, duplicate identities and unbalanced journal rejection. The focused test host built the test assembly but did not return a test result during this work; these cases are therefore **not yet unit verified**. The last verified results above remain the pre-change baseline. PostgreSQL SQL/RLS execution remains unverified. This is a management report proxy, not statutory accounting; receivables aging, advance balances, account/method breakdown, and recognition review remain open.

### Checkpoint `7dd447b`

The current source and test project compile in Release with 0 warnings and 0 errors. The Gym Web production build, all 31 Gym Web tests and ESLint passed. The SuperAdmin production build, all 18 tests and ESLint passed. Focused backend test commands started but did not return results; they are not counted as executed passes. A full `.slnx` Release build failed because the environment cannot resolve `Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494` for the two `.esproj` wrappers (3 reported errors, 2 NuGet signature warnings). This differs from the prior pre-change full solution result and remains an environment blocker. No approved PostgreSQL environment was verified; database tests remain deferred.

Current checkpoint HEAD is `7dd447b`. Earlier Phase 12 baseline test counts (backend 244 pass/42 skip, Gym Web 31, SuperAdmin 18) predate these backend changes. Do not combine them into a new post-change qualification total. The only post-change executed test suites with completed results are Gym Web 31/31 and SuperAdmin 18/18.

## Phase 12.3 membership analytics in progress

Added cumulative upcoming expiry counts (7/15/30 days) from the latest versioned active membership terms. The API passes actual term start/end dates; the owner view displays the three values. A unit test covers exact day boundaries and excludes frozen/expired periods. The test is added but not executed because the backend test host did not complete. The post-change test project Release build passed with 0 warnings/errors; Gym Web production build and all 31 tests passed, and Gym Web ESLint passed. Checkpoint `35e6d80` preserves the work. Renewal/retention rates, expiry cohorts, returning-member metrics and package sales/collections remain unavailable.

## Phase 12.4 attendance time aggregates in progress

Eligible in-entry observations are now grouped by tenant-local hour and ISO weekday. The report shows per-bucket recorded entries and unique members, plus the hour with the greatest recorded observation count (earliest hour wins ties). The UI has accessible tables for both groupings and labels them as observations, not occupancy. Logical slot attribution, peak/quiet slot policy, and physical visit confirmation are not inferred. A unit test covers hour/weekday grouping and unique-member aggregation, but backend xUnit execution remains stalled. The Release test-project build passed with 0 warnings and errors; Gym Web and SuperAdmin builds, all 31 and 18 frontend tests, and both application ESLint checks passed. Checkpoint `cdb03d7` preserves this increment.

## Phase 12.5 receivable aging in progress

The report now computes current and overdue buckets from actual invoice due dates and verified payment allocations through the existing `MemberLedger`. It uses 1–30, 31–60, 61–90 and over-90-day intervals plus explicit missing-due-date counts. The branch/currency/end-date history read is capped at 2,000 source events; above that, the API returns aging unavailable, never partial totals. Backend project build passed with 0 warnings/errors. Both React applications built; Gym Web 31/31 and SuperAdmin 18/18 tests and app ESLint checks passed. Aging regression tests compile but were not executed.

Checkpoint `7f102b3` preserves this implementation and establishes `AGENTS.md`, `docs/roadmap/MASTER_ROADMAP.md`, `REQUIREMENTS.md`, `CURRENT_TASK.md` and `PROGRESS.md` for future-session continuity.

## Continuation 12.8 — package version reporting

The backend membership summary now counts active memberships by package code and historical `Code@vN`, using the version stored on each membership term. Gym Web displays an accessible table of active counts by historical version and explicitly separates those counts from invoice totals and collections. A regression test was added and compiles. The focused xUnit rerun again aborted before test discovery/execution: the VSTest testhost failed to connect after 10 seconds and the runner exited 1. The backend Release test-project build passed with 0 warnings/errors. Gym Web completed 31/31 tests, a production build and ESLint. SuperAdmin completed 18/18 tests, a production build and ESLint. Database verification remains deferred. Source checkpoint: `f052264`; continuity checkpoint: `c48a031`.

### xUnit/testhost diagnosis

`dotnet test --list-tests --diag` reached VSTest discovery, which launched the testhost, then waited for its connection. It ended after the SDK's 90-second connection timeout with `TestPlatformException: vstest.console process failed to connect to testhost process`; no test list or counts were emitted. A focused `BusinessAnalyticsTests` run with process-scoped `VSTEST_CONNECTION_TIMEOUT=10` logged `WaitForRequestHandlerConnection` result `258` (failure), printed `Test Run Aborted`, and the `dotnet test` process exit code was **1**. The log reported the launched testhost PID still running at timeout; follow-up `Get-Process` found that PID absent. No unrelated process was stopped. No test case was discovered or executed in these attempts. The cause of the failed host-to-runner connection remains unresolved; this evidence does not prove a test failure or a test pass.

Offline dependency checks: `npm audit --offline` reported 0 vulnerabilities for each React app. `dotnet list ... package --vulnerable --include-transitive` could not complete: NuGet returned `NU1301` because access to `api.nuget.org:443` was forbidden. Its attempted restore temporarily made `--no-restore` compilation fail; assets were restored from the existing local global-packages cache only (`dotnet restore --source C:\Users\Techno One IT\.nuget\packages -p:NuGetAudit=false`) and the backend Release test-project build then passed again. No dependency versions or project files changed. NuGet advisory status remains unverified.

Database-backed API behavior, RLS and tenant/branch isolation still require an approved isolated PostgreSQL environment. Preserve all Phase 11 backup/recovery, vendor and hardware, physical access, production worker, offline authentication and disconnected financial posting blockers in `docs/RELEASE_BLOCKERS.md`.

## Verification snapshot at final continuation

- Backend source/test assembly: Release build succeeded with 0 warnings and 0 errors. Focused backend `dotnet test` did not return a test result: one test assembly matched; testhost connection timed out at 10 seconds; run aborted; process exit code 1; 0 test cases executed. Therefore no backend tests are counted passed or failed in this run. The historical baseline of 42 PostgreSQL-dependent skips is not a current passing result.
- Gym Web: 31/31 tests passed; production `tsc -b && vite build` passed; ESLint passed; offline npm audit reported 0 vulnerabilities.
- SuperAdmin: 18/18 tests passed; production `tsc -b && vite build` passed; ESLint passed; offline npm audit reported 0 vulnerabilities.
- Current-run total: 49 frontend tests passed, 0 frontend failures. Backend tests: 0 executed, 0 passed, 0 failed (runner abort); PostgreSQL tests not run. Do not combine these with historical test counts.
- Full `.slnx` Release build was attempted and failed: both `.esproj` wrappers could not resolve `Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494`; 2 warnings, 3 errors. The projects that compiled before the wrapper errors included all C# solution projects and the backend test assembly, but that is not a successful full solution build.
- `git diff --check` passed for staged checkpoint content. NuGet advisory scan remains unavailable (`NU1301`, blocked NuGet service); no current NuGet vulnerability result. Actual PDF/XLSX verification, PostgreSQL report SQL/RLS, authenticated browser workflows, disconnected bundle checks and restore verification were not performed.
- Phase 12 is still incomplete. Latest implementation checkpoint is `f052264`; continuity records are `c48a031` and the final verification record follows. No Phase 13 implementation was started.

## Local checkpoint

The first verified Phase 12 reporting checkpoint is `a95ab64` (`Add branch business analytics reports`). The protected unrelated changes and private untracked files are not part of the checkpoint.

## Prompt #53 continuation — substantive reporting and environment recovery

### Implemented source

- `FinancialAnalyticsBuilder` now reports per-account external debits and credits separately from opening-balance movements and internal-transfer net. These are period journal movements, not closing balances. The authorized report endpoint and Report Center expose an accessible table.
- Membership analytics now calculate distinct-member 30-day renewal retention only where a full 30-day follow-up is observable. Rate denominator is eligible distinct members; numerator is members with a renewal start on expiry through 30 days later. Empty cohort yields unavailable (`null`); expiration is not churn.
- Attendance analytics now include weekday-by-local-hour observation cells and an accessible 7-by-24 table. It is a scan-observation heatmap, not logical time-slot attribution, confirmed physical attendance or occupancy.
- Added genuine XLSX export using ClosedXML 0.105.1 (cached metadata declares MIT). Workbook has Summary, Daily activity and Account movement sheets, typed date/numeric cells, frozen headers, filters and aggregate-only data. A focused direct harness reopened the XLSX, verified sheet names/types/value/formula safety, and invoked four other reporting test bodies. All five direct method bodies passed. They are not xUnit execution.
- The same endpoint enforces existing `reports.view`, `reports.export`, branch authorization and export audit before emitting XLSX. The API endpoint still requires PostgreSQL verification.

### Verification recovery

- Installed SDKs are 10.0.405 and 11.0.101; `global.json` selects 10.0.405. Runtime 10.0.16 is present. `dotnet` MSBuild version is 18.9.25; Visual Studio MSBuild at `...\MSBuild\Current\Bin\amd64\MSBuild.exe` is 18.13.2.60702.
- `Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494` was not missing. It exists with `Sdk.props` and `Sdk.targets` in `C:\Users\Techno One IT\.nuget\packages`; the sandbox process default NuGet global cache is `C:\Users\CodexSandboxOffline\.nuget\packages`. Process-scoped `NUGET_PACKAGES` pointing at the existing package cache resolved the SDK. Full solution Release build then passed with 0 warnings and 0 errors.
- VSTest remains blocked. A post-restart bounded run exited 1 with 0 tests executed. Its diagnostic host log shows `SocketException (10013)` in `TestRequestHandler.InitializeCommunication` on the loopback handshake before test discovery. This is consistent with the current execution environment’s local socket restrictions. Normal user PowerShell commands are documented in `docs/roadmap/CURRENT_TASK.md`.
- NuGet API connection probe exited 7 before TLS (“Could not connect to server”). NuGet vulnerability advisory scan remains unavailable. Do not infer a clean result.

### Current-source verification

- Full solution Release build: passed, 0 warnings/errors, with the process-only `NUGET_PACKAGES` path described above.
- Backend test project Release build: passed, 0 warnings/errors. VSTest: 0 executed, 0 passed, 0 failed, runner aborted before discovery. Direct harness: 5 focused test bodies passed; this count is separate and is not xUnit.
- Gym Web: 31/31 passed, production build passed, ESLint passed.
- SuperAdmin: 18/18 passed, production build passed, ESLint passed.
- Offline npm audit: 0 vulnerabilities for each React app. NuGet vulnerability scan: unavailable. No real PostgreSQL tests were run; historical skipped tests are not current passes.

### Remaining Phase 12 work

Logical multi-slot utilization, branch comparisons, package sales/collections and fuller payment reports, PDF, saved/scheduled reports, forecasting, SuperAdmin platform metrics, CSV content checks, query/performance limits, authenticated browser tests and PostgreSQL/RLS/export authorization remain incomplete or deferred. See the updated persisted checklist and blockers. Phase 12 is incomplete; Phase 13 has not started.

Implementation checkpoint 12.9 is `11c2a93` (`Add retention heatmap and XLSX reports`). The subsequent continuity commit records this hash and final verification status.

## Prompt 53 resumed continuation – payment method tranche

**Implementation:** branch finance response now groups verified journal cash movement by payment method for `verify`, `verifyAdvance`, `refund` and `reverse` events. Grouped values retain exact decimal arithmetic and expose collection, refund/reversal and net collection amounts. Records with blank/missing method values are omitted rather than guessed. Gym Web renders an accessible table, and genuine XLSX output includes a `Payment methods` worksheet when classified events exist. No member-level rows are exported.

**Verification:** backend Release test-project build passed (0 warnings/errors); full solution `.slnx` Release build passed (0 warnings/errors). The new payment-method test body passed when invoked from a temporary .NET console harness; this is not an xUnit result. Harness restore reported NU1900 because nuget.org audit metadata was unavailable. Gym Web first run after the API shape change had 30 passed / 1 failed because its mock lacked the new field; the fixture was updated, and repeat run passed 31/31. SuperAdmin passed 18/18; both app production builds and both app ESLint checks passed. A focused backend VSTest run matched the test DLL and exited 1 after the 10-second testhost connection timeout with zero cases discovered/executed. Existing socket 10013 evidence remains. Compilation is not a backend test pass.

**Current continuation:** source and test changes are checkpointed at `aa1c413`. Remaining independent gaps include logical slot attribution/utilization, cross-branch authorized comparisons, complete receivable/payment detail, PDF, saved/scheduled reports, forecasting, SuperAdmin platform metrics, and wider security/performance/export qualification. PostgreSQL, NuGet advisory, authenticated browser and platform-wide analytics qualification remain deferred/unavailable. Phase 12 is not complete and Phase 13 was not started.

Continuity/status checkpoint for this source increment: `f1e980c`. Phase 12 remains partial; use the persisted checklist for the next source work.

## Prompt 54 verification recovery and 12.11 reporting increment

### External xUnit verification reported by the owner

The owner ran `BusinessAnalyticsTests` in normal Visual Studio 2026 Developer PowerShell: **12 discovered, 12 passed, 0 failed, 0 skipped**, total 3.0667 seconds, xUnit adapter 3.1.4, .NET runtime 10.0.16. This is external xUnit execution for the then-current BusinessAnalyticsTests. It does not include the newly added `ReportSlotAnalyticsTests` cases or the later heatmap/time-slot XLSX assertions.

The Codex sandbox reporting test filter still fails before discovery: VSTest matched the DLL, then the host failed to connect after 10 seconds, exit 1, zero cases executed. Prior diagnostics report loopback `SocketException (10013)`. This supports the owner report that the earlier failure was specific to the Codex execution environment for the tested analytics logic. No security configuration was changed.

### Source implemented

- Added `/api/v1/gym/reports/branches`, requiring `reports.view`, checking every branch against the server-derived authorized set, and limiting comparison to 2-32 branches. Member counts use stored home branch, attendance uses visit branch, and financial values use journal branch. Metric sections are omitted when permission is absent. Attendance and finance source loads are capped at 100,000 events and become unavailable rather than partial when exceeded.
- Added `ReportSlotAnalyticsBuilder` using the existing `TimeSlot.Open` semantics and access-policy journal history. It chooses policy revision by observation timestamp, counts an entry observation in at most one open overlapping slot (shorter interval, then slot ID), and separates current direct-member assigned counts from period observations. Package/inherited/restrict and legacy schedule ambiguity, corrupt/over-limit history are reported unavailable rather than silently counted.
- Corrected the report JSON to include existing weekday-hour heat cells. The XLSX includes all 168 attendance weekday/hour cells and a time-slot usage sheet, including unavailable reason metadata.
- Gym Web receives authorized branch choices from Workspace, supports a bounded 2-32 selection, and shows a comparison table with home/visit attribution and explicit unavailable cells.

### Verification for this increment

- Full solution Release build: passed, 0 warnings and 0 errors after a restore using existing package cache with NuGet audit disabled for that restore; the NuGet advisory scan remains separately unavailable.
- Gym Web: 31/31 passed; production build and ESLint passed.
- SuperAdmin: 18/18 passed; production build and ESLint passed.
- Three slot test bodies and the updated XLSX test body passed via direct console-harness invocation. These are not xUnit results.
- Bounded Codex VSTest filter: 0 tests discovered/executed, exit 1 on testhost loopback connection timeout.
- PostgreSQL endpoint/RLS authorization, branch data isolation, policy query execution and report performance remain unverified. No real database tests were run.

The source increment is checkpointed at `53db68c` (`Add branch and time-slot reporting`). Phase 12 remains incomplete. Package-level slot expansion, complete receivable/payment reporting, PDF, saved/scheduled reports, forecasting, SuperAdmin platform analytics and remaining export/security qualification are still open. Phase 13 remains unstarted.

### Checkpoint and verification refresh

- Local source checkpoint: `53db68c`. Documentation and continuity updates are pending a separate explicit-file checkpoint.
- After that source checkpoint, Gym Web reran with `npm.cmd`: 31/31 tests passed, production build passed, ESLint passed, and offline npm audit reported 0 vulnerabilities. SuperAdmin: 18/18 tests passed, production build passed, ESLint passed, and offline npm audit reported 0 vulnerabilities. `npm.ps1` was blocked by the existing execution policy shim; `npm.cmd` ran without changing security configuration.
- The full solution Release build after source changes passed with 0 warnings/errors. These results do not execute backend xUnit tests. The only reported external xUnit result is the owner-reported older `BusinessAnalyticsTests` run (12/12); newer slot/XLSX test bodies have direct-harness evidence only.
- No PDF, saved or scheduled report service, forecast, or SuperAdmin platform analytics implementation is present at this checkpoint. Do not mark Phase 12 complete from these results. PostgreSQL/RLS, real report query authorization, authenticated browser workflows, NuGet advisory scan, and all inherited release blockers remain open.

## Active 12.12 implementation after `107b1e1`

- Added package-aware slot analytics for exact membership package/version and access-policy slot references. Membership state is resolved as of each observation; current assignments are calculated as of the range end. Package assignments limited to a subset of doors remain unavailable because the event record does not identify the observed door. Replace/restrict/inherit overrides and ambiguous membership history also remain unavailable.
- Added ledger-derived invoice/payment reporting: paid, partially paid, outstanding-balance, overdue and credited invoice totals; verified, pending, rejected, fully refunded and reversed payment counts; payment amount, refund amount and unapplied advance balance. It reuses `MemberLedger`, actual invoice due dates and the bounded 2,000-event finance history. This is management reporting, not statutory accounting.
- Report Center and XLSX display those totals. XLSX is generated in the focused direct harness and reopened to verify worksheet structure and numeric cell types. No PDF export exists yet.
- Full solution Release build passed 0 warnings/errors. Gym Web 31/31, production build and ESLint passed. Six focused backend test bodies passed through direct invocation only, not xUnit. The current source has not received the owner's external xUnit run.
- Source batch 12.12 is checkpointed at `063d49a`. Continue with genuine PDF, persisted saved/scheduled reports and expanded SuperAdmin analytics; preserve all database, security, backup, device and accounting blockers.

### Verification and source batch 12.13

- Added package invoice performance based on the historical package code/version referenced by each membership period. Invoices without a valid historical membership-period mapping are grouped as unattributed. Metrics are invoice count, invoiced amount, ledger allocations, credits and outstanding balance; the report does not apply current package prices to historical sales.
- Added a 30-day non-renewal count equal to the eligible distinct-member cohort less observed renewals. UI text distinguishes this from confirmed churn.
- Latest full backend xUnit execution rebuilt current source outside the restricted sandbox: **301 discovered, 259 passed, 42 skipped, 0 failed**. All 42 skips are PostgreSQL-dependent. Full solution Release build: 0 warnings/errors. Gym Web: 31/31, production build and ESLint passed. SuperAdmin: 18/18 in the latest unchanged application run. Combined current passing count across runs is 308 (259 backend + 31 Gym Web + 18 SuperAdmin), with 42 skipped; do not add earlier runs.
- An earlier backend full suite was reported by the owner as 295 discovered / 253 passed / 42 skipped / 0 failed with `--no-build`. The local checkpoint DLL hash for `53db68c` was recorded, and it contained the slot tests; the external run did not provide its own hash. The current rebuilt 301-case run supersedes it for current source.
- Source batch 12.13 was checkpointed at `f915e07`. PostgreSQL/RLS/report query authorization remain unverified. PDF export, persistent saved/scheduled reports, forecasting, and broader platform/device analytics remain incomplete.

### Verification and source batch 12.14 (`ff2690a`)

- Added a 30-day exposure builder from actual membership terms and ledger data. It counts unambiguous active renewable terms expiring within 30 days and shows potential renewal amount at stored package-version price (joining fees excluded). Ambiguous active terms that intersect this horizon are excluded and counted separately. This is an assumption, not guaranteed revenue.
- Added outstanding invoice balance due within the next 30 days using actual invoice due dates and ledger allocations as of report end. It does not forecast whether payment will arrive.
- Report Center and genuine XLSX include these values and assumptions. No PDF or scheduled report persistence is claimed.
- Focused xUnit test: 1/1. Full backend xUnit after the final source build: **302 discovered, 260 passed, 42 PostgreSQL-dependent skipped, 0 failed**. Full solution Release build: **0 warnings, 0 errors**. Gym Web: **31/31**, SuperAdmin: **18/18**. Both React production builds and both application ESLint checks passed.
- Source checkpoint `ff2690a` records this increment. PostgreSQL/RLS, actual report endpoint execution, genuine PDF, saved/scheduled report persistence, historical collection trend, wider SuperAdmin/device analytics, and production performance remain open.

### Verification and source batch 12.15

- Added actual 12-month UTC tenant registration counts to the platform tenant statistics response and an accessible SuperAdmin dashboard table.
- Expanded the platform SaaS billing summary with plan-version distribution, cancelled subscriptions and normalized recurring MRR/ARR for active currencies even when no invoice is present. MRR/ARR use recurring plan price and exclude one-time charges; collections/outstanding balances remain separate. SuperAdmin shows the plan distribution. No gym-member or gym-ledger details are exposed by these additions.
- Backend xUnit: **303 discovered, 261 passed, 42 PostgreSQL-dependent skipped, 0 failed**. Full solution Release build: **0 warnings, 0 errors**. Gym Web: **31/31**; SuperAdmin: **19/19**. Both React production builds and application ESLint checks passed. Shared frontend lint invocation is unavailable because `frontend/` has no independent ESLint config; attempts using the app config ignore paths outside its root.

### Resumed verification and source checkpoint

- Source checkpoint: `38ef1c7` (`Add platform tenant and subscription analytics`). It adds monthly tenant registration counts, SaaS plan-version distribution, cancellation totals, and MRR/ARR for active currencies that lack invoice rows. The active-currency case has a regression test.
- Gym Web rerun: **31/31 passed**; SuperAdmin rerun: **19/19 passed**. Both production builds and both app ESLint checks passed after the final frontend formatting change. The source batch Release build was **0 warnings, 0 errors**.
- A bounded resumed backend `dotnet test --no-build` matched `Gymvoryn.Tests.dll`, reported one test file matched, then produced no discovery or test result for 60 seconds. The test process started for this check was stopped. This is blocked execution, not a pass. The earlier reported 303/261/42 result above is not counted again here as a new run.
- `git diff --check` passed; Git emitted only line-ending conversion warnings. NuGet advisory lookup remains network-unavailable; prior offline npm audits reported zero vulnerabilities. No approved PostgreSQL environment or authenticated Chrome workflow was available.
- Genuine PDF was not implemented. PDFsharp 7.0 preview is AGPL-3.0-only; PdfSharpCore 1.3.67 is MIT but uses legacy dependencies, NuGet advisory status cannot be verified, and no local font suitable for the requested Unicode path is bundled. No PDF was generated or represented as verified.
- Tenant growth query and platform billing query remain unexecuted against PostgreSQL/RLS. Saved reports and scheduled report worker/persistence remain unimplemented. Source is checkpointed at `38ef1c7`; this documentation checkpoint records the resumed verification limitation.

## Prompt 59 continuation � saved report and schedule foundation

- Added cloud migration `20270107010001_CloudSavedReports` with account-owned saved preferences, one schedule per saved report, report-run metadata, composite ownership references, branch references, forced tenant RLS and restricted `gym_cloud` grants. Migration execution remains unverified because no approved PostgreSQL environment was available.
- Added owner-scoped list/create/edit/delete and run-preflight APIs. Each route rechecks current grants and authorized branch scope. The run-preflight resolves the saved date range in the tenant timezone and points to the existing CSV/XLSX endpoint. Saved preferences do not persist report contents. Current execution supports one branch; comparison preference is stored but not calculated. Parameters currently must be an empty object.
- Added daily/weekly/monthly schedule configuration API and local-time next occurrence planning with timezone validation, DST-gap adjustment, stable ambiguity selection and bounded retry metadata. There is **no hosted scheduled-report worker, durable due-job claim, execution/retry loop, generated run history/download API, UI schedule editor, or external delivery**. Read response explicitly labels execution `not-configured`; this is not automated scheduling.
- Added schedule rule unit tests to the backend project, but the sandbox VSTest attempt could not connect to its data-collector process: exit 1, 0 test cases executed. Full solution Release build for this source passed 0 warnings/errors. Gym Web 32/32; SuperAdmin 19/19. Both application production builds and ESLint passed.
- Genuine PDF remains unavailable. The exact PDFsharp 6.2.4 listing and tag license were reviewed as MIT/net10 compatible. Its declared minimum `System.Security.Cryptography.Pkcs` 8.0.1 is covered by published advisories; a complete compatible patched dependency graph and full transitive license/advisory review could not be established without NuGet. No package or fonts were acquired. Noto Latin-Greek-Cyrillic is not Urdu coverage; Urdu shaping remains unverified. No PDF was produced.
- No new SuperAdmin installation/device/license/synchronization/backup aggregates were implemented in this increment. Existing tenant/subscription metrics remain as documented above.
- These results do not close PostgreSQL/RLS, actual schedule worker, PDF, export authorization, SuperAdmin operations, or inherited release gates.

### Checkpoint 12.16 � saved reports and schedule configuration

- Checkpoint `014adcb` adds account-bound saved report settings and daily/weekly/monthly schedule configuration. The migration contains forced-RLS preference, schedule and run metadata tables, with owner/branch foreign keys.
- Saved settings can be listed, created, updated with an optimistic version, deleted and run-preflight checked. The existing CSV/XLSX path rechecks current authorization on export. Settings only are persisted. Non-empty custom parameters, comparison calculation and saved multi-branch execution are unavailable.
- Schedule configuration APIs validate cadence, local time, timezone, weekday/month day, enable state and retry bounds, and compute a next occurrence with DST handling. There is no hosted execution worker, durable due claim, retry/restart execution, report history/download API or schedule UI. No external delivery provider is configured.
- Verification: full Release solution build 0 warnings/errors; Gym Web 32/32 with production build and ESLint; SuperAdmin 19/19 with production build and ESLint. Focused backend VSTest failed data-collector connection after 10 seconds, exit 1 and 0 cases executed.
- Database migration/RLS and report authorization are unverified. PDF remains unavailable because NuGet acquisition/transitive security review and font qualification could not complete. No PDF was generated.
- Next: scheduled worker plus owner-facing schedule/history controls, broad platform installation/device/license/synchronization/backup aggregates, safe PDF generation once dependencies are reviewed, then complete regression and requirement handover.

### Prompt 60 � persistence migration regression

- External owner run against prior HEAD `33940cb`: 308 discovered, 265 passed, 1 failed, 42 skipped. Failure: cloud `ModelsAndSecurityScriptsAreConsistent`, expected 14 migration IDs, actual 15. The newly added `CloudSavedReports` migration is legitimate and is after `CloudAccessSettings`; it is cloud-only. The EF snapshots remain unchanged because these are custom raw-SQL tables outside the EF entity model.
- Updated the consistency test for local 11 / cloud 15 migration inventories, explicit final cloud ordering, local/cloud separation, RLS and tenant policy totals (23/32), runtime grants and FK relationships. Removed the migration's `ON DELETE CASCADE` and DELETE grants. Added restrictive ownership FKs for report runs and soft deletion for preferences/schedules so report history can remain referenced.
- Full Release solution build after fixes: 0 warnings/errors. A bounded filtered xUnit attempt still failed before case execution because VSTest could not connect to its data collector (exit 1, 0 executed). Fresh external Developer PowerShell regression is required. The owner's earlier 42 PostgreSQL skips remain deferred.
- NuGet owner report: normal PowerShell reached api.nuget.org TCP 443 and received HTTP 200. Sandbox restore of a temporary isolated project still fails socket 10013. Dependency graph investigated from official pages: PDFsharp 6.2.4 -> Logging.Abstractions >=8.0.3 and Pkcs >=8.0.1; net10 compatible. Review pins Pkcs 10.0.16 (official fix is 10.0.13), Logging.Abstractions 10.0.16, and its net10 dependency DI.Abstractions 10.0.16. The Microsoft packages are listed MIT. Restore, transitive vulnerability audit and binary provenance/hash verification remain unexecuted in the restricted shell.
- Next exact work: run the listed normal PowerShell commands against the rebuilt source to confirm migration consistency; run the temporary project restore and vulnerability/package audit; only then add the PDF dependency to the actual solution. Preserve 42 database skips and all Phase 13/device/backup/security blockers.

## Checkpoint 12.17 � corrected migration consistency

Source checkpoint `ec21e1c` follows a full Release solution build (0 warnings/errors). It updates only the saved report API/migration and the database persistence consistency test.

The added migration is legitimate and cloud-only: local inventory 11, cloud inventory 15. The revised test pins the cloud order, checks these raw SQL tables exist only in the cloud script, validates tenant/account/schedule ownership references, verifies no cascading deletes or runtime DELETE grant, and checks forced-RLS/policy totals of 23 local and 32 cloud. The EF model snapshot remains consistent because these SQL tables are not EF entities.

The owner�s external failing run (308 discovered /265 passed /1 failed /42 skipped) predates checkpoint `ec21e1c`; it does not verify the fix. A sandbox filtered VSTest attempt again executed 0 cases due data-collector handshake timeout. PostgreSQL-dependent tests remain unqualified.

The source checkpoint also removes the preference/schedule cascade behavior and uses soft deletes. Future `report_runs` rows have matching tenant/schedule/report/account FKs. Actual migration execution and runtime-role behavior remain database-deferred.

PDFsharp 6.2.4 is listed as MIT, owned on NuGet by PDFsharp-Team and linked to `empira/PDFsharp`; it targets net10. Its direct package constraints are Logging.Abstractions >=8.0.3 and Pkcs >=8.0.1. A temporary net10 review project now pins Pkcs, Logging.Abstractions and DI.Abstractions to 10.0.16. Official NuGet listings mark the Microsoft dependencies MIT; Pkcs advisory fixes start at 10.0.13. Owner normal shell NuGet is reachable; sandbox restore is still blocked. Package restore graph/audit/signature result remains pending.

# Prompt 60 source continuation — PDF export

The repository now includes a PDFsharp 6.2.4 renderer for the authorized single-branch business report endpoint. It emits a real PDF using authorized tenant/branch data, dates, filters, currency and management summary, with bounded daily rows, repeated headings and page numbers. Existing report permissions determine available metrics. Saved-report validation and a cloud-only migration now accept PDF.

Owner reports package signature/hash/advisory review passed. Local restore used the retained reviewed cache. Product uses Windows-local Arial and bundles no font. Urdu shaping and non-Windows rendering are not qualified. Source regression tests cover multipage output, Unicode metadata, font embedding, limits and cancellation.

Verification on this source: full solution Release build succeeded with 0 warnings/errors. Focused VSTest exited 1 after a 60-second data-collector connection timeout, with 0 executed tests. The owner-reported 308 discovered / 266 passed / 42 skipped / 0 failed backend run predates this PDF source change. Gym Web 32/32 and SuperAdmin 19/19 are prior baselines and do not cover frontend changes. Cloud migration and RLS remain unverified.

Remaining: scheduled report execution, protected generated-report storage/history and authorized downloads, schedule UI, other reporting/security gaps, operational SuperAdmin analytics, output inspection through normal test runner and PostgreSQL qualification. Do not claim Phase 12 complete or production ready.
Package follow-up: NuGet signature verification returned exit 0 for all four exact reviewed package files; this sandbox also emitted NU3018/NU3028 because certificate revocation endpoints could not be reached, so revocation checking remains open. Product-wide NuGet vulnerability lookup failed with socket 10013.
## Report Center PDF wiring

Gym Web's shared Business Reports screen now offers PDF download and allows PDF as a saved export preference. It calls the protected blob route and sanitizes saved export filenames. Gym Web passed 32/32, SuperAdmin 19/19, both React builds passed and both app ESLint checks passed after this source change. These results do not verify authenticated PDF endpoint behavior or database-backed saved preferences. Scheduled report UI, background execution, generated artifact history and downloads remain unimplemented.
Local checkpoints: fef6d48 (backend PDF export/migration/source tests) and 88389a8 (Gym Web PDF action/saved format). Backend xUnit remains unexecuted for PDF; UI runs passed.
## Prompt 61 source verification update

Current source adds PDF summary figures for membership states, expiry/retention, attendance observation provenance, logical slot count and receivable aging. A temporary synthetic harness generated and reopened a three-page 87,899-byte PDF with a Gym Café metadata title and embedded font resource. Foxit viewer inspection did not complete. The sample is not an authenticated API export. No xUnit PDF case ran.

The saved-report schedule UI can create/update, enable/disable and soft-delete schedule configuration with server version checks. The backend deletion path is tenant/account/branch scoped and emits audit history. The UI explicitly states that automatic execution and generated history are unavailable. No scheduler, run persistence, output encryption or download path was implemented in this batch.

Fresh verification: solution Release build 0 warnings/errors, Gym Web 33/33 tests, SuperAdmin 19/19 tests, both production builds and both app ESLint checks. Focused backend VSTest failed before execution at the data-collector loopback handshake after 90 seconds (exit 1, zero executed cases). No new backend xUnit result. PostgreSQL remains unexecuted. NuGet certificate revocation and full product advisory status remain open.

Phase 12 remains incomplete; commercial readiness is not claimed.

### Prompt 61 follow-up after checkpoint cda7ce2

- Added membership-state, expiry/retention, observation-provenance, logical-slot and receivable-aging details to the first PDF page. Extended the synthetic multipage PDF regression fixture to supply these fields; the current test assembly compiles, but VSTest did not execute it.
- Latest full solution Release rebuild: **5 NU1900 NuGet vulnerability-service connectivity warnings, 0 errors**. An earlier build for checkpoint cda7ce2 was 0 warnings/0 errors. Do not hide the audit warning. Gym Web remains 33/33, SuperAdmin 19/19; both application builds and ESLint checks passed.
- Current backend focused test attempt matched one assembly, then the VSTest blame data collector loopback connection timed out after 90 seconds (exit 1, zero tests executed). This is not an application test failure or pass. Fresh backend xUnit execution is required in normal Visual Studio Developer PowerShell.
- The PDF synthetic sample structural check is a direct harness result only. Desktop reader viewing remains unverified. The hosted report scheduler and protected report history/download are still unavailable.
Current reviewed code/test checkpoint: `e988312` (follows `cda7ce2`). Working tree changes shown at session handoff are only preserved unrelated `Gymvoryn.slnLaunch`, `docs/PHASE_10F_COMPLETION_REPORT.md`, and private untracked files. Resume Phase 12 with scheduler worker/history and SuperAdmin operational analytics; do not start Phase 13.
## Prompt 62 continuation — hosted report execution

Status remains **PHASE 12 SOFTWARE FOUNDATION — PARTIAL VERIFICATION**. Source now includes a cloud hosted scheduler and generated-report history/download path. Claims are limited to compilation and frontend verification until backend xUnit and PostgreSQL are run.

Worker source uses tenant-scoped transactions and `SKIP LOCKED`, leases, bounded retries and revalidation of current account, tenant, branch, permissions and report entitlement. It stores CSV/XLSX/PDF bytes as Data Protection ciphertext with SHA-256, size, creation and expiry metadata. Run artifacts publish with the row transaction; retention changes expired rows to metadata-only expired state. History is bounded to 50 records per page and download reauthorizes. Gym Web 33/33; SuperAdmin 19/19; both app production builds and ESLint pass. Full solution Release build: 0 errors, 5 NU1900 advisory-source warnings.

Focused backend xUnit did not execute cases. VSTest matched the test DLL; diagnostic recorded data collector PID 10740 listening at `127.0.0.1:49433`, then awaiting a 90-second connection. The command was interrupted and is not counted. Infrastructure and test project compile successfully. The external command is in `docs/roadmap/CURRENT_TASK.md`.

Still unverified: cloud migration and forced RLS execution; concurrent claims, leases, retries, service restart, cancellation, actual artifacts and downloads; cross-tenant/branch/permission denial; key-ring persistence across hosts; dedicated least-privilege worker role; synchronous render cancellation; desktop PDF reader issue; all inherited PostgreSQL, accounting, backup, hardware, device synchronization, offline and Phase 13 blockers. No commercial readiness claim.

Checkpoint `fbd5c9c` contains the Prompt 62 scheduled report source. The working tree still preserves prior unrelated/private files outside this commit.

A follow-up hardening increment bounds generated-run history reads with 50-row pages and a 51-row lookahead, backed by a report-owner index. Schedule write actions now require export permission at the API and UI. Source compiles and Gym Web tests/build/lint pass; no backend xUnit cases ran.

Latest source checkpoint is `39d4c16`. Full Release build succeeded with 0 errors and 5 NU1900 vulnerability-index warnings; frontend and test/build results are recorded in CURRENT_TASK. No backend xUnit cases ran on this source.

## Prompt 63 continuation status (2026-12-31)

Parent source was `cb60600`. Owner-reported rebuilt backend xUnit at that exact HEAD: 311 discovered, 269 passed, 0 failed, 42 PostgreSQL-dependent skipped; build time 21.2 seconds and five NU1900 advisory-source warnings. Gym Web 33/33 and SuperAdmin 19/19 are separate prior frontend results. Those results do not cover this continuation's edits.

Implemented after the parent HEAD: dedicated cloud report-worker connection identity (`gym_report_worker`), fail-closed worker activation without dedicated identity and durable protected key configuration, migration source for tenant-RLS-scoped least-privilege report source access, custom account/branch permission and entitlement revalidation before artifact publication, certificate-pinned persistent Data Protection configuration, and migration/identity regression test source. No new SuperAdmin cross-tenant operational aggregate was completed.

Verification on this source: infrastructure and test project compile; full solution Release build passed with 0 errors and five NU1900 vulnerability service warnings. Focused xUnit attempt matched one DLL, timed out connecting to the data collector after 15 seconds, exited 1, and executed 0 cases. `git diff --check` passed. No PostgreSQL database, migration, RLS, role, durable key-ring restart, worker concurrency or artifact retrieval was executed. No new PDF was visually inspected. Current backend xUnit counts remain unverified for this source.

Status: **PHASE 12 SOFTWARE FOUNDATION � PARTIAL VERIFICATION**. See `docs/roadmap/PHASE_12_REQUIREMENTS.md`, `docs/roadmap/CURRENT_TASK.md` and `docs/RELEASE_BLOCKERS.md` for requirement status and exact external test command. Phase 13 has not started.

### Verification after checkpoint 6154a2b

- Gym Web: 33/33 passed; production build and ESLint passed.
- SuperAdmin: 19/19 passed; production build and ESLint passed.
- Shared `frontend` has no package scripts of its own; its files are consumed from both application builds and covered by their ESLint invocation only where ESLint traverses the app project. A standalone shared-package lint command is unavailable.
- Full .NET Release build is on this source and passed with 0 errors, 5 NU1900 warnings (NuGet vulnerability metadata unavailable). The test project compiles. Focused VSTest had 1 assembly match, then a 15-second data-collector connection timeout and 0 executed tests.
- Git whitespace check passed. The checkpoint is local only; no remote push.

## Prompt 64 continuation report — 2026-12-31

Status remains **PHASE 12 SOFTWARE FOUNDATION — PARTIAL VERIFICATION**.

### Platform operational analytics source

Added platform endpoint `/api/v1/platform/analytics/operations` and integrated it into the existing SuperAdmin Organizations dashboard. The route requires the platform `tenants.view` authorization policy, rejects a tenant-scoped identity, validates filters and bounds the aggregation to 1,000 tenants, 100,000 installation/device history records per tenant, eight concurrent tenant jobs, 25 models per device page and 25 tenant rows per tenant page. A bound overrun returns unavailable rather than partial totals. The tenant and device page indices are distinct.

Persisted metrics include installation status and quota use; configured device records by manufacturer/model/family with catalog evidence and enabled/disabled/unknown states; current active/expired/revoked licenses and 7/15/30/90-day expiry windows; monthly installation/device/license-event rows; current checkpoint pending/failure counts, 24-hour contact staleness and last reported completion; backup policy coverage and reported/failed/overdue status. Existing tenant growth and SaaS plan/MRR/ARR analytics remain in their existing surfaces. No gym member identities or gym financial transactions were added to the platform response.

Unavailable evidence is explicit: synthetic device provenance, physical device configuration/verification, live device connectivity, historical synchronization failure trend, actual restore qualification and recovery readiness. Catalog candidate count does not represent deployed device integrations. License trend is issue/revoke event volume, not net active-license growth. Backup policy presence is not evidence of successful recovery.

### Worker security follow-up

The source retains a dedicated `ReportWorkerDatabase` connection and `gym_report_worker` identity for tenant-scoped work. Migration source checks the role is non-inheriting and non-privileged, has no memberships and grants bounded tables/columns under existing forced RLS policies. The hosted service uses the existing `gym_console` identity only to enumerate tenant IDs, then switches to the dedicated worker identity for tenant data. It does not use the worker role to bypass tenant RLS. Execution revalidates tenant/account/branch/schedule/permissions/financial permission/entitlements before generation and again before protected publication; download reauthorizes and checks expiry/finance permission.

Data Protection uses application isolation and needs an existing fully qualified non-reparse key-ring path plus SHA-256-pinned private-key protector certificate. Missing configuration disables the worker. Prior protector certificate pins are supported. No key ring/certificate was provisioned or tested. Role grants, RLS, tenant enumeration boundary, lease locking, atomic claims, revocation races, encryption, artifact download and cleanup remain PostgreSQL/deployment-unverified. Review found the cleanup query was unbounded; each worker pass now expires no more than 100 artifacts using `FOR UPDATE SKIP LOCKED` and preserves run rows/audit metadata.

### Verification

- Full solution Release build: succeeded, 0 errors, 5 NU1900 warnings because NuGet advisory metadata was unavailable; build used only a process-scoped `NUGET_PACKAGES` path.
- Gym Web: 34/34 passed. SuperAdmin: 19/19 passed. These are separate app runs.
- Both React production builds: succeeded. Gym Web ESLint, SuperAdmin ESLint and shared frontend ESLint: passed.
- Offline production-only npm advisory audits: 0 vulnerabilities for Gym Web and 0 for SuperAdmin; development dependencies were excluded from these offline audits.
- Backend current-source focused VSTest: one assembly matched, then testhost connection timed out after 10 seconds (exit 1; 0 tests executed). Diagnostic file: `%TEMP%\\Gymvoryn-prompt64-platform-ops-verified-source.diag.log`. No backend test pass is claimed. Owner-provided parent-source result is still 311 discovered/269 passed/0 failed/42 PostgreSQL skipped at `cb60600`; it does not cover the present source.
- No approved isolated PostgreSQL was available and no database was provisioned or used.

### Outstanding gates

Report aggregate SQL, console/discovery and tenant-scoped identity boundaries, forced RLS, new worker role grants, current-source backend xUnit, cross-tenant/branch behavior, query performance, real migration and worker execution remain unverified. Historical collection/saved comparison breadth and other checklist partials remain to be reviewed; do not claim all Phase 12 requirements complete. PDF desktop visual inspection, font/Unicode/Urdu shaping and prior `PdfCheck.exe` crash origin remain unresolved. Preserve backup/recovery, accounting, vendor/physical device, bidirectional device push, standalone operation, offline staff authentication, disconnected financial posting, Phase 13 appearance, installer and secure-update blockers.

The exact normal Developer PowerShell command for fresh backend xUnit execution is recorded in `docs/roadmap/CURRENT_TASK.md`. Phase 13 has not started.

Local implementation checkpoint for this continuation: `7351ee8` (`Add platform operational analytics`). The completion status remains partial verification, not Phase 12 completion.

Follow-up UI checkpoint `5155d1a` adds monthly bar visuals using local CSS and preserves exact accessible tables, avoiding a new chart dependency. After this change Gym Web passed 34/34, SuperAdmin 19/19, both production builds and all three lint scopes passed. Trend rows are selected-period event/registration counts; equivalent prior-period comparisons remain unimplemented. Backend and PostgreSQL verification status remains unchanged.

A full solution Release build was also rerun after checkpoint `5155d1a`: 0 errors, 5 NU1900 NuGet advisory-service warnings. React builds after the local chart change completed without chunk-size warnings.

## Prompt 65 — comparison source and verification

The source after `559c6cf` adds equal-length comparison range resolution, permission-aware metrics in API/Report Center, and export integration. Scheduled CSV/XLSX runs retain the comparison mode in the protected run parameter snapshot and retry using it. Package metric is historical outstanding balance at each as-of date, not package sales flow. Current xUnit attempt executed 0 due testhost/data-collector connection timeout; source tests were compiled only. Web 34/34, SuperAdmin 19/19, production builds/lint passed; Release build 0 errors with 5 NU1900 warnings. Real query/export, RLS, migration and worker execution are PostgreSQL-unverified.

Comparison caveats: branch-specific timezone unavailable; unequal month/year shifts retain totals and include daily-average changes while withholding total percentage; historical-import completeness is not represented by a coverage watermark; saved parameter object remains empty-only; multi-branch saved execution is not supported; scheduled PDF remains unavailable. This does not complete Phase 12.

Owner test baselines: `cb60600` 311 discovered/269 passed/42 skipped/0 failed; `64d54fe` 312/270/42/0 plus five NU1900 warnings. They are independent historical runs and not evidence for current source.

Final Prompt 65 verification after calendar-duration normalization: full solution Release build succeeded with 0 errors and 5 NU1900 warnings; Gym Web 34/34; SuperAdmin 19/19; Gym Web and SuperAdmin production builds and ESLint passed; shared `frontend` lint passed using `Gymvoryn.Web/eslint.config.js` from repository root. Production-only offline npm audits reported 0 vulnerabilities in both applications. These do not verify xUnit or PostgreSQL.

Checkpoint `0dae1b8f79bf016e2c06f7d91c99ed1aa8283693` (`Add period comparisons to business reports`) contains the Prompt 65 implementation. Current verification is a successful Release build (0 errors/5 NU1900), Gym Web 34/34 and SuperAdmin 19/19, both app builds and ESLint plus shared frontend lint. The sandbox xUnit attempt on an intermediate source build executed 0 due testhost handshake timeout. Final-source xUnit was not rerun; current-checkpoint test pass count is unavailable. PostgreSQL remains unverified.

After the final Release build, VSTest matched the current backend test assembly, then failed the 10-second data-collector handshake (exit 1, 0 cases executed). Diagnostic: `%TEMP%\Gymvoryn-prompt65-final-source.diag.log`. This result pertains to the final comparison source; it is neither a test pass nor an application assertion failure.

## Prompt 66 — consolidated source implementation

Base: `52da557`. This batch adds saved multi-branch execution and CSV/XLSX/PDF exports; scheduled multi-branch runs with bounded merge paths, complete branch authorization checks and saved/schedule version revalidation before publication; branch-specific timezone storage and tenant fallback in both migration paths; and a dedicated report-worker fixture connection. Branch backup JSONL includes safe branch configuration/timezone metadata. Business reports include bounded visit-limit capacity ratios from deduplicated qualifying attendance observations, recorded device registration configuration aggregates, and configured backup catalog status. Access-decision and staff analytics explicitly return unavailable because those branch-scoped facts are not persisted; physical connectivity/device qualification is also unknown. Historical completeness remains unknown without an attested source coverage watermark.

Saved report parameter validation/persistence remains deliberately limited to a canonical empty object: current report inputs are represented by typed top-level fields, and the generators do not consume arbitrary JSON parameters. No unsupported parameter key is accepted or silently ignored.

Verification: full solution Release build passed with 0 errors and 5 NU1900 advisory-index connectivity warnings. Gym Web: 34/34; SuperAdmin: 19/19. Both React production builds and app ESLint passed; shared frontend ESLint passed. Offline production-only npm audit: 0 vulnerabilities in each app. Backend project build passed; current focused xUnit did not return a test result and was interrupted after waiting on the VSTest data-collector handshake. No backend tests are counted as executed/passed for this source. No approved isolated PostgreSQL environment was present. New migrations, RLS, dedicated worker role, scheduled claims, revocations, branch exports and retrieval were not database-executed. PDF outputs and merged artifacts were not actually generated/inspected in this batch. Phase 12 remains partial verification; no commercial readiness claim.

Local source checkpoint: `19c2eae50761782400394b693a58e716b68d8061` (`Complete branch-aware Phase 12 report source`). No remote push was made.

## Prompt 67 visit-limit regression correction

The owner-provided 333/289/1/43 run was against the pre-correction source and had one visit-limit utilization assertion failure. Root cause was an inconsistent test fixture: Dec 1–2, 2026 touches one weekly and one monthly capacity bucket, while its weekly/monthly expected percentages assumed two buckets. The calculation deduplicated the repeated operation and counted three distinct visits. Corrected the first test to use May 31–June 1, 2026, which crosses a Monday week boundary and month boundary; retained the 75% daily, 37.5% weekly, and 18.75% monthly expectations. Added a same-week/month regression asserting 75%, 75%, and 37.5%. No production calculation was changed.

After the fix, the test project and full solution Release build succeeded with 0 errors and 5 NU1900 warnings. Gym Web 34/34 and SuperAdmin 19/19 passed. The focused VSTest matched one assembly but returned no result before interruption at about 22 seconds; the corrected test has **not** been xUnit verified. The owner’s failure is not represented as a current-source test failure, and the prior pass count is not applied to the corrected source.

Remaining source work: multi-branch date defaults still use one timezone anchor, so distinct branch-local calendar windows are not supported; access-decision/staff metrics remain unavailable where trustworthy persisted source data is absent. PostgreSQL/RLS/worker execution and actual PDF output inspection remain deferred. The isolated qualification steps and current status are in `docs/development/DATABASE_SETUP.md` and `docs/roadmap/PHASE_12_REQUIREMENTS.md`.

Regression-fix checkpoint: `41912b9c3a241c7980e8cfd80c86ac9af0d2e68f` (`Correct visit utilization period fixture`).

## Prompt 68 current-source closeout and verification

Branch-local date windows are now computed independently in every authorized branch timezone, with tenant fallback. Default and named presets resolve using each branch's local date, and branch comparison reports include the branch timezone and date window. Explicit custom dates remain the same calendar dates for every selected branch. Member, recorded attendance and journal aggregates are scoped to the appropriate per-branch window and comparison. Scheduled execution stores its branch-window snapshot for stable retries. A concrete SQL alias defect in the branch member CTE was fixed.

Builder regression cases cover local date rollover, named month ranges on opposite sides of UTC year/month rollover, and common explicit dates. They compile but the current source did not complete an xUnit run: one test DLL matched, no test discovery/results appeared for about 25 seconds, and the run was interrupted (exit 1; zero executed results). Do not use the historical owner run from `7af7cd9` as current evidence. Backend test-project Release build passed with 0 errors and 5 NU1900 vulnerability-index connectivity warnings. Full `Gymvoryn.slnx` Release build failed to resolve `Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494` and reported NuGet service-index connectivity failures. Gym Web 35/35 and SuperAdmin 20/20 passed; both React production builds and app ESLint passed. Shared frontend lint attempt was interrupted without a result.

No approved PostgreSQL environment was used. Branch CTE execution, migrations, forced RLS, account/branch authorization, scheduled worker claims/retries and persisted artifact security remain database-unverified. Source data coverage has no trusted watermark. Access-decision and branch-attributed staff metrics remain explicitly unavailable without trustworthy persisted source data. Device connectivity/physical qualification, backup readiness beyond configured metadata, and attendance observations remain distinct from physical verification.

Prompt 68 explicitly authorized Phase 13 after Phase 12 source closeout. A first Phase 13 theme slice is included in this working batch: ten semantic token palettes, accessible contrast checks, live preview, existing light/dark/system modes and current reduced-motion CSS. The selection is transient and is not an authenticated persistent preference. No tenant/branch branding persistence, animation intensity controls, Windows installer or secure update/rollback mechanism is implemented here.

Checkpoint hashes are appended after each reviewed local commit. No private file was read or staged. No remote push was made.

Prompt 68 source checkpoint: `ad5d5033a4274d0ad815709888a0c1d2205706bf` (`Close branch-local reporting and start theme gallery`).
