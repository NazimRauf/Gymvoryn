# Current task — Phase 12

**Phase:** Advanced reporting and business analytics. Phase 12 remains incomplete; do not start Phase 13.

**Latest source checkpoint:** `11c2a93` (`Add retention heatmap and XLSX reports`). **Current working increment:** payment-method journal breakdown is implemented but not yet committed. Read actual Git HEAD; documentation checkpoint `d5080a7` contains the 12.9 verification record.

## Implemented in the active continuation

- Backend journal account movements split external debit/credit, opening-balance net and internal-transfer net. They are range movements, not account balances.
- A distinct-member 30-day renewal-retention cohort includes only terms with a complete observation period. Rate is unavailable when the denominator is zero. Expiry is not labeled churn.
- Attendance time analytics include tenant-local weekday/hour heat cells; these are recorded observations, not occupancy or logical time-slot utilization.
- The authorized report endpoint offers a genuine ClosedXML XLSX download with typed dates/numbers, aggregate-only worksheets, filters and frozen headings. CSV remains available. PDF is still unavailable.
- Current uncommitted increment adds per-recorded payment-method collections, refunds/reversals and net values to finance JSON, accessible Report Center and XLSX. It omits events with no recorded method; it does not infer or fabricate method. Backend test-project and full solution builds succeeded; the new method test body passed when invoked directly from a temporary console (not xUnit). Gym Web passed 31/31 after updating its API fixture; the earlier stale-fixture run was 30/31. SuperAdmin passed 18/18. Both app builds/lint passed. xUnit remains unexecuted because the testhost cannot connect; the temporary harness restore also recorded NU1900 due to unavailable audit metadata.
- Five focused C# test bodies (account movements, retention, package versions, attendance heat cells and XLSX workbook structure/type/formula safety) were invoked directly through a temporary console harness and passed. This is not xUnit/VSTest execution.

## Verification environment diagnosis

- `global.json` pins .NET SDK 10.0.405; SDK 11.0.101 is also installed. Runtime 10.0.16 is available. `dotnet` MSBuild reports 18.9.25; active Visual Studio MSBuild is `C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\amd64\MSBuild.exe`, version 18.13.2.60702.
- The pinned `Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494` is installed in `C:\Users\Techno One IT\.nuget\packages`, with `Sdk.props` and `Sdk.targets`. Default `dotnet nuget locals global-packages` instead resolves to `C:\Users\CodexSandboxOffline\.nuget\packages`. Process-only `NUGET_PACKAGES` pointing at the existing cache resolves the SDK; full solution Release build then succeeds with 0 warnings/errors. No package was installed and no project SDK pin was changed.
- NuGet sources are nuget.org and the Visual Studio offline package folder. `curl.exe -I --connect-timeout 5 --max-time 8 https://api.nuget.org/v3/index.json` exited 7 before TLS with “Could not connect to server”; the vulnerability audit is therefore network-blocked and unverified.
- Current VSTest diagnostics launch the testhost and connect to its loopback listener, then the host hits `SocketException (10013)` in `TestRequestHandler.InitializeCommunication` (“socket in a way forbidden by its access permissions”), before discovery. Bounded `dotnet test` exits 1 and executes 0 cases. This evidence points to the current sandbox/local socket environment rather than an application assertion. A normal user PowerShell run is required to determine whether it is sandbox-specific. Do not weaken Defender, firewall or sandbox controls.

## Exact normal user PowerShell verification

Run from the repository in normal PowerShell with ordinary user permissions. These variables are process-local:

```powershell
$env:NUGET_PACKAGES = 'C:\Users\Techno One IT\.nuget\packages'
$env:VSTEST_CONNECTION_TIMEOUT = '30'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --filter FullyQualifiedName~BusinessAnalyticsTests --diag "$env:TEMP\Gymvoryn-phase12-user-test.diag.log"
$testExit = $LASTEXITCODE
Remove-Item Env:VSTEST_CONNECTION_TIMEOUT
dotnet list .\Gymvoryn.Tests\Gymvoryn.Tests.csproj package --vulnerable --include-transitive
$auditExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES
"Test exit: $testExit; NuGet advisory scan exit: $auditExit"
```

If the test still shows 10013, retain its diagnostic log. Do not edit firewall or execution policies.

## Next implementation priorities

Continue the persisted Phase 12 checklist after checkpointing the payment-method tranche. Logical multiple-slot attribution/utilization, branch comparisons, PDF, saved/scheduled reports, transparent forecasts, SuperAdmin platform analytics and broader performance/security qualification remain open. Preserve the 17 projects, 74 device candidates, all tenant/RLS/security controls, Phase 13 theme requirements and mandatory bidirectional device-push requirements.

PostgreSQL remains deferred. Do not retry provisioning. Update the Phase 12 checklist, this file, `PROGRESS.md`, completion report and release blockers after the next meaningful source increment. Stage only reviewed paths; preserve `Gymvoryn.slnLaunch`, `docs/PHASE_10F_COMPLETION_REPORT.md`, and all private untracked files. Never read private login files or push.
