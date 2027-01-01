# Current task - Phase 13 appearance, UX, installer and update workstreams

**Resume checkpoint:** `c11678605b5af151cce1c63ab817208577d42a4e` (`c116786`), branch main. Phase 13 remains active. Prompt 70 appearance page, search debounce, and signed update staging source are committed here; see the Prompt 70 section below for verification and gates. Preserve unrelated and private files as stated below.

## Implemented in this source batch

- Saved report preferences retain account and tenant ownership, up to 32 distinct authorized branches, date-range mode and bounds, comparison mode, currency, output format, optimistic version, and a bounded canonical JSON parameter object. Only `{}` is supported for the extension object because the current report generator has no additional parameter contract; unsupported keys are rejected. Manual saved execution preserves every authorized branch.
- Branches can have an optional validated IANA/system timezone with tenant timezone fallback. Cloud and local migrations, owner branch update API, and report date defaults use this field. For a multi-branch report, the first normalized branch remains the date-default timezone anchor.
- Manual and scheduled branch comparisons can produce CSV, typed XLSX, or PDF through the existing permission-gated report path. Schedules snapshot every authorized branch and saved-report version, revalidate schedule/account/permissions/entitlement before and after generation, and reject changed or revoked scope before publication. Merged artifacts are size bounded.
- Visit-limit utilization reports configured daily/weekly/monthly capacity against deduplicated qualifying recorded attendance observations. Device analytics report persisted registration/configuration records. Backup health reports configured branch registry state. Access-decision analytics and branch-attributed staff activity return explicit unavailable reasons because their required source data is not persisted.
- PostgreSQL integration fixtures now accept `GYM_TEST_CLOUD_REPORT_WORKER`, require a loopback cloud-test connection as `gym_report_worker`, and include a role/grant/forced-RLS integration test. This fixture has not run against PostgreSQL.
- PDF was already permitted by the preceding report-run schema migration; this batch adds scheduled/merged PDF support through the existing renderer and format rules. No new PDF library or font was introduced.

## Prompt 67 verification and regression correction

Regression correction checkpoint: `41912b9c3a241c7980e8cfd80c86ac9af0d2e68f` (`Correct visit utilization period fixture`). It follows the consolidated source checkpoint `19c2eae50761782400394b693a58e716b68d8061`.

Owner-provided external run against the pre-correction source at `7af7cd9`: 333 discovered, 289 passed, 1 failed, 43 PostgreSQL-dependent skipped, plus 5 NU1900 warnings. The failed assertion was weekly utilization expected 37.5 versus actual 75 in `VisitLimitUtilizationUsesConfiguredCapacityAndDeduplicatesObservations`.

Root cause was the fixture's period scope, not the utilization calculation: Dec 1â€“2, 2026 is one Monday-based week and one calendar month. The fixture had 3 unique operation IDs after the repeated ID was deduplicated. The capacities are 4 daily visits across two days, 4 weekly visits across one week, and 8 monthly visits across one month, giving 75%, 75%, and 37.5%. The old weekly/monthly expectations implied two calendar buckets. The test now uses May 31â€“June 1, 2026 (Sunday/Monday and month boundary) to verify 75%, 37.5%, and 18.75%; a second test verifies 75%, 75%, and 37.5% for the original same-week/month case. Added a source comment clarifying calendar-bucket semantics.

The corrected test source compiles. A focused current-source VSTest run again matched one assembly, stalled without discovery/results for about 22 seconds, was interrupted, and exited 1. No current-source xUnit case is counted. Do not transfer the owner's pre-fix results to the corrected assembly.

## Verification on the Prompt 66 source before the regression correction

- Full solution Release build: succeeded, 0 errors, 5 NU1900 warnings while NuGet vulnerability metadata was unreachable.
- Gym Web: 34/34 passed; production build and ESLint passed.
- SuperAdmin: 19/19 passed; production build passed.
- Shared `frontend` ESLint command passed.
- Offline production dependency audit: 0 reported vulnerabilities in each frontend app; this is not a full online dependency audit.
- `git diff --check`: passed.
- Backend xUnit: no result. One focused VSTest attempt matched the test assembly, stalled without discovery/results for about 35 seconds, was interrupted, and exited 1. It is not counted as a test failure or pass. No direct harness results are counted.
- PostgreSQL integration tests, cloud/local migrations, forced RLS, dedicated worker grants, branch isolation, scheduled execution, report artifact publication/download, and cleanup were not database executed.
- No actual PDF/merged export file was generated and inspected in this batch.

## Remaining source limitations and qualification

- Access-decision and staff activity reports remain unavailable until trustworthy persisted decision events and branch-attributed audit records exist.
- Visit limits use bounded recorded attendance data and are not physical occupancy or proof of physical entry. Device registration records do not establish online, synthetic/physical, or qualified status. Backup health is configured registry status, not real backup/restore qualification.
- Source-history coverage has no persisted watermark. Comparisons operate on available rows and identify coverage as unknown.
- Multi-branch date defaults anchor to the first normalized branch timezone; separate per-branch local calendar windows are not implemented.
- Database-backed authorization, RLS and worker behavior remain unverified. Data Protection key custody/restart and multi-host recovery, PDF visual/Urdu shaping, and performance qualification remain open.

## Exact external backend verification command

Run from normal Visual Studio 2026 Developer PowerShell at the repository root after the current source is built:

```powershell
$env:NUGET_PACKAGES = 'C:\Users\Techno One IT\.nuget\packages'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore --logger 'console;verbosity=normal'
$testExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES
"Backend xUnit exit: $testExit"
```

Retain the actual discovered, executed, passed, failed, and skipped counts. The 42 PostgreSQL-dependent tests are skips only when the test run reports them; never count them as passed.

## Continuation

Review the eventual checkpoint hash and exact staged filenames in Git. Preserve all earlier database, backup, accounting, security, hardware, automatic bidirectional device sync, offline access, Phase 13 appearance, installer, and update release blockers. Do not push.

## Prompt 68 continuation status

- Phase 12 branch-local calendar source is now implemented. Default 30-day and named preset windows resolve independently at each authorized branch's local date; each branch row carries its timezone and current period; comparison inputs are fetched over the branch-wide bounded envelope and aggregated within each branch's own current/previous windows. Explicit custom calendar dates remain common across branches.
- A branch member aggregate SQL alias defect was corrected (`branch_ranges` CTE references now use that alias). This SQL has compiled as source only; it has not run against PostgreSQL.
- Scheduled jobs persist the bounded branch window snapshot in run parameters and reuse it on retry. This supports stable calendar windows across retries; worker/RLS/migration execution remains unqualified.
- Frontend tests: Gym Web 35/35; SuperAdmin 20/20. Both application production builds and their ESLint checks passed. Shared frontend lint was attempted through `npm.cmd exec` and interrupted after no output; this is not a pass.
- Backend test project Release build: 0 errors, 5 NU1900 warnings. A filtered xUnit attempt matched one test assembly but produced no discovered/results after about 25 seconds and was interrupted (exit 1). Counts for this source are unavailable; do not borrow Prompt 67 counts.
- Full solution Release build did not complete: `Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494` could not resolve and NuGet service-index access failed. .NET project compilation including the test project succeeded, but that is not a full solution build.
- Prompt 68 explicitly authorized Phase 13 after source closeout. Phase 13 has begun with the premium theme frontend slice. No durable theme persistence, tenant/branch branding, account preference precedence, appearance settings page, animation configuration, installer or secure updater is yet implemented.

Run current-source tests from normal Developer PowerShell using the exact command above; build the Web/SuperAdmin React applications with `npm.cmd run build` and run `npm.cmd run lint` from each app directory. Keep PostgreSQL/forced-RLS and production/deployment gates open.

Prompt 68 source checkpoint: `ad5d5033a4274d0ad815709888a0c1d2205706bf` (`Close branch-local reporting and start theme gallery`). It includes branch-local current/comparison windows, the corrected CTE alias, stable scheduled retry windows, explicit recorded-observation labels and the initial theme gallery slice. Source verification limits remain as stated above.

## Prompt 69 current-source continuation

Implementation checkpoint: ca79af38be4ffd557e48dbefc4dbca3e062e21a1 (ca79af3). Phase 13 is active by explicit authorization. Current source adds cloud account/tenant/branch appearance preference APIs and migration, independent SuperAdmin appearance, three built-in gym logo marks, account animation modes, cache isolation/reset, shared motion policy, and a signed update manifest validator. No appearance migration was applied to a database.

Verification on the current frontend source: Gym Web 39/39, SuperAdmin 24/24; both production builds and both app ESLint checks passed; shared frontend ESLint passed. Full solution Release build passed with 0 errors and 5 NU1900 advisory-service connectivity warnings. Current backend focused xUnit matched the test assembly but stalled before discovery/results; it was interrupted with exit 1 and 0 tests counted. Diagnostic: %TEMP%\gymvoryn-prompt69-current-source.diag.log.

Current build outputs observed: Gym Web main JavaScript 467.23 kB raw / 154.89 kB gzip; SuperAdmin 467.24 kB / 154.89 kB gzip. Vite build phases reported 1.02 and 1.26 seconds. These are build observations, not startup, runtime-memory, API or database performance measurements.

At the Prompt 69 baseline, appearance was in a compact menu and update support stopped at manifest validation. Prompt 70 adds a dedicated settings page and signed package staging; current gaps and evidence are recorded in the Prompt 70 continuation below. Appearance migration/RLS remains unverified, offline synchronization remains unavailable, and installation/rollback still require a reviewed installer and update deployment contract.

Normal Visual Studio 2026 Developer PowerShell backend verification command:

$env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore --logger 'console;verbosity=normal'
$testExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES
"Backend xUnit exit: $testExit"

## Platform appearance response hardening

Follow-up source checkpoint: `c1a8165b4590d9270b7f7bf9307ab635067d975c` (`Harden platform appearance hydration`). Platform appearance responses intentionally omit gym-only branding fields. Theme hydration now treats branding colors and animation settings as optional and uses safe defaults. The shared appearance regression fixture now models the actual smaller platform response, rather than masking the API boundary with a gym-shaped object. This prevents platform account appearance hydration from throwing and incorrectly falling back to device cache.

Current-source verification for this UI-only follow-up: Gym Web 39/39; SuperAdmin 24/24; shared frontend ESLint passed; both React production builds and both app ESLint checks passed. No backend files changed, so the previously recorded backend VSTest stall (zero cases counted) and full Release build evidence remain as recorded above; this follow-up does not add backend xUnit evidence. `git diff --check` passed. PostgreSQL migration/RLS and browser persistence qualification remain outstanding.

## Prompt 70 continuation

- Added a dedicated `#/appearance` route in both Gym Web and SuperAdmin. It exposes the existing ten-theme preview/apply/reset controls, account animation modes, and permission-gated tenant/branch colors and built-in logo marks. The page labels offline changes device-local only. No supported offline appearance outbox/sync contract was found; do not invent one or weaken local-auth boundaries.
- Added `useDebouncedValue` (220 ms) to member directory and finance member lookup so every keystroke does not create a new API query key. Fake-timer tests cover cancellation of stale search values.
- Added `SignedUpdateStager` source: HTTPS package download; rejects changed final URI, non-200 response, oversized/mismatched body; uses existing RSA-PSS manifest/version/platform/expiry/hash validator; writes bounded bytes to same-directory temporary file then atomically publishes a content-addressed file; rejects reparse paths/target and cleans partial files. A default `HttpClient` factory disables redirects, keeps platform certificate validation, and requires a bounded timeout. It never executes or installs a package. No authenticated feed, host integration, release key, installer or rollback is supplied.
- Installer review found no WiX/Inno Setup/NSIS authoring tool/project or cached package, and no reviewed service/database installation contract. `msiexec.exe` cannot author the required package. No tools or services were installed. Installer source remains blocked pending the owner-controlled tool/deployment contract.
- Current verification: Gym Web 41/41 and SuperAdmin 26/26 passed. Both production builds and app ESLint passed; shared frontend ESLint passed. Full `Gymvoryn.slnx` Release build succeeded with 0 errors and 5 NU1900 NuGet advisory-index connectivity warnings; the update stager and tests compiled. Focused backend xUnit again stalled before discovery/results; **0 cases counted**. Do not treat compilation as test success.
- Measured only frontend build evidence: 3,438 modules per app; Vite build phase 0.749 s Web and 0.830 s SuperAdmin; primary JS 468.10/468.11 kB raw, 155.16 kB gzip. These are build observations, not startup, memory, API or database performance. The 220 ms search debounce is an implemented request-churn mitigation, not a production latency claim.
- Preserve all PostgreSQL/RLS, backup/recovery, accounting, device/vendor, bidirectional device push/readback, standalone/offline access, worker/key custody, installer and update gates. Preserve unrelated and private workspace changes; do not read private login files.

Normal Visual Studio Developer PowerShell command for current backend xUnit verification:

```powershell
$env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore --logger 'console;verbosity=normal'
$testExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES
"Backend xUnit exit: $testExit"
```

Retain the actual discovered/executed/passed/failed/skipped counts and test the exact committed source. No PostgreSQL execution is implied.

Retain actual xUnit discovered/executed/passed/failed/skipped counts. Do not use the sandbox build or historical counts as test evidence. Do not provision PostgreSQL or install services without approval. Preserve unrelated modified files and private untracked files; do not read private login files or push.

## Prompt 71 — Windows junction test and installer authoring checkpoint (`f2f4590`)

- Owner external backend run at `4f4ee51` is pre-fix evidence: 371 discovered, 327 passed, 1 failed, 43 skipped, 5 NU1900 warnings. The failure was the combined HTTPS/reparse test using `Directory.CreateSymbolicLink`, which can require Windows privilege.
- Split the HTTPS assertion from reparse-point coverage. HTTPS rejection asserts the transport is never called. Reparse protection now uses a temporary Windows directory junction created with `mklink /J`; xUnit discovery assigns an explicit skip reason if the OS/account cannot create a junction. A direct junction probe under this ordinary user succeeded, but the current xUnit run did not reach discovery/results.
- Current test-project Release build passed (0 errors, 5 NU1900 advisory-feed warnings). Current full solution Release build passed with `--no-restore` (0 warnings, 0 errors). Focused xUnit again matched the assembly and stalled without results; it was stopped after a bounded wait. Current-source xUnit counts are unavailable, not passes.
- Gym Web: 41/41 passed, production build passed, ESLint passed. SuperAdmin: 26/26 passed, production build passed, ESLint passed. A shared-frontend `npm run lint` command was attempted in `frontend/`, but no `lint` script is defined there; this is not a source lint failure.
- Added WiX Toolset 7.0.1 MSI authoring and reproducible `installer/Build-TestInstaller.ps1` plus source validation. It deploys self-contained Local API/Device Worker, local web files and shortcuts; both service entries are disabled. Local API and Worker now support Windows Service hosting. It does not migrate/configure a customer database, provision TLS, enable services, or delete external customer data.
- No WiX package restore/build, MSI build/open/install, or service install occurred. WiX v7 EULA acceptance and fee determination remain owner-controlled; an approved product license RTF and package source availability are also required. The installer validation script could not execute under the existing PowerShell execution policy; policy/security settings were left unchanged. Its XML and PowerShell AST were parsed as part of source review.
- Signed update remains a staging foundation only: no authenticated update discovery, host service, installer handoff, pre-upgrade backup, health validation or rollback. No production signing keys are available.

Normal Visual Studio Developer PowerShell backend command for this exact source:

```powershell
$env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore --logger 'console;verbosity=normal'
$testExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES -ErrorAction SilentlyContinue
"Backend xUnit exit: $testExit"
```

## Prompt 75 continuation (source checkpoint after `e9c6caa`)

- Added `HttpsUpdateDiscovery` and `SignedUpdatePackageStagerAdapter` to connect the versioned bounded HTTPS feed to the existing signed-manifest/package stager. The feed uses default platform TLS validation, rejects redirects and cross-origin package locations; the adapter revalidates signature, version, platform, size, digest, content-addressed path and reparse ancestors. Added synthetic tests for feed redirect/origin rejection and package stage/tamper revalidation. These tests compile; VSTest remains blocked before discovery/results.
- The process-local cache was explicitly set for the full Release build: `$env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'`. This resolved the JavaScript SDK probe. Full solution Release build then passed with 0 warnings and 0 errors.
- Update application is still not operational: the adapter pair is not registered and no hosted runner exists. The journal now exposes bounded nonterminal-operation enumeration for restart recovery, but the runner is not wired. Concrete backup verification, installer elevation/handoff, Windows service coordination, post-update health, rollback adapters, authenticated feed credentials/trust provisioning and a qualified production signing root are absent. No package was installed or executed.
- Bootstrap remains fail-closed. Shared LocalService identity currently enables the Local API and Device Worker to access the same user-scoped non-exportable CNG installation key. Moving them to separate service identities without redesign/re-enrollment would break signing. Protected DB configuration, TLS certificate/private-key provisioning, restricted migration identity and service health/recovery contracts remain absent. No live machine change was made.
- Bench.exe diagnostics: no matching executable, dump or crash log was found in workspace/TEMP. The bounded Windows Application Error/WER query found five generic `0xe0434352` events, all for `dotnet.exe` or an unrelated `FalconAttendance.Api.exe`; none named Bench.exe. The exception cause remains undetermined.
- The prior direct synthetic attendance benchmark remains 5.110 ms median / 5,118,112 bytes median allocation over 9 samples (24,000 facts, 3 warmups). This is not an xUnit result or a broad runtime benchmark.
- Focused updater VSTest still matched one DLL and produced no test results before bounded interruption (exit 1; 0 cases executed). Test assembly and full solution compile passed. Gym Web 43/43 and SuperAdmin 28/28 passed on unchanged frontend source; both React builds and app lint checks passed in the preceding Prompt 74 run.

The previous 371/327/1/43 owner run must not be applied to this source. Preserve all PostgreSQL/RLS, backup/recovery, accounting, device, offline access, automatic member data push/readback, appearance sync, production installer, signing, update/rollback, and measured performance blockers.

## Prompt 72 continuation — checkpoint `9e5ef2c`

- Fixed the installer script’s MSI `ProductVersion` validation to require exactly three decimal components within Windows Installer limits (major/minor 0–255, build 0–65535). PowerShell AST parse and boundary cases passed for valid maximums, out-of-range fields, malformed input and integer overflow. This did not invoke WiX or change policy.
- Consolidated qualification steps in `docs/operations/PHASE13_QUALIFICATION.md` for backend/PostgreSQL/RLS, frontend and browser workflows, backup restore, installer VM testing, updates, performance and physical devices. External resources and required approval are explicit.
- Actual remaining source gaps: installer database/TLS/migration/service-profile initialization; authenticated update discovery, MSI handoff, service coordination, backup/health/rollback; account-authenticated offline appearance preference sync; runtime performance harness/results. The existing installation sync identifies tenant/installation rather than account, so it cannot safely carry account preferences. Missing product behavior is not marked as an external test pass.
- WiX owner approval remains required before package restore/build: review and accept v7 EULA `wix7`; determine fee coverage/exemption; provide approved product RTF and loopback origin. WiX v7 fee applies to revenue-generating binary use at annual gross revenue of at least US$10,000; verify the current official terms linked in installer/README.md.


## Prompt 73 implementation checkpoint (`c116786`)

- Added a deterministic, non-threshold xUnit microbenchmark for `AttendanceTimeAnalyticsBuilder`: 24,000 synthetic facts, three warmups, nine measured samples, median elapsed time and current-thread allocation output. Correctness assertions run outside each timed region. It covers only the pure in-memory builder, not app startup, APIs, PostgreSQL or browser performance.
- Full Release solution build on this source passed: 0 warnings/errors. Test-project Release build passed: 0 warnings/errors. The focused xUnit benchmark invocation matched the test assembly but stalled before returning a result; no xUnit result or benchmark measurement is available. Run in normal Developer PowerShell: `dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-build --no-restore --filter FullyQualifiedName~AttendanceAnalyticsMicrobenchmarkTests --logger 'console;verbosity=detailed'`.
- Installer and updater work is not complete source behavior. Current WiX package has no protected DB/TLS/service-account bootstrap or authorized migration setup. The update stager has no authenticated discovery, installer execution, pre-upgrade backup check, service coordination, health gate or rollback. Account-aware offline appearance sync also lacks a valid authenticated protocol. Do not relabel these missing features as test-only blockers.
- The owner qualification guide covers available system-level verification. Preserve all prior database/RLS, backup, hardware, accounting, offline authentication, update-signing, and security gates.

## Prompt 74 continuation (working source based on `3d4ffae`)

- Appearance preferences now have a pending client queue keyed by realm, tenant and account. It contains appearance values only. The queue is submitted only after the matching cloud/platform account has authenticated, verifies the server account version, and is cleared only after a version advance is confirmed. Account-switch checks protect the request across token renewal. Local installation sessions never enqueue or replay cloud preferences.
- Update source now includes `UpdateLifecycle`, synthetic workflow tests, and an opt-in local `ProtectedFileUpdateLifecycleStore`. The journal encrypts bounded records with ASP.NET Data Protection, uses same-directory atomic publication and a cross-process exclusive lock, rejects tampering/reparse traversal, and enforces a single-host lease/CAS path. Runtime configuration requires pre-existing local directories and a certificate thumbprint/private key in the current service identity's CurrentUser store. Multi-host requests fail closed. The concrete authenticated feed, installer execution, service coordinator, backup verifier and compatibility provider are not wired into a hosted production updater; this is not an operational updater yet.
- Installer bootstrap source has validation-only default mode and explicit apply flags, staged publication, existing-target rejection, and fake-operator health rollback coverage. Its concrete operator refuses apply because protected DB configuration, TLS provisioning and migration authorization providers are still absent. No service identity, ACL, certificate, database or machine setting was changed. The MSI still uses LocalService; changing identity without redesigning CNG key sharing/enrollment would break the existing user-scoped installation key. Re-enrollment must happen under the final intended identity; private keys must not be copied/exported.
- Current worktree verification: Gym Web 43/43 and SuperAdmin 28/28 passed; both TypeScript production builds and ESLint checks passed. The backend test project Release build passed with 0 warnings/errors. A focused VSTest attempt matched the assembly, produced no discovery/results, and was interrupted after about 25 seconds (exit 1; 0 executed). The full solution Release build is blocked by unavailable `Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494` package resolution and NuGet service-index connectivity; all ordinary .NET projects, including the test assembly, compiled in that attempt.
- PowerShell bootstrap tests were not executed because the current execution policy rejects script execution; no policy override was used. No xUnit count is inferred from the clean build. A separate temporary console harness ran the existing 24,000-fact attendance aggregator workload: median 5.110 ms and 5,118,112 current-thread allocated bytes over 9 samples after 3 warmups. This is direct benchmark evidence, not xUnit, and does not measure API/database/startup/browser performance. Frontend Vite build phases were 1.44s and 1.50s with 3,439 modules per app; these are build observations, not runtime performance measurements.
- PostgreSQL, migrations/RLS, persistent updater restart under a service identity, key custody/rotation, multi-host update coordination, authenticated update discovery, actual installer handoff/rollback, installer bootstrap, WiX/MSI lifecycle, certificate provisioning, production signing, account-preference database/RLS, and runtime performance remain unqualified or unavailable.

Exact current-source backend command for normal Visual Studio Developer PowerShell:

```powershell
$env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-build --no-restore --logger 'console;verbosity=normal'
$testExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES -ErrorAction SilentlyContinue
"Backend xUnit exit: $testExit"
```

## Prompt 76 continuation (source built; xUnit blocked)

- Current source descends from checkpoint `3681e26`; see the Prompt 76 section in the Phase 13 checklist/report for exact changes and gates.
- Focus next on implementing concrete qualified providers for the existing update lifecycle (pre-upgrade backup validation, shared service coordination, authenticated MSI handoff, health checks, safe app-only rollback), plus protected bootstrap inputs. Do not add a second update architecture. Keep all live service/installer/migration actions behind owner approval.
- Current services both run as LocalService and share a non-exportable user-scoped installation CNG key. Do not change service identities until the dedicated shared account/profile is provisioned and installation key is re-enrolled under it through authorized activation. Never copy/export the existing private key.
- The test project now has `<IsTestProject>true</IsTestProject>`. Full Release build passed (0 warnings/errors), but focused VSTest matched the test assembly then stalled before discovery/results (0 executed). Exact normal Developer PowerShell invocation is in the final continuation report. PostgreSQL, MSI, update providers/signing, TLS, protected secrets and deployment qualification remain open.

Exact normal Visual Studio Developer PowerShell verification for current backend source:

```powershell
$env:NUGET_PACKAGES = 'C:\Users\Techno One IT\.nuget\packages'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --logger 'console;verbosity=normal'
$testExit = $LASTEXITCODE
"Backend xUnit exit: $testExit"
```

For the focused tests first, add `--filter 'FullyQualifiedName~UpdateLifecycleTests.HostedWorkerRecoversStagedOperationWhenFeedIsUnavailable|FullyQualifiedName~UpdateLifecycleTests.DisabledHostedWorkerDoesNotDiscoverOrResumeOperations|FullyQualifiedName~ProtectedFileUpdateLifecycleStoreTests.ResumableScanReturnsOldestNonterminalRecordsAndRejectsTampering|FullyQualifiedName~ManagedBenchmarkRunnerTests'`. The checked-in test-project flag makes this an actual xUnit run rather than an MSBuild no-op. Record the actual assembly revision and counts.

## Prompt 77 continuation from `9b78051`

- Owner's separate external baseline: 394 discovered, 343 passed, 8 failed, 43 skipped. Six lifecycle failures were due to system clock versus a fixed future fake-backup timestamp; package-mismatch fixture used the manifest's same hash. Corrected fixtures preserve future-backup rejection and use a truly mismatched package hash.
- Attendance API emitted sparse groups (18 observed hours) because the fixture excluded six hours. Backend now emits stable 24 hours/7 ISO weekdays/168 heat cells including zero values. Reparse-point test uses shared normal-user junction fixture and explicit xUnit skip attribute.
- Windows service mode now requires protected deployment config and DPAPI key ring, separate runtime/setup database roles, a configured local-machine TLS cert reference and loopback HTTPS. Bootstrap preflight checks one shared named-account/gMSA identity. No privileged setup occurs.
- Current full Release build passed (0 warnings, 0 errors); PowerShell AST parse and whitespace check passed. Current focused xUnit attempt stalled after assembly match before discovery/results (0 executed; no result summary). Do not claim zero failures from source compilation.
- Next: run focused and complete backend xUnit in normal Visual Studio 2026 Developer PowerShell using the command below. Confirm all eight owner-reported failures are resolved on the current source. Separately validate installer provisioning/migrations and updater adapters; these remain incomplete and fail closed.

Current-source external PowerShell commands (run from repository root in normal VS 2026 Developer PowerShell):

```powershell
$env:NUGET_PACKAGES = 'C:\Users\Techno One IT\.nuget\packages'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --filter 'FullyQualifiedName~Gymvoryn.Tests.Updates.UpdateLifecycleTests|FullyQualifiedName~Gymvoryn.Tests.Updates.ProtectedFileUpdateLifecycleStoreTests|FullyQualifiedName~Gymvoryn.Tests.Reporting.AttendanceAnalyticsMicrobenchmarkTests|FullyQualifiedName~Gymvoryn.Tests.Reporting.BusinessAnalyticsTests.AggregatesAttendanceByLocalHourAndIsoWeekdayWithoutCountingUniqueMemberTwice|FullyQualifiedName~Gymvoryn.Tests.Reporting.BusinessAnalyticsTests.EmptyAttendanceStillReturnsStableLocalTimeAxesAndNoPeak|FullyQualifiedName~Gymvoryn.Tests.Installer.ProtectedLocalDeploymentConfigurationTests' --logger 'console;verbosity=normal'
$focusedExit = $LASTEXITCODE
"Focused xUnit exit: $focusedExit"
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --logger 'console;verbosity=normal'
$fullExit = $LASTEXITCODE
"Full backend xUnit exit: $fullExit"
```

Capture full discovered/passed/failed/skipped output for this current HEAD. Do not include skipped cases as passes.

### Prompt 77 current-source closeout addendum

- Owner's source-baseline xUnit run at `9b78051` remains **394 discovered, 343 passed, 8 failed, 43 skipped**. It is not a result for this worktree.
- Fixes in the current worktree address all eight reported failures: six updater lifecycle fixture failures (fixed clock for the synthetic verified backup; deliberately mismatched package digest; future backup timestamp remains a fail-closed regression), one attendance grid fixture/contract mismatch (the public aggregate now emits the complete 24-hour/7-weekday/168-cell axes with zero buckets and preserves null peak for no timed rows), and the reparse-point test's privilege-dependent symbolic link (junction-based fixture with an explicit xUnit skip reason if junction creation is unavailable).
- Added protected local deployment configuration source: bounded authenticated Data Protection payload, distinct `gym_local` and `gym_local_setup` credentials, unsafe connection-option rejection, VerifyFull for non-loopback database connections, SHA-256 TLS certificate lookup, and loopback HTTPS-only installed Kestrel profile. Windows service mode requires pre-provisioned config and DPAPI-protected key-ring paths and fails closed if these are absent or invalid.
- Added an explicit `--migrate-local --authorize-local-migration --confirm-local-migration` Local API path. It loads the protected setup role under the current Windows identity and runs the local EF migrations without starting the API host. Migration was **not** executed; this path has no automatic backup qualification and must only be used by an authorized operator against an approved isolated target after recovery protection is established.
- Current worktree Release solution build: **passed, 0 warnings, 0 errors** (`dotnet build .\Gymvoryn.slnx -c Release --no-restore`, process-scoped `NUGET_PACKAGES` set to the existing user cache).
- Focused test invocation matched the backend test assembly, then produced no discovery/case results; it was interrupted after a bounded wait (exit 1, **0 tests executed/reported**). A separate full backend invocation behaved the same and was interrupted after 25 seconds (**0 tests executed/reported**). These are runner stalls, not pass/fail test results. Owner must run the current rebuilt assembly in normal Visual Studio Developer PowerShell using the command below.
- PowerShell bootstrap tests were not executed. The two changed PowerShell files were parser-checked only. No services, certificates, ACLs, accounts, databases, or installer operations were performed.

Exact current-source owner verification command (normal Visual Studio 2026 Developer PowerShell, repository root):

```powershell
$env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore --logger 'console;verbosity=normal'
$testExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES -ErrorAction SilentlyContinue
"Backend xUnit exit: $testExit"
```

Expected confirmation is a newly reported test run for the exact committed source; do not infer the eight are fixed from compilation. Bootstrap Apply remains disabled: MSI still installs disabled LocalService services, and there is no supported protected-config provisioning workflow or dedicated service identity/key reenrollment. The Local API migration command is source-present but not a replacement for operator-owned service, credential, TLS, backup, and database qualification.

Checkpoint: `1d32efa26fc9a769811f1525eed6e61e2976b0d6` (`Harden local deployment bootstrap and fix regressions`). This commit contains the current-source Prompt 77 test-fixture corrections, protected config/migration source, and validation record. It does not establish xUnit results or live deployment qualification.

## Prompt 78 continuation from `881af49`

Owner's external xUnit result at source checkpoint `881af49`: **401 discovered, 357 passed, 1 failed, 43 PostgreSQL-dependent skipped**. The single failure reported at `UpdateLifecycleTests.cs:165` expected one install and observed zero in `HostedWorkerRecoversStagedOperationWhenFeedIsUnavailable`.

Root cause is test synchronization: `BackgroundService.StartAsync` does not promise that its asynchronous initial tick has finished when it returns. The staged record is already eligible for recovery without a fresh offer; the worker resumes it first, then attempts feed discovery and catches the synthetic `IOException`. The test now waits, with a five-second bound, for the persisted `Completed` state and observed feed failure before checking one backup, one install, and one discovery call. Production security, signature checks, and backup verification were unchanged.

Current source verification: test-project Release build passed (0 warnings/errors); full solution Release build passed (0 warnings/errors). Focused xUnit and full backend xUnit each matched the test DLL and stalled before discovery/results, then were interrupted after bounded waits. **0 tests executed/reported in this environment.** Owner must rerun current source in normal Developer PowerShell:

```powershell
$env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --filter 'FullyQualifiedName~UpdateLifecycleTests.HostedWorkerRecoversStagedOperationWhenFeedIsUnavailable' --logger 'console;verbosity=normal'
$focusedExit = $LASTEXITCODE
"Focused xUnit exit: $focusedExit"
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --logger 'console;verbosity=normal'
$fullExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES -ErrorAction SilentlyContinue
"Full backend xUnit exit: $fullExit"
```

Installer source review found no safe concrete service-account/credential adapter to add without an owner-selected account model and provisioning channel. MSI still creates disabled LocalService services and the bootstrap's real operator refuses Apply. Required owner inputs are: approve local named account versus domain gMSA; authorize final-identity installation-key enrollment; define secret-safe protected config/TLS provisioning and ACL custody; and approve a pre-migration backup/recovery policy. MSI command lines and logs must not carry secrets. Until these are supplied and qualified, don't enable services or migrations.

Prompt 78 source checkpoint: `02a58c33c03710278535955d50f7be4c68244bf5` (`Make staged update recovery test deterministic`). Test source awaits persisted completion and feed-failure observation before assertions. Test execution remains unverified in the sandbox; the owner-run command is above.

## Prompt 80 � dedicated local service identity source slice

Current continuation from baseline `18ff292` adds `LocalServiceIdentityProvisioner` and explicit bootstrap integration. Source can provision the fixed local account `GymvorynService` from an elevated, explicitly confirmed command, generate its password internally, pass it only through protected memory to Windows account/SCM APIs, and keep a short-lived retry credential in LSA private data. It never accepts a password in arguments, writes credentials to logs/repository, or exports/copies an installation key. It refuses non-stopped/non-disabled service registrations and only changes the two expected service entries. On failure it attempts to return changed services to the original LocalService configuration, retaining the protected retry state rather than resetting the account password.

Provisioning creates/loads the service profile, initializes a DPAPI-protected Data Protection key ring, rejects profile reparse traversal, checks privileged local group membership, and adds then verifies service-logon plus interactive/remote-interactive deny rights. An externally provisioned account can be validated without password handling; validation requires both services already assigned to that local account and stopped/disabled. Windows service startup in Local API and Device Worker validates shared identity. Output reports non-secret readiness and the protected key-ring path.

Verification on this source: full solution Release build passed with 0 warnings and 0 errors. Bootstrap PowerShell scripts parsed successfully with the PowerShell AST parser; `git diff --check` passed (Git reported only existing/configured LF-to-CRLF notices). Focused xUnit matched one test assembly but VSTest stalled before test discovery; the invocation was interrupted after a bounded wait. **No xUnit cases are counted for this source.** Added tests compile but are not execution-verified.

No Windows user, service, LSA secret, CNG key, certificate, ACL, database or machine setting was changed. The authorized CNG enrollment remains the existing `LocalActivation` path, which creates a non-exportable current-user CNG key when activation executes under the final service identity. A deployment/activation workflow that reaches that path under the final identity and live key access have not been qualified. Protected database/TLS credential provisioning, a verified pre-migration backup, authorized migration execution, service start/readiness and complete rollback/customer-data preservation remain separate source/deployment gates. Services remain disabled.

Normal Developer PowerShell verification command for the current committed source:

```powershell
$env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --filter 'FullyQualifiedName~LocalServiceIdentityProvisionerTests' --logger 'console;verbosity=normal'
$focusedExit = $LASTEXITCODE
"Focused xUnit exit: $focusedExit"
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --logger 'console;verbosity=normal'
$fullExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES -ErrorAction SilentlyContinue
"Full backend xUnit exit: $fullExit"
```

Checkpoint: `ca5a100` (`Provision dedicated local service identity`). This local commit contains the service-account provisioner, Local API/Device Worker identity guards, confirmed bootstrap entry point, pure policy tests, and the Prompt 80 source/verification record. It does not include `Gymvoryn.slnLaunch`, the Phase 10F report edit, or private untracked files.

## Prompt 81 � protected configuration and installation gates

Starting from `277866d`, the post-MSI setup path now has two separate confirmed stages: provision the shared local service identity, then provision its protected deployment configuration. The second stage collects runtime and `gym_local_setup` connection strings through non-echoing console input, the activation operator code through non-echoing input, and the TLS fingerprint/cloud HTTPS origin separately. No entered credential is passed in argv or emitted. Under the final service identity, the source validates both database logins and rejects superuser, BYPASSRLS, role/database creation privileges and role memberships; it validates a current machine certificate, private-key access, server-auth EKU, `localhost` and IPv4 loopback SANs, Windows trust and online revocation. It writes and verifies an authenticated Data Protection payload in the service profile before atomic replacement. The service account's LSA-protected retry credential is cleared only after protected configuration succeeds.

Local API service mode reads the new profile defaults and loads the protected activation code/cloud origin, connecting authorized `LocalActivation` to the final identity's existing non-exportable current-user CNG path. No key is copied or exported. The activation endpoint is wired, but an authorized full installation flow after schema readiness has not been executed or qualified.

A new `RunWithVerifiedBackupAsync` migration gate checks fresh encrypted artifact integrity, installation ownership, safety/pre-upgrade purpose, format, timestamp and declared full database category coverage. Tests include successful contract behavior and rejection of the existing limited branch export. Actual backup sources do not currently provide complete full-database coverage. The Local API migration entry refuses to run until that provider exists, so no migration can bypass the backup gate. Service starts remain disabled. `/health/live` and `/health/ready` remain available for an eventual permitted startup.

Verification: full Release solution build succeeded with 0 warnings/errors after source integration. Synthetic config/backup-gate test source compiles, but focused xUnit again matched the test assembly and stalled before discovery; no xUnit cases are counted. `installer/Test-Bootstrap.ps1` execution was blocked by the current Windows script execution policy; the policy was not changed. PowerShell AST validation and whitespace check are the available script evidence. No account, service, database, migration, certificate, ACL, or machine setting was operated.

Still not operational/qualified: complete installation-wide backup provider and actual restore test; migration runner wiring against such a provider; approved schema creation/upgrade migration; authorized CNG activation after migration; service start/readiness/stop recovery workflow; dedicated identity profile/private-key ACL execution; MSI build/installation/upgrade/repair/uninstall; and customer data-preservation verification. The source bootstrap does not make the product commercially ready.

Exact owner-run verification from normal Developer PowerShell:

```powershell
$env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --filter 'FullyQualifiedName~ProtectedLocalDeploymentConfigurationTests' --logger 'console;verbosity=normal'
$focusedExit = $LASTEXITCODE
"Focused xUnit exit: $focusedExit"
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --logger 'console;verbosity=normal'
$fullExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES -ErrorAction SilentlyContinue
"Full backend xUnit exit: $fullExit"
```

Prompt 81 local source checkpoint: `e86373c` (`Add protected post-install bootstrap stages`). It includes the secure post-MSI config prompt, DPAPI atomic publication, TLS/database role checks, Local API service-profile/activation config integration, full-installation backup migration gate, and installer documentation. No live install or migration was executed.

## Prompt 82 — installation backup and migration safety (current source)

- `Gymvoryn.Backup` now has `FullInstallationDump` with an installation-bound `postgres-custom-full-v1` contract. Its pinned `pg_dump` invocation requests a complete custom archive (schema, data, sequences, and large objects) and fails if the process reports an error. The source checks actual PostgreSQL extensions against authenticated manifest metadata. A corresponding full archive restore path is restricted to pre-created isolated staging; production cutover remains prohibited.
- Existing and fresh local databases are distinguished by a conservative catalog-only `gym_local_setup` preflight. Only a successful empty inventory is considered fresh. Any relation, custom schema, routine/type, large object, non-default extension, or EF history entry is existing or ambiguous. Inspection errors fail closed.
- `AuthorizedLocalMigrationRunner.RunForInstallationAsync` composes preflight, encrypted installation-wide pre-upgrade publication, and immediate verification before migration for existing data. Incomplete archive contracts or publication/verification failures prevent migration. Only empty fresh installations take a no-data-backup path. Four isolated orchestration test cases cover fresh, existing, incomplete backup, and failed inventory behavior; they compile, but VSTest did not reach discovery/results in this sandbox.
- The provider and orchestration are **not yet wired into the Local API migration command or production MSI/bootstrap operator**. That path still refuses migrations. No database backup, restore, migration, activation, service start, or machine change was executed. `gym_backup_reader`/pgpass configuration, pinned PostgreSQL tool inventory/hashes, installation owner binding, and durable recovery-key provisioning are not connected to protected deployment settings. Forced-RLS backup-role access is unqualified; pg_dump fails closed if it cannot read all authorized objects. External media and OS/CNG keys are outside the PostgreSQL archive.
- `dotnet build Gymvoryn.Tests/Gymvoryn.Tests.csproj -c Release --no-restore`: passed, 0 warnings/errors. Focused VSTest: test assembly matched, then stalled for 30 seconds without discovery/results; interrupted; 0 results. Full solution `Gymvoryn.slnx` build: blocked with 2 NuGet source warnings and 3 JavaScript SDK resolution errors (`Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494` unavailable in the sandbox). C# projects, including Local API and tests, compiled before that failure.

### Exact external verification

From normal Visual Studio 2026 Developer PowerShell at the repository root, with the user NuGet cache:

```powershell
$env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --filter 'FullyQualifiedName~LocalDatabasePreflightTests|FullyQualifiedName~FullInstallationBackupTests|FullyQualifiedName~AuthorizedLocalMigrationWorkflowTests' --logger 'console;verbosity=normal'
$focusedExit = $LASTEXITCODE
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --logger 'console;verbosity=normal'
$backendExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES -ErrorAction SilentlyContinue
"Focused exit=$focusedExit; backend exit=$backendExit"
```

Do not count prior owner results or test-project compilation as current xUnit results. Reconcile owner counts only for the exact resulting source revision.
### Prompt 82 integration refinement

The Local API `--migrate-local --authorize-local-migration --confirm-local-migration` command now loads protected deployment settings only under the validated shared Windows service identity, checks the service-profile DPAPI configuration and TLS certificate, and runs EF local migrations only after the catalog preflight. It can proceed only when the DB is proven empty. If any existing/ambiguous state is detected, it aborts because protected backup-reader credentials, installation identity binding, recovery keys/storage, and full backup source configuration are not yet integrated into this command. It does not start either service. First-run activation remains a separate existing endpoint after an authorized service start.

Latest focused backend/test compilation: test project 0 warnings/errors; Local API project 0 warnings/errors. Focused VSTest again matched the test DLL and stalled without discovery/results; interrupted; zero tests executed/reported. Full `.slnx` build still cannot resolve JavaScript SDK `1.0.6165494`/NuGet in this sandbox.
### Prompt 82 final source delta after the first checkpoint

The Local API migration command now wires the installed protected config and `gym_local_setup` connection into the preflight. Under the validated `GymvorynService` identity it can apply EF migrations to a proven-empty database, with explicit command flags, protected config and TLS certificate validation. Existing or ambiguous databases still stop before migration because the installation owner, protected backup-reader credential/PGPASSFILE, approved PostgreSQL utility hashes, persistent backup key/storage settings, and `FullInstallationDump` wiring are not supplied by deployment configuration. No services start automatically; first-run activation and readiness occur only after a separate authorized bootstrap/start. Test-project and Local API Release builds both pass with zero warnings/errors. Current-source xUnit did not reach discovery.
### Prompt 82 local checkpoints and acceptance status

- `ba73f4b49d5739485af40c78a403912caabe5898` — full PostgreSQL installation archive source, isolated full restore routing, strict extension metadata check, fresh/existing database classifier, gated migration composition, and synthetic tests (compiled; xUnit execution stalled before discovery).
- `13b62e6ccf6c8c28620a004e3bb277f67c71e06c` — Local API protected-profile fresh-install migration command; it applies migrations only to a successfully proven empty local DB. Existing/ambiguous DBs still stop before migration because protected installation backup config/provider is not yet registered.

Status by requirement: source implemented for full custom database backup format, encrypted LocalStore publication contract, integrity/completeness contract, installation scope binding, isolated-only full restore route, existing-vs-fresh classification, and pre-migration verified backup orchestration. Unit tests compile; no current xUnit cases executed. Database backup/restore, RLS completeness, encrypted artifact run, migration execution, first-run activation, service startup/readiness, interrupted real backup recovery, customer-data preservation, and MSI/bootstrap flow are unverified or not connected. Existing backup and recovery release blockers remain in force.

Final source builds: `Gymvoryn.Tests.csproj` Release succeeded with 0 warnings/errors; `Gymvoryn.Local.API.csproj` Release succeeded with 0 warnings/errors. Focused VSTest matched the test assembly and stalled before discovery/results; interrupted with 0 results. Full `.slnx` build failed on NuGet connectivity and unavailable JavaScript SDK `1.0.6165494`. No database, migration, certificate enrollment, activation, service or MSI operation was executed.
## Prompt 83 continuation — installation backup integration (source only)

Starting at `4f8069c`, protected deployment settings now carry the local `gym_backup_reader` connection, approved local backup directory, PostgreSQL utility directory and exact `pg_dump`/`pg_restore`/`psql` SHA-256 pins. Configuration is DPAPI/Data Protection protected. Backup utility execution still uses structured arguments, a temporary service-profile PGPASSFILE, checked ACL inheritance, bounded process time, utility hash/version checks and cleanup. A service-identity protected recovery key ring is initialized/opened under the dedicated profile; keys are versioned, encrypted by DPAPI, rotated without discarding prior keys, and not exported.

`LocalBackupRlsAccessProvisioner` now checks the backup login is separate, nonprivileged, has no role memberships, database/schema create permissions or table writes, and targets the same local PostgreSQL instance over `VerifyFull`. It grants SELECT for all public tables and sequences and adds a `FOR SELECT USING (true)` policy solely to `gym_backup_reader` on forced-RLS tables. It rejects unforced RLS, conflicting policies and unreadable large objects. The local migration chain now includes `LocalBackupReadAccess`; for existing databases the explicitly authorized migration command applies the idempotent reader policy before export, so a full pre-migration dump can run. Runtime `gym_local` policies/grants are unchanged. The update backup gate uses this same policy check and encrypted provider.

Pre-migration and update backups made through production `LocalStore` now execute through `BackupRunner`, leaving protected completion records in the existing catalog for retention and isolated restore lookup. A synthetic regression was added for catalogued pre-migration backup publication. Fresh empty databases retain the no-data backup path; existing/ambiguous databases fail closed without verified backup settings.

Verification for this source revision: full `Gymvoryn.slnx` Release build succeeded, 0 warnings/0 errors; tests and Local API project Release builds each succeeded, 0 warnings/0 errors; `git diff --check` passed. Focused VSTest matched one assembly but failed to connect to testhost in the configured 10-second timeout and aborted before test discovery/results. No xUnit count is claimed. No PostgreSQL command, migration, backup, restore, service, activation or MSI operation was run.

Current gaps: a protected `gym_recovery_stage` credential/passfile and concrete installed isolated-stage restore orchestrator are not wired. Archive envelope verification is not a PostgreSQL restore test. Legacy large objects that the setup role cannot authorize for the reader fail closed. Bootstrap/MSI still has no fully qualified startup/readiness/rollback operator; first-run activation remains a separate authorized flow. Data outside PostgreSQL and Windows/CNG private keys are not in database archives. Use `docs/deployment/INSTALLATION_BACKUP_QUALIFICATION.md` for the owner-run procedure.
Prompt 83 local source checkpoint: `efbaac0` (`Connect installation backups to local migrations`). The checkpoint is local only. It contains the restricted backup reader/RLS integration and its source/tests; qualification boundaries above remain unchanged.
## Prompt 84 installation integration update (source only)

Continuation from the owner-reported `7c60475`. Prompt84 source now includes an installation-bound isolated restore coordinator over the existing encrypted `LocalStore`/`RestoreEngine`. Its recovery stage is restricted to a separately configured loopback PostgreSQL 17 database named `gym_stage_<32 lowercase hex>`, verified TLS, and the non-member `gym_recovery_stage` login. It probes that the stage is empty, restores pre-data, adds temporary forced-RLS-compatible staging policies only to that isolated database, restores data and post-data, then checks binding, migration identity, extensions, forced RLS and stage policy coverage. No cutover exists. Protected deployment configuration can hold the optional stage connection string; provisioning verifies its dedicated role. Added synthetic configuration tests for ciphertext secrecy and rejection of wrong role/host/database.

The activation operator path now has exact consent flags, hidden one-time code/invitation input, branch confirmation, preflight and license initialization polling. It delegates CNG enrollment/binding to the Local API running as the final service identity. Bootstrap now journals staging/publication/start/readiness, quarantines interrupted unpublished staging, preserves any published customer files after service failure, and requires explicit repair after recovery-required state.

Verification on current working source: full `.slnx` Release build passed, 0 warnings/errors. PowerShell AST parse passed for bootstrap core and test files. Focused xUnit matched the test assembly but hung before discovery/results; interrupted at a bounded wait, so **0 tests are reported as executed**. No PowerShell synthetic test, PostgreSQL, pg_dump/pg_restore, migration, activation, service, MSI, updater or restore was executed. The focused test command is in final handover. Existing user workspace edits and private untracked files are preserved.

Remaining connection/qualification gaps: the migration runner now fails closed unless it receives a successful isolated-restore verifier callback, but the production Local API/MSI does not yet wire the restore coordinator into that callback. Stage capacity is supplied by the caller and is not independently measured. The PowerShell production operator remains fail-closed; its service start/health methods are not implemented. License key/trust, service lifecycle, install rollback, updater handoff and physical restore require owner-approved isolated Windows/PostgreSQL qualification. Preserve these gates.
## Prompt 84 fail-closed migration follow-up

The existing-database migration runner now requires a successful isolated restore verifier callback on the exact newly published encrypted pre-upgrade archive before invoking the migration delegate. Added a regression that confirms a missing verifier leaves migration uncalled, plus synthetic callback verification for the success case. The Local API/MSI path still does not supply the callback, so existing-database migration is intentionally blocked until that production integration is completed. Full Release build passes (0 warnings/errors); xUnit has not produced current-source results.
## Prompt 85 continuation (current source)

The Local API existing-database migration path now calls the isolated restore coordinator on the exact just-published backup. Restore evidence binds the migration operation ID, backup ID and hash, installation owner and isolated stage ID; the migration runner rejects mismatched, stale or unsuccessful evidence before invoking migrations. The stage coordinator measures free bytes from the PostgreSQL data volume, rejects custom tablespaces and reparse traversals, and compares capacity to the restore plan. The protected stage must be fresh and will be consumed by a successful restore.

Source verification: full solution Release build after these changes passed with 0 warnings and 0 errors. Current xUnit execution has not produced test results; the prior focused run stalled before discovery. PostgreSQL, pg_restore, service lifecycle, activation and MSI remain unexecuted. The MSI bootstrap handoff and secure updater reuse still require integration.
## Prompt 85 service lifecycle source delta

Added explicit `Bootstrap.ps1 -InitializeServices -ConfirmGymvorynBootstrap`: read-only identity/image/profile checks, automatic start configuration only after operator confirmation, API-first SCM startup, bounded running and trusted HTTPS live/database-readiness/licensing checks, activation command handoff when no valid license is present, then Device Worker start. Failed start stops only the two named Gymvoryn services and restores disabled start modes where applicable. PowerShell AST parse passed; no service was started. Production installation remains gated by the missing Local API restore-verifier wiring for existing databases; no updater handoff or MSI operation was run.
## Prompt 85 final source status correction

Latest source supersedes earlier Prompt84 notes: Local API now wires the isolated restore callback and capacity measurement into existing-database migration. Installer source now has an explicit post-MSI `-InitializeServices` action with concrete SCM path/identity checks, bounded API-first startup, trusted HTTPS live/readiness/license checks, interactive activation handoff, worker-after-license ordering, and service-stop/start-mode rollback. This action assumes authorized migrations and protected configuration already completed. MSI itself still installs disabled services and does not launch the full sequence.

Current xUnit attempt for `AuthorizedLocalMigrationWorkflowTests` again matched one assembly and produced no discovery/results; interrupted, 0 tests counted. Full Release build: 0 warnings/errors; PowerShell AST parser and diff check passed. No PowerShell test execution, PostgreSQL, service, activation, MSI or updater operation occurred. Current source checkpoint is pending; prior `774d5fc` and `6587382` remain the previous local checkpoints.
## Prompt 85 final identity migration and retry-credential integration (source only)

The protected service-account retry password now remains only in LSA private data after protected configuration provisioning. New Local API operator switches run the existing authorized migration command while impersonating the final `GymvorynService` identity; inputs contain no password. A separate finalization switch checks both SCM services are automatic/running and verifies Local API database readiness and an accepted license state over trusted HTTPS before deleting the LSA retry credential. Bootstrap `-InitializeInstallation -ConfirmGymvorynBootstrap` sequences migration, API start/readiness, interactive activation if needed, worker start/readiness, then credential cleanup. Synthetic fake-adapter tests cover success order, migration refusal, readiness failure, and completion failure. Concrete Windows/LSA/SCM and PostgreSQL operations remain unexecuted.