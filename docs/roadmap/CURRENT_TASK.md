# Current task — Phase 12 final source batch

**Phase 12 remains in partial verification. Do not start Phase 13.** The consolidated source checkpoint is `19c2eae50761782400394b693a58e716b68d8061` (short `19c2eae`), based on inspected HEAD `52da557`.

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

Root cause was the fixture's period scope, not the utilization calculation: Dec 1–2, 2026 is one Monday-based week and one calendar month. The fixture had 3 unique operation IDs after the repeated ID was deduplicated. The capacities are 4 daily visits across two days, 4 weekly visits across one week, and 8 monthly visits across one month, giving 75%, 75%, and 37.5%. The old weekly/monthly expectations implied two calendar buckets. The test now uses May 31–June 1, 2026 (Sunday/Monday and month boundary) to verify 75%, 37.5%, and 18.75%; a second test verifies 75%, 75%, and 37.5% for the original same-week/month case. Added a source comment clarifying calendar-bucket semantics.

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
