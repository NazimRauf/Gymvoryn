# Current task — Phase 12

**Phase:** 12, advanced reporting and business analytics. Do not start Phase 13.

**Latest source checkpoint:** `f052264` (`Report active membership counts by package version`).
**Latest continuity checkpoint:** `c48a031` (`Record Phase 12.8 continuity and verification`).

## In progress

1. Diagnose backend VSTest/testhost no-result behavior. A diagnostic run shows VSTest launches `Gymvoryn.Tests\bin\Release\net10.0\testhost.exe`, then the host never connects to the VSTest socket. `dotnet test --list-tests --diag` hit the default 90-second connection timeout with `TestPlatformException`; a focused run with process-scoped `VSTEST_CONNECTION_TIMEOUT=10` exited 1 with “failed to connect to testhost process after 10 seconds” and no tests discovered/executed. The reported testhost PIDs were no longer present when checked afterward. No unrelated processes were terminated. Continue diagnosis; do not suppress or weaken tests.
2. Rerun focused backend tests only after resolving testhost connection failure; current xUnit aging and analytics tests compile, not execute.
3. Newly added package-version active membership counts use the stored version snapshot, not current package pricing. Continue Phase 12 priorities from the persisted checklist: retention, package sales/collections, logical time-slot utilization, authorized branch comparisons, dashboard, genuine PDF/XLSX, saved/scheduled reports, forecasts and SuperAdmin analytics.
4. After each source checkpoint, update this file, `PROGRESS.md`, the Phase 12 checklist and completion report with its hash and evidence.

## Environment gates

- PostgreSQL 17 isolated test environment: not verified available; do not provision repeatedly or use production.
- Full `.slnx` Release wrapper: prior attempt failed because `Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494` was unavailable for `.esproj` projects. The test project Release build can verify backend compilation but does not replace a full solution build.
- Preserve existing unrelated changes and private untracked login artifacts; do not read or stage them.

## Checkpoint 12.8 — `f052264`

- Backend returns active membership counts by package code and historical `Code@vN`; the term snapshot supplies the version.
- Gym Web shows an accessible table for the versioned counts and notes they are not invoice totals or collections.
- Verification: backend Release test-project build passed, 0 warnings/errors. Focused VSTest returned exit 1 after testhost connection timeout (10 seconds), zero tests executed. Gym Web 31/31 tests/build/lint passed. SuperAdmin 18/18 tests/build/lint passed. No database test was executed.
- The full `.slnx` Release build was attempted after the source checkpoint and failed with 2 warnings/3 errors because the two `.esproj` projects could not resolve `Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494`. Both offline npm audits reported zero vulnerabilities. NuGet advisory status remains blocked by NU1301.
- Commit includes only reporting code, focused test, accessible UI/test, Phase 12 report/checklist/blockers and membership analytics documentation. Git status confirmed the unrelated launch/report files and private untracked files remain outside the commit.
- Next: continue Phase 12 from source checkpoint `f052264`; xUnit and PostgreSQL qualification remain blockers. Phase 12 is not complete.
