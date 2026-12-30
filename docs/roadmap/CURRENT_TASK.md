# Current task — Phase 12

**Phase:** 12, advanced reporting and business analytics. Do not start Phase 13.

**Last committed HEAD when this note was authored:** `39f9ee1` (`Preserve premium theme and animation requirements`).

## In progress

1. Diagnose backend VSTest/testhost no-result behavior. A diagnostic run shows VSTest launches `Gymvoryn.Tests\bin\Release\net10.0\testhost.exe`, then the host never connects to the VSTest socket. `dotnet test --list-tests --diag` hit the default 90-second connection timeout with `TestPlatformException`; a focused run with process-scoped `VSTEST_CONNECTION_TIMEOUT=10` exited 1 with “failed to connect to testhost process after 10 seconds” and no tests discovered/executed. The reported testhost PIDs were no longer present when checked afterward. No unrelated processes were terminated. Continue diagnosis; do not suppress or weaken tests.
2. Complete and verify the uncommitted receivable-aging increment. Current design uses actual invoice due dates and `MemberLedger` allocations, a maximum of 2,000 source events, and an explicit unavailable response above that bound. Run the backend Release build and frontend suites; xUnit remains unverified until the host connects.
3. Create a checkpoint after source verification, then update this file, `PROGRESS.md`, the Phase 12 checklist and completion report with its hash.
4. Continue Phase 12 priorities from the checklist: membership retention/package performance, multiple time-slot utilization/attendance heatmap, authorized branch comparisons, dashboard, PDF/XLSX, saved/scheduled reports, forecasting and SuperAdmin analytics.

## Environment gates

- PostgreSQL 17 isolated test environment: not verified available; do not provision repeatedly or use production.
- Full `.slnx` Release wrapper: prior attempt failed because `Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494` was unavailable for `.esproj` projects. The test project Release build can verify backend compilation but does not replace a full solution build.
- Preserve existing unrelated changes and private untracked login artifacts; do not read or stage them.
