# Current task — Phase 12

**Phase:** Advanced reporting and business analytics. Phase 12 remains incomplete; do not start Phase 13.

**Resume source checkpoint:** `38ef1c7` (`Add platform tenant and subscription analytics`). Platform batch 12.15 is locally checkpointed. A previously reported rebuilt backend xUnit run had 303 discovered, 261 passed, 42 PostgreSQL-dependent skipped, 0 failed; on this resumed run VSTest matched the test DLL, then stalled after discovery for 60 seconds without a result. Gym Web: 31/31; SuperAdmin: 19/19. Do not combine historical runs. Latest backend execution is not independently reconfirmed in this sandbox.

## Implemented in the active continuation

- Backend journal account movements split external debit/credit, opening-balance net and internal-transfer net. They are range movements, not account balances.
- A distinct-member 30-day renewal-retention cohort includes only terms with a complete observation period. Rate is unavailable when the denominator is zero. Expiry is not labeled churn.
- Attendance time analytics include tenant-local weekday/hour heat cells; these are recorded observations, not occupancy or logical time-slot utilization.
- The authorized report endpoint offers a genuine ClosedXML XLSX download with typed dates/numbers, aggregate-only worksheets, filters and frozen headings. CSV remains available. PDF is still unavailable.
- Checkpoint 12.10 adds per-recorded payment-method collections, refunds/reversals and net values to finance JSON, accessible Report Center and XLSX. It omits events with no recorded method; it does not infer or fabricate method. Backend test-project and full solution builds succeeded; the new method test body passed when invoked directly from a temporary console (not xUnit). Gym Web passed 31/31 after updating its API fixture; the earlier stale-fixture run was 30/31. SuperAdmin passed 18/18. Both app builds/lint passed. xUnit remains unexecuted because the testhost cannot connect; the temporary harness restore also recorded NU1900 due to unavailable audit metadata.
- Checkpoint `53db68c` adds an authorized multi-branch comparison endpoint with per-metric permission masking, a bounded 100,000-fact limit, home-branch member counts and visit-branch attendance. It resolves direct-member logical slot policies by policy revision at observation time, attributes each observation to at most one matching slot, and exposes explicit unavailable results when package policy resolution or a 5,000-policy history cap prevents complete attribution. Package inheritance remains unavailable. Branch/slot results are still PostgreSQL-unverified.
- The existing attendance weekday/hour heat cells are now included in the report JSON and the XLSX contains an Attendance heatmap and Time-slot usage sheet. Direct invocation passed 3 new slot test bodies plus the updated XLSX test body. These are **not xUnit execution**. Gym Web passed 31/31 with branch comparison UI, both app production builds and lint passed, and the full solution Release build passed 0 warnings/errors.
- Five earlier focused C# test bodies (account movements, retention, package versions, attendance heat cells and XLSX workbook structure/type/formula safety), plus three slot test bodies and the updated XLSX test body, were invoked directly through temporary console harnesses and passed. These are direct method invocations, not xUnit/VSTest execution.
- The owner-reported 295-case `--no-build` assembly is consistent with checkpoint `53db68c`: the local Release test DLL was written after both 12.11 commits and contains `ReportSlotAnalyticsTests` and its overlap/overnight test name. Its checkpoint SHA-256 was `45A812EE7D38DCC666D204EBDF2A4E829061D1312B8F0FABBB6AA6F48FDB1687`. The external run did not report its DLL path/hash, so exact identity is not proven. It predates current package-slot and payment analytics changes.
- Active batch adds exact package/version slot matching against membership state at observation time and period end, and ledger-derived invoice/payment status totals in JSON, Report Center, and XLSX. New cases have direct-harness evidence only.
- Current batch adds historical package invoice performance from stored membership period versions, invoice totals, ledger allocations, credits and balances. It also reports non-renewal within a complete 30-day observation window separately from confirmed churn. The rebuilt backend xUnit suite covers this batch.
- Batch `38ef1c7` adds 12 UTC months of tenant registration growth to platform tenant statistics, and actual SaaS plan-version distribution and cancellation counts to platform billing summary. MRR/ARR use recurring plan prices, normalize annual and monthly terms, exclude one-time fees, and appear for active currencies without invoice rows. A regression covers an active currency with no invoice rows. Web and SuperAdmin suites were rerun after this checkpoint (31/31 and 19/19); both app production builds and lint passed. The full Release build for this source batch was 0 warnings/errors. Backend test execution stalled in the resumed sandbox after discovery; compilation and the prior xUnit run are not new passes.

## Verification environment diagnosis

- `global.json` pins .NET SDK 10.0.405; SDK 11.0.101 is also installed. Runtime 10.0.16 is available. `dotnet` MSBuild reports 18.9.25; active Visual Studio MSBuild is `C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\amd64\MSBuild.exe`, version 18.13.2.60702.
- The pinned `Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494` is installed in `C:\Users\Techno One IT\.nuget\packages`, with `Sdk.props` and `Sdk.targets`. Default `dotnet nuget locals global-packages` instead resolves to `C:\Users\CodexSandboxOffline\.nuget\packages`. Process-only `NUGET_PACKAGES` pointing at the existing cache resolves the SDK; full solution Release build then succeeds with 0 warnings/errors. No package was installed and no project SDK pin was changed.
- NuGet sources are nuget.org and the Visual Studio offline package folder. `curl.exe -I --connect-timeout 5 --max-time 8 https://api.nuget.org/v3/index.json` exited 7 before TLS with “Could not connect to server”; the vulnerability audit is therefore network-blocked and unverified.
- Earlier normal Visual Studio Developer PowerShell runs succeeded on their reported assemblies (12/12 focused and 303/261/42 for a later full rebuild). The resumed sandbox run on this turn matched the backend DLL, then stalled after discovery for 60 seconds with no results. Exact assembly identity for the earlier run is not established here. Do not weaken Defender, firewall or sandbox controls.

## Exact normal user PowerShell verification

To repeat the current backend verification from the repository in normal Visual Studio 2026 Developer PowerShell with ordinary user permissions. These variables are process-local:

```powershell
$env:NUGET_PACKAGES = 'C:\Users\Techno One IT\.nuget\packages'
$env:VSTEST_CONNECTION_TIMEOUT = '30'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore --blame-hang-timeout 60s --diag "$env:TEMP\Gymvoryn-phase12-current-test.diag.log"
$testExit = $LASTEXITCODE
Remove-Item Env:VSTEST_CONNECTION_TIMEOUT
dotnet list .\Gymvoryn.Tests\Gymvoryn.Tests.csproj package --vulnerable --include-transitive
$auditExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES
"Test exit: $testExit; NuGet advisory scan exit: $auditExit"
```

If the normal-runner execution fails, retain its diagnostic log. Do not edit firewall or execution policies.

## Next implementation priorities

Source checkpoint `ff2690a` adds a 30-day exposure builder using actual future invoice due dates and stored membership package prices, excludes ambiguous active terms and labels renewal exposure as an assumption. Batch 12.15 adds tenant and SaaS platform trends. Continue with persisted saved/scheduled reports and broader device/license/sync/backup analytics. Genuine PDF remains blocked pending a commercially suitable, security-reviewed library and local Unicode font path. Branch, tenant-growth and billing queries still need real PostgreSQL/RLS verification.

PostgreSQL remains deferred. Do not retry provisioning. `38ef1c7` is the latest source checkpoint. Next independent work is persisted saved/scheduled reports, broader device/license/sync/backup analytics, and revisiting PDF only with an acceptable library and font. Stage only reviewed paths; preserve unrelated launch/Phase 10F edits and all private untracked files. Never read private login files or push.

## Phase 12 Prompt 59 continuation

- Current source base before this increment: `9d8364e`. The saved report and schedule configuration source is uncommitted until an explicit reviewed local checkpoint is made.
- Implemented source: account-owned saved report preferences with create/list/edit/delete/run-preflight; tenant-timezone date range resolution; daily, weekly, monthly schedule configuration validation; durable schema declarations with forced RLS; deterministic next occurrence planning and bounded retry metadata. Saved report parameter payloads are currently restricted to an empty object, comparison is stored but not calculated, and run supports only one branch.
- Not implemented: automatic schedule worker, due-job claim/idempotency, retries, restart recovery, generated run persistence/retrieval, schedule UI, recipient delivery, PDF renderer, or expanded SuperAdmin device/license/sync/backup aggregates.
- PDF review: exact `PDFsharp 6.2.4` package listing and source tag identify MIT/net10 support. NuGet access is blocked; its minimum Pkcs 8.0.1 dependency has published security advisories, so no dependency was added pending a patched compatible graph and full transitive audit. Noto Latin-Greek-Cyrillic does not establish Urdu script coverage/shaping. No PDF generated.
- Current verification source: `Gymvoryn.slnx -c Release --no-restore` passed with 0 warnings/errors. Gym Web 32/32 and SuperAdmin 19/19 passed; both production builds and ESLint passed. Bounded backend VSTest matched the test DLL but failed connecting the data collector after 10 seconds; 0 test cases executed (exit 1). This turn has no new backend xUnit pass count.
- PostgreSQL migration/RLS, actual saved report API authorization, actual scheduled execution, PDF, external notification, authenticated browser, NuGet advisory scan and inherited release qualification remain unverified/deferred.
- Preserve unrelated dirty `Gymvoryn.slnLaunch` and `docs/PHASE_10F_COMPLETION_REPORT.md`, plus private untracked files (unread). Do not push. Continue Phase 12 only; Phase 13 remains unstarted.

## Latest checkpoint after Prompt 59 source work

Current source checkpoint: `014adcb` (`Add saved report preferences and schedule configuration`) on `main`.

The prior sentence describing these files as uncommitted is superseded: `014adcb` committed the saved-preference/schedule-configuration API, cloud migration, tests and Gym Web controls. Working changes remaining are documentation plus the pre-existing unrelated `Gymvoryn.slnLaunch` and `docs/PHASE_10F_COMPLETION_REPORT.md` edits. Private untracked handover/login files remain unread and untouched.

Verification on this source:
- Full solution Release build: 0 warnings, 0 errors.
- Gym Web: 32/32 passed; production build and ESLint passed.
- SuperAdmin: 19/19 passed; production build and ESLint passed.
- Backend xUnit attempt: testhost/data collector connection timeout after 10 seconds, exit 1, 0 test cases executed. No new backend test pass is claimed.

Saved report preferences persist report settings only and are reauthorized on account/branch/report access. Saved comparison and non-empty parameters are not implemented. Schedule configuration calculates next occurrences but no background execution worker, retry/restart workflow, generated artifact history or schedule UI is implemented. PDF is unavailable pending secure package acquisition and font qualification. PostgreSQL/RLS and all prior blockers remain open.

## Prompt 60 continuation

The owner reported 308 backend tests discovered, 265 passed, 1 failed, 42 skipped at HEAD `33940cb`. The failed `PersistenceTests.ModelsAndSecurityScriptsAreConsistent(false)` asserted 14 cloud migrations but found 15. Inspection confirms the added saved-report migration is legitimate, ordered after cloud access settings, and cloud-only. Local migration count remains 11. Migration 15 adds 3 RLS tables/policies, so expected cloud security-script counts are now 32. The existing EF model snapshot need not include these raw SQL-managed tables because the EF model is unchanged.

The migration and test now address the failure plus related checks: removed cascade and DELETE grants, added restrictive ownership FKs for schedule/report/account run rows, added soft deletion and partial unique indexes, pinned the cloud inventory/order, and check 23 local / 32 cloud forced RLS and tenant policies. Full Release build passed after source changes, 0 warnings/errors. VSTest in this sandbox still fails data-collector connection after 10 seconds and executes 0 cases. Exact fresh external test command follows.

Owner also reports normal PowerShell NuGet HTTP 200. Sandbox isolated restore remains socket-10013-blocked. Official metadata supports PDFsharp 6.2.4 MIT/net10 with Pkcs and Logging dependencies. Temporary review currently pins Pkcs 10.0.16, Logging.Abstractions 10.0.16 and DI.Abstractions 10.0.16. Restore, transitive audit and package provenance/hash review remain pending normal PowerShell. No project dependency was added.

## External Developer PowerShell commands for the corrected regression

Run from the repository in normal Visual Studio 2026 Developer PowerShell. This rebuilds the test assembly and executes the full backend suite, retaining PostgreSQL tests as skips if no approved isolated database is configured:

```powershell
$env:NUGET_PACKAGES = 'C:\Users\Techno One IT\.nuget\packages'
$env:VSTEST_CONNECTION_TIMEOUT = '60'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore --blame-hang-timeout 60s --diag "$env:TEMP\Gymvoryn-prompt60-migration-fix.diag.log"
$testExit = $LASTEXITCODE
"Backend test exit: $testExit"
```

Do not use `--no-build` for this rerun. Report actual discovered/passed/failed/skipped counts and retain the diag log if it fails.

## Isolated PDFsharp dependency and advisory review

This creates a temporary project and isolated package cache. It does not edit the Gymvoryn solution. Run only in normal PowerShell where NuGet is reachable:

```powershell
$reviewRoot = Join-Path $env:TEMP ("Gymvoryn-PdfReview-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $reviewRoot | Out-Null
$project = Join-Path $reviewRoot 'PdfReview.csproj'
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
  <ItemGroup>
    <PackageReference Include="PDFsharp" Version="6.2.4" />
    <PackageReference Include="System.Security.Cryptography.Pkcs" Version="10.0.16" />
    <PackageReference Include="Microsoft.Extensions.Logging.Abstractions" Version="10.0.16" />
    <PackageReference Include="Microsoft.Extensions.DependencyInjection.Abstractions" Version="10.0.16" />
  </ItemGroup>
</Project>
"@ | Set-Content -LiteralPath $project
$env:NUGET_PACKAGES = Join-Path $reviewRoot 'packages'
dotnet restore $project
if ($LASTEXITCODE -ne 0) { throw "Temporary NuGet restore failed: $LASTEXITCODE" }
dotnet list $project package --include-transitive
dotnet list $project package --vulnerable --include-transitive
Get-ChildItem (Join-Path $reviewRoot 'packages') -Recurse -Filter '*.nupkg' | Get-FileHash -Algorithm SHA512
dotnet nuget verify (Get-ChildItem (Join-Path $reviewRoot 'packages') -Recurse -Filter 'pdfsharp.6.2.4.nupkg' | Select-Object -First 1 -ExpandProperty FullName) --all
```

Capture restore, resolved package graph, vulnerability output, hash and signature-verification result. A failed signature check must be reported as such; do not bypass it. Do not move these package references into the product project until review is complete.

## Current verification source

Current source checkpoint: `ec21e1c` on `main`. Owner's external 308/265/1/42 suite predates this correction and is evidence only for `33940cb`; failure was the legitimate CloudSavedReports migration count. The corrected migration and test compile in a full solution Release build (0 warnings/errors). The sandbox focused VSTest again failed before case execution (0 cases). Owner must run fresh `dotnet test` in normal Visual Studio Developer PowerShell; the command is in this file. Preserve all 42 PostgreSQL-dependent skips.

Normal PowerShell NuGet connectivity is now owner-verified at HTTP 200. Sandbox restore remains restricted by socket 10013. Isolated package review commands follow.

# Prompt 60 update — PDF source increment

- Resume source was 7e8bb6d. Owner reports a rebuilt full backend run on the migration-corrected source: 308 discovered, 266 passed, 0 failed, 42 PostgreSQL skips. This run predates the PDF changes. Gym Web 32/32, SuperAdmin 19/19, and prior full Release build 0 warnings/errors are owner-reported baseline evidence, not rerun here.
- Owner reports PDFsharp 6.2.4 MIT, NuGet repository signature verified by NuGet.org, SHA512 2B5FEA680C984317F8839ECE1804B6D51C436E2E67017E13AD68EDF110707530B6340C0EF2F3C57860B4B1F7352EF42C162B5EA425C5B3A08685A9C0D4D45F0E, and no vulnerable packages reported by current advisory sources. The retained review folder was not deleted. Package restore used that local cache. The app pins PDFsharp 6.2.4 and Pkcs 10.0.16; framework-provided logging/DI references were not duplicated after NU1510.
- Added a real PDF response to the authorized /api/v1/gym/reports export path. It uses the already-scoped response, gym/branch/date/filter/currency metadata and management financial summary, paginates daily rows with repeated headings and page numbering, and caps input at 366 rows/16 pages/8 MiB. Current Windows implementation resolves Arial locally; no font assets are redistributed. Urdu shaping is unqualified. PDF tests did not execute in this sandbox.
- Added cloud-only migration 20270107010002_CloudSavedReportPdfFormat to permit PDF in saved-report and run format checks. Local migration chain and forced-RLS policy counts are unchanged. No PostgreSQL execution.
- Focused xUnit attempt built successfully, then VSTest data-collector connection timed out after 60 seconds (exit 1, 0 cases). This is separate from the external owner run. Run this exact command in normal VS Developer PowerShell against the current built test assembly: dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~WritesReadableMultipagePdfWithRepeatedHeadingsAndPageNumbers|FullyQualifiedName~RejectsPdfInputOverRowAndCancellationLimits|FullyQualifiedName~ModelsAndSecurityScriptsAreConsistent' --blame-hang-timeout 60s --diag "$env:TEMP\Gymvoryn-prompt60-pdf-focused.diag.log". Set NUGET_PACKAGES to C:\Users\Techno One IT\.nuget\packages and VSTEST_CONNECTION_TIMEOUT to 60 first.
- Next: run the focused command normally and inspect actual PDF structure; then implement persisted schedule worker and protected report-history artifact path. Schedule configuration exists, but no execution worker/history/download exists. Do not claim DB verification, Urdu shaping, or frontend PDF/schedule completion.
- Follow-up signature checks on all four exact reviewed .nupkg files returned NuGet verify exit 0 (author/repository signatures where present). This sandbox emitted NU3018/NU3028 revocation-status-unknown warnings because revocation endpoints could not be reached; signature revocation is therefore not qualified here. The product graph listing resolved PDFsharp 6.2.4 and Pkcs 10.0.16; full product advisory lookup also hit sandbox socket 10013.
## PDF UI continuation after checkpoint fef6d48

- Gym Web Business Reports now exposes Export PDF and permits selecting/saving the PDF format; PDF saved-report execution requests the authorized blob endpoint. A filename sanitizer is applied for saved output downloads. Backend format acceptance and the cloud migration are in the prior checkpoint.
- Verification after this UI change: Gym Web 32/32, SuperAdmin 19/19, both production React builds succeeded, both app ESLint checks passed. No frontend PostgreSQL/authenticated-browser workflow was run. Backend xUnit remains 0 executed in this sandbox due the prior data-collector timeout.
- Backend checkpoint fef6d48: PDF exporter, endpoint integration, cloud format migration and source tests. Full solution Release build passed 0 warnings/errors before this frontend follow-up.
- Continue with scheduled worker/history, migration/database qualification, broader PDF report sections and remaining analytics. Keep product-wide dependency advisory and revocation checks open.
Local UI checkpoint 88389a8 (Add PDF downloads to business reports) follows backend checkpoint fef6d48. Gym Web 32/32, SuperAdmin 19/19, both production builds and both app ESLint checks passed. This is not backend PDF xUnit verification.
## Prompt 61 continuation — PDF summary and schedule management (source checkpoint pending)

- Added first-page PDF sections for membership states, expiry/retention, attendance observation provenance, logical slot observation count, and current/past-due receivable summaries. Values come only from the already authorization-filtered report object. Existing daily table remains bounded to 366 input rows, 16 pages, 8 MiB, with repeated table headings and page numbers.
- Generated synthetic sample `GymvorynPrompt61FinalSyntheticReport.pdf` in the OS temp directory (not in the repository/private backups). A temporary .NET harness invoked the internal exporter; PDFsharp reopened the file: 3 pages, 87,899 bytes, `%PDF-` signature, title `Gym Café Business Report`, and an embedded `/FontFile2` resource. This was a direct harness/parser check, not xUnit. Foxit reader UI did not complete opening because the computer-use continuation expired; visual layout in a desktop reader remains unverified. Urdu shaping remains unverified. Font continues to resolve local Windows Arial; no Arial files are redistributed and no production font resolver change was made.
- Saved report schedule configuration now has account/tenant/authorized-branch scoped soft-delete with version concurrency and audit event. Gym Web adds daily/weekly/monthly schedule editor, local time/timezone, weekday/month day, enable/disable/delete actions, planned-next display, and explicit unavailable state for background execution/history. External delivery remains disabled.
- Actual hosted execution, atomic job claim, retries/restart recovery, protected persisted output, integrity/expiry/retention, history and download API remain **Unavailable**. Schedule editor must not be interpreted as execution. SuperAdmin operational installation/device/license/sync/backup analytics were not expanded by this source batch.
- Verification for this source: full `Gymvoryn.slnx` Release build succeeded with 0 warnings/errors when process-local `NUGET_PACKAGES=C:\Users\Techno One IT\.nuget\packages` was set. Gym Web tests 33/33 passed and lint passed; Gym Web production build passed. SuperAdmin tests 19/19, lint and production build passed. Focused backend VSTest matched the rebuilt DLL but failed before execution: VSTest started the blame data collector and did not connect to loopback within 90 seconds; exit 1, 0 test cases executed. No backend xUnit count is claimed for this source revision. PostgreSQL tests remain deferred.
- NuGet isolated owner review reported PDFsharp 6.2.4 package signature and dependency audit success at the time. The sandbox could not establish certificate revocation status (NU3018/NU3028) or run the full product advisory audit (socket 10013). Preserve those release blockers.
- Resume next with real scheduled execution design: extract the report generation and permission/entitlement revalidation into a reusable application service; add an atomic due-job claim and leased run lifecycle under cloud RLS; encrypt artifacts with a durable key ring; add authorized history/download and bounded retention; then run fresh xUnit externally and approved PostgreSQL tests. Do not set run state to completed until actual output is produced and stored.

### Prompt 61 follow-up after checkpoint cda7ce2

- Added membership-state, expiry/retention, observation-provenance, logical-slot and receivable-aging details to the first PDF page. Extended the synthetic multipage PDF regression fixture to supply these fields; the current test assembly compiles, but VSTest did not execute it.
- Latest full solution Release rebuild: **5 NU1900 NuGet vulnerability-service connectivity warnings, 0 errors**. An earlier build for checkpoint cda7ce2 was 0 warnings/0 errors. Do not hide the audit warning. Gym Web remains 33/33, SuperAdmin 19/19; both application builds and ESLint checks passed.
- Current backend focused test attempt matched one assembly, then the VSTest blame data collector loopback connection timed out after 90 seconds (exit 1, zero tests executed). This is not an application test failure or pass. Fresh backend xUnit execution is required in normal Visual Studio Developer PowerShell.
- The PDF synthetic sample structural check is a direct harness result only. Desktop reader viewing remains unverified. The hosted report scheduler and protected report history/download are still unavailable.
Current reviewed code/test checkpoint: `e988312` (follows `cda7ce2`). Working tree changes shown at session handoff are only preserved unrelated `Gymvoryn.slnLaunch`, `docs/PHASE_10F_COMPLETION_REPORT.md`, and private untracked files. Resume Phase 12 with scheduler worker/history and SuperAdmin operational analytics; do not start Phase 13.
## Prompt 62 continuation — scheduled report worker (2026-12-31)

**Source work is present in the working tree after `b1b50a4`; it is not yet a commit.** The cloud host now registers `ScheduledReportWorker`. It discovers tenant IDs through the existing platform connection, then claims and processes each job through tenant-scoped `IdentityStore.Run` and the existing forced-RLS `gym_cloud` role. The claim transaction selects due schedules with `FOR UPDATE SKIP LOCKED`, creates a unique run keyed by (tenant, schedule, due_at), and advances the schedule atomically. Missed occurrences are coalesced into one catch-up run. Runs use a five-minute lease, two-minute execution deadline, retry backoff capped at 60 minutes, and configured attempts capped at five. Expired leases transition to retry; expired/disabled/revised schedules are not retried.

Execution rechecks active tenant, account state/lock, current role/custom grants, branch grants, report view/export permission, reports feature policy and commercial entitlement. Finance fields are generated only for accounts with `finance.reports`. CSV/XLSX/PDF bytes are generated through existing report builders with source caps, protected using ASP.NET Data Protection, SHA-256 hashed, and atomically stored in the tenant database row with a 30-day expiry. History is owner/branch paginated; financial rows are masked without finance permission; downloads recheck owner, branch, report/export and finance permissions, expiry, protected payload and integrity. No public URL or filesystem path is returned. Gym Web shows persisted schedule status, run history and authorized download actions. External delivery remains unavailable.

Cloud migration `20270107010003_CloudScheduledReportExecution` adds execution leases, retry state, artifact metadata/protected bytes and parameter snapshot. `PersistenceTests` now checks the 17-migration cloud inventory and report-run grants. Migration/RLS tests have not run against PostgreSQL. A pure retry policy regression was added but xUnit did not execute it in this sandbox.

Verification on this source: Infrastructure and test project compilation passed. Full solution Release build passed with 0 errors and 5 NU1900 warnings because vulnerability metadata at api.nuget.org could not be loaded in the sandbox. Gym Web Vitest 33/33; Web production build and ESLint passed. SuperAdmin Vitest 19/19; production build and ESLint passed. Backend focused VSTest matched `Gymvoryn.Tests.dll` but executed 0 cases: diagnostic shows data collector process 10740 listening on 127.0.0.1:49433 and VSTest waiting for the collector’s 90-second connection; the owned run was interrupted. Do not count it as passed. Fresh external Developer PowerShell command is in this section below.

Known gaps: the worker currently uses the shared `gym_cloud` role rather than a separately provisioned least-privilege worker role. Data Protection key-ring persistence/shared-host configuration is not established here. Generated XLSX/PDF generation is synchronous after bounded source reads, so cancellation during rendering is not guaranteed. Real cloud operation, PostgreSQL migration/RLS/locking, concurrent workers, lease recovery, persistence, download authorization and artifact retention remain unverified. PDF desktop-reader crash evidence is unresolved: prior harness evidence identified a `TypeLoadException` from a bad reflection target; a later direct harness reopened a synthetic PDF, but no matching Windows Application log entry was found and the owner's `PdfCheck.exe` exception cannot be conclusively tied to that harness.

Focused external test command (normal Visual Studio Developer PowerShell, from repository root):

```powershell
$env:NUGET_PACKAGES = 'C:\Users\Techno One IT\.nuget\packages'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~SavedReportPreferenceTests --diag "$env:TEMP\Gymvoryn-prompt62-focused-external.diag.log"
$testExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES
"Focused xUnit exit: $testExit"
```

### Exact continuation

Next: in normal Developer PowerShell execute the focused test command above, then inspect the rebuilt assembly/test output. If it passes, record exact discovered/executed/passed/skipped results and make the reviewed local checkpoint. Next independently implement SuperAdmin utilization/license/sync/backup aggregates only where platform data exists. Then run the full backend/frontend/security checks and update blockers. No PostgreSQL provisioning; Phase 13 remains unopened.

Checkpoint correction: `fbd5c9c` is now committed on main. The preceding Prompt 62 wording saying source was uncommitted is superseded. Exact continuation is external focused xUnit run, then remaining SuperAdmin operational aggregates and Phase 12 verification. Existing launch, Phase 10F, and private files remain untouched/outside the commit.

Final review after `fbd5c9c`: report run history no longer performs an unbounded total count. It fetches at most 51 rows for 50-item pagination and adds a tenant/report/account/time index. Updated Web mock and migration inventory assertion. Verified test-project compilation and Gym Web 33/33 plus production build and lint. This query hardening is a separate source increment and still needs xUnit/PostgreSQL execution.

Latest source checkpoint `39d4c16` (`Bound scheduled report history queries`). At that revision: full solution Release build succeeded (0 errors, 5 NU1900 vulnerability-index warnings); test project compiled; Gym Web 33/33 with production build/lint passed; SuperAdmin 19/19 with production build/lint passed. Backend focused VSTest was attempted earlier on the worker source and stalled before test cases. Rerun xUnit externally against the latest assembly; do not treat the previous build as test verification.

## Prompt 63 continuation — worker identity and key-ring hardening

Owner-reported verification at parent HEAD `cb60600` (fresh rebuild, normal Visual Studio 2026 Developer PowerShell): backend 311 discovered, 269 passed, 0 failed, 42 PostgreSQL-dependent skipped; build 21.2 seconds with five NU1900 advisory-connectivity warnings. Previously verified Gym Web 33/33 and SuperAdmin 19/19 are separate frontend runs. The combined 321-pass figure is not treated as a single run. These results predate the source changes below.

Source changes after `cb60600`:

- The cloud worker now uses a separate `ReportWorkerDatabase` connection and requires the PostgreSQL identity `gym_report_worker`; tenant work refuses the normal `gym_cloud` identity. Cloud API registration only starts the report worker when the dedicated role connection and a durable protected Data Protection key ring are configured. Schedule responses report unavailable with a safe reason otherwise.
- Added cloud migration `20270107010004_CloudReportWorkerRole`. It requires operators to provision a non-inheriting login role with no role memberships, superuser, bypass-RLS, create-role, create-database or owned public tables. It extends existing tenant RLS policies and grants only required report/source columns and tables; no role creation or permission changes were run here. Migration count is now local 11 / cloud 18; forced RLS count remains 23 / 32.
- Durable Data Protection setup requires an existing fully qualified, non-reparse key-ring directory and an active CurrentUser certificate pinned by SHA-256. It supports an explicit application name, shared-ring declaration and previous protector pins for planned rotation. Missing configuration disables the hosted report worker. Windows ACLs are not changed. Shared-host and certificate-rotation recovery remain unqualified.
- Account/branch/report entitlement and permissions are checked at execution and checked again before artifact publication. The account and custom-role rows are locked for the final check. Report artifacts remain protected, hash-checked, expiry-bounded and reauthorized on download.
- Added test source rejecting use of `gym_cloud` as the worker identity, plus migration inventory/least-privilege assertions. Test project and full solution Release build compile successfully. A bounded focused xUnit run matched one test assembly but VSTest data-collector loopback connection timed out after 15 seconds; exit 1, zero tests executed. No xUnit pass is claimed for this source. Full solution build: 0 errors, 5 NU1900 warnings due vulnerability service access. `git diff --check` passed; Git reported only CRLF normalization notices.

Remaining continuation: provision and execute the cloud migration only in an approved isolated PostgreSQL environment; verify grants/RLS, atomic claims, concurrent workers, lease recovery, permission revocation and artifact retrieval there. Execute the newly rebuilt xUnit suite in normal Developer PowerShell. The latest owner 311/269/42 run is specifically for parent `cb60600`, not this source. SuperAdmin cross-tenant installation/device/license/sync/backup aggregate analytics remain partial; current per-tenant installation and backup views plus tenant/SaaS aggregate analytics do not constitute the requested complete operational aggregate. PDF visual inspection and `PdfCheck.exe` origin remain unresolved. See `PROGRESS.md` and `RELEASE_BLOCKERS.md` for status.

Exact normal Developer PowerShell command for this source:

```powershell
$env:NUGET_PACKAGES = 'C:\Users\Techno One IT\.nuget\packages'
$env:VSTEST_CONNECTION_TIMEOUT = '60'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore --blame-hang-timeout 90s --diag "$env:TEMP\Gymvoryn-prompt63-reportworker.diag.log"
$testExit = $LASTEXITCODE
"Backend xUnit exit: $testExit"
```

Retain the diagnostic log on failure and report discovered/passed/failed/skipped counts from that run. Do not count this build as a test pass.

### Verification after checkpoint 6154a2b

- Gym Web: 33/33 passed; production build and ESLint passed.
- SuperAdmin: 19/19 passed; production build and ESLint passed.
- Shared `frontend` has no package scripts of its own; its files are consumed from both application builds and covered by their ESLint invocation only where ESLint traverses the app project. A standalone shared-package lint command is unavailable.
- Full .NET Release build is on this source and passed with 0 errors, 5 NU1900 warnings (NuGet vulnerability metadata unavailable). The test project compiles. Focused VSTest had 1 assembly match, then a 15-second data-collector connection timeout and 0 executed tests.
- Git whitespace check passed. The checkpoint is local only; no remote push.

## Prompt 64 continuation — platform operational analytics

**Local implementation checkpoint:** `7351ee8` (`Add platform operational analytics`). The worktree after that checkpoint retains only pre-existing edits to `Gymvoryn.slnLaunch` and `docs/PHASE_10F_COMPLETION_REPORT.md`, plus private untracked handover/login files (not opened or staged).

**Implemented source:** a platform `GET /api/v1/platform/analytics/operations` route, authorization-gated by `tenants.view`, tenantless principal validation, bounded date/status/manufacturer filters, separate tenant and device pagination, no partial totals when aggregate bounds are exceeded, and a SuperAdmin operational dashboard. It reports persisted installation totals/status/quota, persisted device configs and state/evidence, current licenses and expiry windows, current sync checkpoint counts/freshness, and backup policy/report/failure/overdue summaries. Catalog candidates do not count as registered integrations. Physical/synthetic provenance, device connectivity, physical qualification, restore qualification and sync failure history render unavailable when no evidence exists.

**Security follow-up:** the existing worker uses `ReportWorkerDatabase`/`gym_report_worker` for tenant-scoped operations and has execution-time account/permission/branch/entitlement checks. Protected Data Protection keys require a configured durable non-reparse ring and SHA-256-pinned protector cert; missing configuration disables the worker. No ACL or certificate configuration was changed. Artifact expiry cleanup is now batched to at most 100 records with `FOR UPDATE SKIP LOCKED`. These grants, RLS and transaction properties remain PostgreSQL-unverified.

**Other source:** report history now returns server time for expiry-aware UI decisions; schedule editor derives saved values from query data rather than copying server state through an effect; output filenames sanitize control characters without a control-character regex. SuperAdmin test fixture includes operational data and schedule-load regression coverage.

**Verification of current source:** full Release build succeeded, 0 errors and 5 NU1900 advisory metadata warnings, with process-local `NUGET_PACKAGES=C:\Users\Techno One IT\.nuget\packages`. Gym Web 34/34 and SuperAdmin 19/19 passed. Both production builds, both app ESLint checks and shared frontend ESLint passed. Offline npm production-dependency audit: 0 vulnerabilities for each app. Focused VSTest matched one test assembly but failed testhost connection after 10 seconds, exit 1, 0 executed; log `%TEMP%\\Gymvoryn-prompt64-platform-ops-verified-source.diag.log`. No current backend xUnit result is claimed.

**Owner-provided baseline:** backend 311 discovered, 269 passed, 0 failed, 42 PostgreSQL-skipped on parent `cb60600`. This external run does not cover this source. There is no approved isolated PostgreSQL environment in this session; do not provision one or close database/RLS gates.

### Exact external backend verification command

Run from repository root in normal Visual Studio 2026 Developer PowerShell to rebuild and execute current backend xUnit tests; keep the PostgreSQL cases skipped when the approved test database is unavailable:

```powershell
$env:NUGET_PACKAGES = 'C:\Users\Techno One IT\.nuget\packages'
$env:VSTEST_CONNECTION_TIMEOUT = '60'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore --blame-hang-timeout 90s --diag "$env:TEMP\Gymvoryn-prompt64-final.diag.log"
$testExit = $LASTEXITCODE
"Backend xUnit exit: $testExit"
```

Record actual discovery/pass/fail/skip counts. Do not count the build or interrupted sandbox attempt as xUnit.

## Latest checkpoint after Prompt 64

The latest source checkpoint is `5155d1a` (`Add accessible platform trend charts`), following analytics checkpoint `7351ee8`. The aggregate now renders compact local bar charts plus exact-value accessible tables; no chart dependency was added. Latest frontend verification after that change: Gym Web 34/34, SuperAdmin 19/19, both production builds and all three ESLint scopes pass. The local visualization keeps the shared Workspace JS chunk near 213 KB; no Vite chunk-size warning appeared. A full solution Release build after this UI checkpoint passed with 5 NU1900 advisory-source warnings / 0 errors. Backend xUnit and PostgreSQL remain as above. Trend comparisons between equivalent prior periods are still not implemented; selected-period monthly events are shown only.

## Prompt 65 — equal-period comparisons (current continuation)

**Source base:** `559c6cf443bb3d8c33a3a524777cb5e8bf966c63`. This section supersedes earlier “next work” notes above where they describe platform analytics or comparisons as not implemented.

- Added `ReportComparisonBuilder` in `Gymvoryn.Application/Reporting/BusinessAnalytics.cs`: previous equal-length period, same dates shifted one month or one year, calendar length differences with daily-average normalization, absolute and percentage changes, and null percentage when the prior metric is zero. Previous period outside supported calendar or no authorized metric returns an explicit unavailable state.
- `/api/v1/gym/reports` accepts a validated comparison mode. Its bounded date window is widened only to include the selected prior period, then current and previous aggregates are computed over respective inclusive dates. Metrics are individually permission-gated: new registrations, active memberships/assignments/renewals, recorded eligible attendance observations/unique observed members, financial collections/cash/invoiced charges/income/expenses/management result, and historical package outstanding-balance snapshots. Entry observations and unique observed members are not physical occupancy.
- Report Center selects and displays comparisons. Saved manual report execution carries its saved mode into the authorized export URL. CSV and XLSX include comparison sections; PDF includes a compact summary. Scheduled report runs snapshot comparison mode in existing protected run `parameters` JSON and retry from that snapshot; scheduled CSV/XLSX emit available member, attendance and financial comparisons. Execution remains database-unverified.
- Same-day windows use tenant timezone; branch-specific timezone is unavailable to this endpoint. Calendar shifts with unequal period lengths retain actual totals; total percentage change is withheld and daily-average percentage is reported. There is no separate historical coverage watermark, so source completeness cannot be independently attested. Saved parameters remain restricted to an empty object. Scheduled PDF remains unavailable because the existing run schema permits CSV/XLSX only.
- Added xUnit source tests for equal-length periods, leap/month mismatch, percentage changes and zero baselines. Test project and solution compile. A focused sandbox VSTest attempt on an intermediate comparison assembly matched one file but failed collector connection after 10 seconds: **0 tests executed**. Final source was compiled afterward; final-checkpoint xUnit was not rerun. New backend tests are not counted as passed.
- Gym Web 34/34; SuperAdmin 19/19. Both production builds and app ESLint passed. Full Release build: 0 errors, 5 NU1900 advisory-connectivity warnings. No PostgreSQL tests were run.

Owner-reported backend runs are separate historical evidence: `cb60600` = 311 discovered / 269 passed / 0 failed / 42 PostgreSQL skipped; `64d54fe` = 312 / 270 / 0 / 42, with five NU1900 warnings. Neither verifies `559c6cf` or comparison changes.

Exact current-source external test command (normal Visual Studio 2026 Developer PowerShell, repository root):

```powershell
$env:NUGET_PACKAGES = 'C:\Users\Techno One IT\.nuget\packages'
$env:VSTEST_CONNECTION_TIMEOUT = '30'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~BusinessAnalyticsTests --blame-hang-timeout 60s --diag "$env:TEMP\Gymvoryn-prompt65-comparisons.diag.log"
$testExit = $LASTEXITCODE
Remove-Item Env:VSTEST_CONNECTION_TIMEOUT
Remove-Item Env:NUGET_PACKAGES
"Backend xUnit exit: $testExit"
```

`pg_ctl.exe`, `initdb.exe` and `postgres.exe` were not found on the execution PATH and no approved isolated PostgreSQL endpoint was supplied. Do not provision a service. Use the approved disposable loopback pair and seven `GYM_TEST_*` variables in `docs/development/DATABASE_SETUP.md`; add `GYM_TEST_CLOUD_REPORT_WORKER` for the narrowly provisioned worker login before qualifying grants/RLS. Every database, worker, artifact and migration gate remains open. Phase 13 is unopened.

### Prompt 65 checkpoint

Comparison source checkpoint: `0dae1b8f79bf016e2c06f7d91c99ed1aa8283693` (`Add period comparisons to business reports`). Full Release solution build passed with 0 errors/5 NU1900; Gym Web 34/34 and SuperAdmin 19/19; both production builds, both application ESLint checks and shared frontend lint passed. An intermediate-source backend xUnit attempt executed 0 because the testhost/data-collector handshake timed out. Final-source xUnit was not rerun after the final code changes. No PostgreSQL evidence. The separate owner runs at `cb60600` and `64d54fe` remain historical only.

Final-source focused xUnit attempt: against the Release test assembly built from the source checkpoint `0dae1b8f79bf016e2c06f7d91c99ed1aa8283693` (before the documentation-only checkpoint), one DLL matched; VSTest failed to connect to its data collector after 10 seconds, exit 1, 0 cases executed. Diagnostic file: `%TEMP%\Gymvoryn-prompt65-final-source.diag.log`. This is not a test failure/pass; final-source xUnit remains unverified. External normal Developer PowerShell command above is the handoff.
