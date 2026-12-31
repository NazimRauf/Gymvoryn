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
