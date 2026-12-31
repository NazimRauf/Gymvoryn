# Development progress

## Current source checkpoint

- Resume source checkpoint 12.11: `53db68c` on `main`. Documentation follow-up remains in the working tree; preserve unrelated and private files.
- Phase: 12 active; partial implementation and partial verification.
- Preserved unrelated workspace state: `Gymvoryn.slnLaunch` and `docs/PHASE_10F_COMPLETION_REPORT.md` modified; private handover/login files remain untracked and unread.

## Phase 12 checkpoints

| Hash | Scope | Verification evidence |
|---|---|---|
| `7dd447b` | Journal-based financial analytics | Backend test-project Release build passed; Gym Web 31/31 and SuperAdmin 18/18 passed with builds/lint. New backend test cases not executed. |
| `cc3db03` | Verification limits record | Captured limits and baseline separation. |
| `35e6d80` | Membership expiry 7/15/30 day counts | Backend test-project Release build and frontend suites/builds/lint passed; xUnit test did not complete. |
| `091a9a1` | Phase 12.3 verification record | Documentation checkpoint. |
| `cdb03d7` | Tenant-local attendance-hour and ISO-weekday aggregates, accessible tables | Backend test-project Release build passed; Gym Web 31/31 and SuperAdmin 18/18 passed with builds/lint. New backend test unexecuted. |
| `39f9ee1` | Preserved Phase 13 theme/animation requirements and blocker | Documentation only; no Phase 13 code. |
| `7f102b3` | Capped receivable aging and repository continuity files | Backend Release test-project build passed (0 warnings/errors); Gym Web/SuperAdmin builds, 31/31 and 18/18 tests and app lint passed. xUnit aging tests not executed. |
| `f052264` (12.8) | Active membership counts by historical package version; accessible Report Center table | Backend Release test-project build passed (0 warnings/errors); Gym Web 31/31 and SuperAdmin 18/18 tests passed, both production builds and ESLint passed. Focused backend VSTest failed to connect to testhost after 10 seconds, exit 1, zero tests executed. |
| `11c2a93` (12.9) | Account movement, complete-window 30-day retention, weekday/hour heatmap and genuine XLSX | Full solution Release build 0/0; five direct test bodies passed (not xUnit); Gym Web 31/31 and SuperAdmin 18/18; app builds/lint passed; VSTest remains blocked. |
| `aa1c413` (12.10) | Recorded payment-method collection/refund breakdown in API, XLSX and Report Center | Backend/full solution Release builds 0/0; new test body direct-invoked; Gym Web 31/31 after mock update, SuperAdmin 18/18; app builds/lint passed. VSTest 0 executed due host connection. |
| `53db68c` (12.11) | Authorized multi-branch comparison, policy-history slot attribution, attendance heatmap JSON/XLSX and branch comparison UI | Full solution Release build 0 warnings/errors. Gym Web 31/31 and SuperAdmin 18/18, production builds and app lint passed. Three slot methods and updated XLSX method passed by direct harness only; newer xUnit tests need normal Developer PowerShell. PostgreSQL/RLS remains unverified. |

## Owner verification recovery

- The owner ran `BusinessAnalyticsTests` in normal Visual Studio 2026 Developer PowerShell: 12 discovered, 12 passed, 0 failed, 0 skipped, 3.0667 seconds, xUnit adapter 3.1.4, .NET 10.0.16. Record this as externally executed xUnit verification of that test class at the then-current source. It does not cover new slot tests or later XLSX assertions.
- A new Codex-sandbox run of the reporting test namespace still exits 1 after matching the test DLL and executes 0 cases. Existing diagnostics identify `SocketException (10013)` on VSTest loopback before discovery. The external result establishes that the old block was environment-specific for BusinessAnalyticsTests.

## 12.11 source increment, checkpointed at `53db68c`

- Added `/api/v1/gym/reports/branches`, a multi-branch endpoint that checks every branch against the caller's authorized set, caps requests at 32 branches and source facts at 100,000, masks unavailable metric sections by permission, and distinguishes home-branch member counts from visit-branch attendance. Gym Web has branch multi-select and table comparison.
- Added direct-member logical slot attribution using `TimeSlot.Open` and policy revision as of each entry observation. Each observation counts once (shortest open interval, then slot ID). Package/inherited/restrict/legacy-window ambiguity and policy history above 5,000 rows return unavailable. This is a desired-policy correlation, not physical verification.
- Attendance heatmap cells now appear in report JSON and XLSX. XLSX adds Attendance heatmap and Time-slot usage sheets with explicit unavailable status.
- Backend solution Release build passed 0 warnings/errors. Gym Web 31/31, build/lint passed; SuperAdmin 18/18, build/lint passed. Three slot cases and the updated XLSX test body passed via direct harness only. The sandbox xUnit run did not discover/execute cases. New DB endpoint has not been exercised against PostgreSQL.
- Preserve 12.10 external xUnit evidence separately from the new direct-harness results.

## Current continuation state

- Package-version active membership aggregation and accessible display are checkpointed at `f052264`. The test compiles; testhost connection failure prevents execution.
- Receivable aging service/API/UI and regression test are checkpointed at `7f102b3`. Aging uses actual due dates and verified ledger allocations, is limited to 2,000 history events, and returns unavailable when the source exceeds the cap. Backend xUnit remains unverified.
- `AGENTS.md`, `MASTER_ROADMAP.md`, `REQUIREMENTS.md`, `CURRENT_TASK.md` and `PROGRESS.md` are established and tracked. Keep them current.

## Verification blockers

- Backend VSTest diagnostic: testhost launch succeeds but it does not connect back to VSTest. Default 90-second discovery timeout throws `TestPlatformException`. A focused bounded run with `VSTEST_CONNECTION_TIMEOUT=10` exits 1 with a connection timeout; zero tests were executed. Keep diagnostic logs in the current user temp directory; do not commit machine-specific logs or terminate unrelated processes.
- Security scans: `npm audit --offline` returned 0 vulnerabilities for both React apps. NuGet vulnerability scan failed with NU1301 because nuget.org access is blocked. After that scan altered restore assets, the backend project was restored from the pre-existing global package cache and rebuilt successfully; no dependency versions changed.
- Approved isolated PostgreSQL environment is unavailable/unverified. The prior 42 database-dependent skips are not passes.
- Full solution wrapper initially failed resolving the pinned JavaScript SDK because the process default NuGet cache differed from the populated user cache. With process-local `NUGET_PACKAGES` set to the populated cache, the latest full Release build passed 0 warnings/errors.
- The latest VSTest diagnostic reports socket error 10013 before discovery. Both app npm offline audits report zero vulnerabilities. NuGet API connectivity remains unavailable.

## Prompt 53 resumed increment

- Added journal-recorded payment-method breakdown (collections, refunds/reversals and net) to the branch-scoped report response, XLSX and accessible Gym Web table. Events without a method remain absent from this breakdown; no method is inferred. The backend Release test project build passed with 0 warnings/errors. Gym Web passed 31/31 on the repeat run after its mocked response included the new field; SuperAdmin passed 18/18. Both production builds and app lint passed, and the full solution `.slnx` Release build passed with 0 warnings/errors.
- Focused VSTest attempt exits 1 after 10 seconds, matches the DLL but executes/discovers 0 tests; existing diagnostics identify loopback `SocketException (10013)`. Do not count backend xUnit cases as executed. A first Gym Web run failed 1 test because the fixture lacked the added API field; fixture was updated and the full suite passed on rerun. The first run is not concealed.
- The new payment-method test body was invoked directly by a temporary .NET console harness and passed. This is synthetic/direct method verification, not an xUnit run. Restore reported NU1900 because nuget.org vulnerability metadata could not be reached.
- Source and test increment is locally checkpointed at `aa1c413` (`Add recorded payment method reporting`). The checkpoint includes report JSON, XLSX and accessible Report Center table, plus the focused test body. Phase 12 remains incomplete; next substantive gaps remain logical slot utilization, branch comparisons, PDF, saved/scheduled reports, forecast and platform analytics.
- Documentation continuity checkpoint `f1e980c` records the source hash and verification. The current workspace still preserves unrelated launch and Phase 10F report edits plus unread private untracked files.

## Next step

Resume from actual HEAD after recording the documentation hash for `aa1c413`. Then prioritize logical time-slot attribution/utilization and branch comparisons, followed by PDF, saved/scheduled reporting, forecasts and platform analytics. Backend xUnit is still blocked by sandbox loopback socket error 10013; PostgreSQL and NuGet advisory scans are separately unavailable.

## Prompt 53 continuation — active source tranche

- Toolchain: full solution Release build succeeds with 0 warnings/errors when `NUGET_PACKAGES` is process-set to `C:\Users\Techno One IT\.nuget\packages`. The pinned JS SDK 1.0.6165494, `.props` and `.targets` are already in that cache; default NuGet global-packages points elsewhere. No SDK/project changes were made.
- NuGet: API curl probe exited 7 before TLS; vulnerability scan remains unverified due network reachability from this environment.
- VSTest: a post-restart bounded run repeats exit 1 / 0 tests. The host log now identifies `SocketException (10013)` in loopback `TestRequestHandler.InitializeCommunication` before test discovery. Normal user PowerShell verification instructions are in `CURRENT_TASK.md`.
- Source: account-level journal movements; explicit 30-day retention denominator and complete-window cutoff; weekday-hour attendance observation heatmap; authorized ClosedXML XLSX endpoint and binary download helper. PDF still unavailable.
- Verification: five focused backend test methods passed when invoked directly by a temporary .NET harness; they are not counted as xUnit execution. Gym Web 31/31 and SuperAdmin 18/18 latest suites passed; both app builds and ESLint passed. Full solution Release build passed 0/0. Offline npm audit reports 0 vulnerabilities in both apps; NuGet advisory status is unknown.
- Remaining source: multi-slot utilization, branch comparisons, fuller financial/payment/receivable reporting, PDF, saved/scheduled reports, forecasts, SuperAdmin platform analytics and additional security/performance coverage. Phase 12 stays incomplete.
- Implementation checkpoint 12.9 is committed as `11c2a93`; the follow-up continuity checkpoint records its hash and verification evidence.

## Resume after checkpoint 12.11 (`53db68c`)

- Latest source HEAD is `53db68c`. Branch comparison, direct-member logical slot attribution, attendance heatmap response fields, XLSX heatmap/slot sheets, and branch comparison UI are implemented.
- The owner-reported external xUnit result remains 12/12 for `BusinessAnalyticsTests` at the earlier checkpoint only. New slot tests and XLSX changes have only direct-harness evidence; run them with the command in `CURRENT_TASK.md` from normal VS Developer PowerShell.
- Full solution Release build after the source change: 0 warnings/errors. Frontend suites/builds/lint recorded for this source change: Gym Web 31/31 and SuperAdmin 18/18. PostgreSQL, RLS, cross-branch data qualification and report endpoint execution remain unverified.
- Next substantial Phase 12 work: package-aware slot policy attribution; PDF exports; saved/scheduled reports; transparent forecasts; SuperAdmin platform analytics; tighter endpoint boundedness and remaining export/report security checks. Do not start Phase 13.
