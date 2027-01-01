# Phase 13 implementation report — Prompt 69

**Status:** Partial implementation and partial verification. This is not a release-readiness claim.

**Source checkpoint:** ca79af38be4ffd557e48dbefc4dbca3e062e21a1 (ca79af3), branch main.

## Implemented source

### Appearance and animation

- Preserved the ten premium theme palettes and classic light/dark/system modes. The shared UI provides gallery selection, preview, apply, and reset/inheritance actions.
- Added cloud preference endpoints for individual account, tenant defaults, and branch overrides, with account > branch > tenant > system theme precedence and optimistic versions. Tenant brand colors and the existing built-in monogram/mountain/strength marks can be configured by authorized operators.
- Added separate platform-account appearance storage and endpoints so SuperAdmin preferences remain independent of gym branding.
- Added account animation-mode persistence for Disabled, Minimal, Smooth, and Premium. Server settings load at sign-in; a scoped cache provides local appearance rendering. A local-only change is explicitly reported as not synchronized.
- Added migration source with tenant/account ownership references and forced RLS. It has not been applied or tested against PostgreSQL.
- Added cache-scope reset behavior so switching account/tenant/branch clears inline colors and logo state before the replacement preference arrives.
- Existing motion policy and CSS honor `prefers-reduced-motion`; reduced motion overrides Premium. Existing login, menu/dialog and workspace transition surfaces use the shared motion setup.

The branding control is currently in the Theme menu, not a dedicated settings page. The logo selector uses three repository-defined built-in marks; it is not an arbitrary logo upload service. The local browser cache stores appearance values only and is not offline protocol synchronization.

### Signed update foundation

- Added source-only manifest validation with deployment-supplied DER public keys, RSA-PSS/SHA-256 signature validation, product/platform/version/expiry checks, package length and streaming digest validation, a package-size bound, and cancellation.
- Added tests for acceptance, untrusted/unsigned/tampered inputs, incompatibility, expiry, size/digest mismatch, and cancellation. Backend xUnit did not execute in this environment, so those tests remain unverified.

No trust anchor or signing private key is embedded. The validator is not wired to package acquisition, installer execution, rollback, or an update release pipeline.

## Verification on current source

- Gym Web Vitest: **39 passed, 0 failed**.
- SuperAdmin Vitest: **24 passed, 0 failed**.
- Gym Web production build: passed; Vite transformed 3,437 modules; emitted main index JavaScript **467.23 kB raw / 154.89 kB gzip**; Vite build phase reported 1.02 seconds.
- SuperAdmin production build: passed; Vite transformed 3,437 modules; emitted main index JavaScript **467.24 kB raw / 154.89 kB gzip**; Vite build phase reported 1.26 seconds.
- Gym Web ESLint: passed. SuperAdmin ESLint: passed. Shared frontend source ESLint using the Web config: passed.
- Full solution Release build: passed with **0 errors and 5 NU1900 warnings**. NuGet advisory metadata could not load `https://api.nuget.org/v3/index.json`; no new package was introduced.
- Current-source focused backend xUnit run: one assembly matched, then no discovery/result was produced during the bounded wait. It was interrupted with exit 1. **0 tests executed or counted**. Diagnostic file: `%TEMP%\gymvoryn-prompt69-current-source.diag.log`.
- PostgreSQL migrations, forced RLS, tenant/branch isolation, and API persistence: not executed against an approved isolated database.
- Installer build/install, signed update package, production key custody, upgrade and rollback: not executed.

Build times and bundle sizes above are build-output observations, not measurements of cold startup, runtime memory, API/database latency, or production performance.

## Workstream status

| Workstream | Status | Remaining evidence or source |
|---|---|---|
| Ten themes and account/tenant/branch preferences | Implemented in source; frontend unit verified | Approved PostgreSQL migration/RLS/API tests, offline sync, full theme-surface and browser qualification |
| Branding and logo | Built-in colors and three marks implemented | Custom logo upload is unavailable; branding controls need a full settings page and broader browser checks |
| Animations | Modes and reduced-motion policy implemented; frontend unit verified | Full chart/metric/success/loading coverage, real-browser accessibility and low-spec qualification |
| Performance | Build bundle/time evidence recorded | Cold/warm startup, memory, API/query latency and large-list profiling not performed |
| Windows installer | Not implemented | No installer source project or `candle.exe`, `light.exe`, or `ISCC.exe` was available. Prerequisite, service, database, upgrade, repair, uninstall and data-preservation workflows need a reviewed packager/deployment contract and isolated execution tests. No permanent service was installed. |
| Secure updates | Manifest validator source implemented | xUnit execution, production trust-anchor custody, authenticated acquisition, package install, rollback and release qualification |

## Preserved gates and next steps

All Phase 12/PostgreSQL, forced RLS, backup/restore/key custody, accounting, hardware/vendor, automatic device synchronization/readback, standalone access, offline staff authentication, disconnected financial posting, installer and secure-update blockers remain in `docs/RELEASE_BLOCKERS.md`.

Next: review and commit only the intended appearance, animation, manifest-validation, test and Phase 13 continuity files. Then use normal Visual Studio 2026 Developer PowerShell to execute current-source backend xUnit. Continue the dedicated settings page, full animation coverage, approved database qualification, and installer/update integration only with the required packaging and signing contracts. Do not claim commercial readiness.

## Platform appearance response follow-up

The platform appearance endpoint returns account-level theme and animation preferences without gym-only branding fields. Shared frontend hydration now safely defaults omitted branding colors and applies only recognized animation modes. A regression test uses the platform response shape. Gym Web passed 39/39 and SuperAdmin passed 24/24; both production builds, both app ESLint checks, and shared frontend ESLint passed. `git diff --check` passed. Source checkpoint: `c1a8165b4590d9270b7f7bf9307ab635067d975c`. This frontend-only change provides no new backend xUnit or database evidence.

## Prompt 70 source increment

### Appearance and UX

Added a dedicated Appearance page in both Gym Web and SuperAdmin. It reuses the existing ten semantic-token themes, live preview/apply, account reset, animation modes, and authorized gym/branch color and built-in logo controls. Frontend tests verify the page route, accessible heading/current navigation state and all ten theme choices in both portals. The page explicitly explains that offline changes are device-local. Account preferences persist through the existing authenticated cloud API when online, but offline changes are not synchronized to another computer: no offline appearance command/outbox contract exists. PostgreSQL persistence, RLS and cross-tenant qualification remain unverified.

### Performance and responsiveness

Member directory and finance member lookup now debounce search query-key changes by 220 ms and cancel stale timers. A fake-timer regression covers the behavior. Frontend builds processed 3,438 modules each; main JavaScript was 468.10 kB raw / 155.16 kB gzip in Gym Web and 468.11 kB / 155.16 kB gzip in SuperAdmin. Vite build phases took 0.749 s and 0.830 s. These are build and unit-test observations only. No cold/warm startup, runtime-memory, database/query, real API, attendance/payment workflow or large dataset measurements were made.

### Signed update staging foundation

Added `Gymvoryn.Application/Updates/SignedUpdateStager.cs` and synthetic tests. Staging requires HTTPS, bounds and checks the response, rejects a changed final URI, validates the existing signed manifest with deployment-provided trust keys, writes to a same-directory temporary file, flushes, and atomically publishes a content-addressed package after length/hash verification. Reparse paths/target files are rejected; partial artifacts are cleaned. A default transport factory disables automatic redirects while retaining platform certificate validation, and requires a bounded timeout. The stager never executes or installs a package. No authenticated update feed, production key, installer integration, health check or rollback exists. The tests compiled but VSTest stalled before discovery; they are not counted as executed passes.

### Installer and verification limits

Installer review found no WiX, Inno Setup or NSIS authoring project/tool/package cache and no reviewed deployment contract for database credentials or service ownership. `msiexec.exe` is not an authoring tool. No installer or permanent service was created.

Gym Web: **41/41** and SuperAdmin: **26/26** passed. Both React production builds and both ESLint checks passed; shared frontend ESLint passed. Full `Gymvoryn.slnx` Release build succeeded with **0 errors and 5 NU1900** warnings from unavailable NuGet advisory metadata. Backend xUnit attempt stalled before discovery/results, **0 cases counted**. No PostgreSQL migration, RLS, API persistence, installer, update install/rollback, production browser workflow or runtime performance qualification was performed.

Keep all inherited Phase 12, PostgreSQL, backup/recovery, accounting, device/hardware, automatic member data push/readback, standalone access, offline staff authentication, disconnected financial posting and security gates open. Phase 13 remains partial and is not commercial release qualification.

Source checkpoint: `ab81a1664446e351e5778ce6c5ce2462d89cd8c2` (`Add Phase 13 appearance and update staging`). A follow-up continuity commit records that checkpoint and does not change source. Unrelated launch/report modifications and private untracked files remain uncommitted.

## Prompt 71 — Installer authoring and Windows test-fixture correction

Checkpoint: `f2f45907f02136cf59c4a6a202394c00d2b00ffa` (`Add WiX test installer authoring and fix Windows reparse test`).

The failed test fixture was corrected by separating HTTPS rejection and reparse-path rejection. The HTTPS test asserts no transport call occurs. Reparse coverage uses a temporary Windows junction and is dynamically marked skipped with a reason if junction creation is unavailable. The ordinary-user junction probe succeeded in this environment. The focused current-source xUnit run still did not return discovery or test results, so the corrected test is compiled but not xUnit-verified here.

The test project Release build succeeded with 0 errors and 5 NU1900 advisory-feed warnings. A full solution Release build with `--no-restore` succeeded with 0 warnings and 0 errors. Gym Web 41/41 and SuperAdmin 26/26 passed; both production builds and app ESLint checks passed. These results are current-worktree results; the owner’s 371 discovered / 327 passed / 1 failed / 43 skipped run was against pre-fix `4f4ee51` and is recorded only as historical evidence.

WiX 7.0.1 source and a packaging script now exist. The script requires explicit EULA intent, an owner-set fee state, an approved product-license RTF and loopback HTTPS origin, then publishes self-contained apps and builds an unsigned test MSI. WiX packages were not restored and no MSI was built/opened/installed. The service registrations are deliberately disabled because protected database/TLS configuration and migration ownership are not solved. Existing data outside Program Files is not deleted by this authoring, but install/upgrade/repair/uninstall and rollback still require isolated VM qualification. The source validation script was denied by the current PowerShell execution policy; no policy change was made. XML and PowerShell AST parsing passed.

The signed update stager remains unwired. There is no authenticated discovery, trusted production signing key, installer handoff, backup/health lifecycle, or rollback. Performance has not been benchmarked at runtime. Preserve all inherited Phase 12, PostgreSQL, backup/recovery, accounting, hardware, device synchronization, offline, financial and security release gates.

## Prompt 72 — MSI version validation and qualification preparation

Source checkpoint: `9e5ef2c0f1da65b9488bbb91160fbed168519ef2` (`Enforce Windows Installer version limits`). The installer script now rejects major/minor values over 255, build values over 65535, malformed versions and values that overflow parsing. A source-derived PowerShell validator was parsed and invoked against valid and invalid boundary examples; these are direct script-logic checks, not xUnit or MSI build results.

Created `docs/operations/PHASE13_QUALIFICATION.md` as the consolidated repeatable procedure. It requires owner-controlled WiX v7 EULA/fee decisions and an approved product license, approved isolated PostgreSQL/browser/VM prerequisites, and clearly separates source/unit checks from deployment qualification.

Remaining missing functionality is source-level: installer still does not initialize protected DB/TLS/migration/service-profile configuration; secure update is not connected to authenticated discovery, an installer handoff, backup/service/health lifecycle or rollback; appearance prefs have no authenticated account-aware offline sync contract. Existing sync projects tenant installation state, so account preference reuse would cross an authorization boundary. Runtime performance has not been measured because no approved DB/browser harness exists. No production readiness claim is made.

Official WiX terms were checked on 2027-01-01: v7 EULA acceptance (`wix7`) is required before building even for fee-exempt organizations; the fee condition concerns revenue-generating binary use with at least US$10,000 annual gross revenue, and the official FAQ says existing paid maintainer support/maintenance is exempt. See [official EULA/fee terms](https://docs.firegiant.com/wix/osmf/) and [official FAQ](https://docs.firegiant.com/wix/osmf/faq/). Owner must decide applicability and perform acceptance; no agreement or payment was made here.

## Prompt 73 — performance test source and operational gaps

Source checkpoint `c11678605b5af151cce1c63ab817208577d42a4e` adds a deterministic 24,000-row attendance analytics microbenchmark with three warmups, nine timed runs, median elapsed time and allocation output. Output is emitted through xUnit detailed logging; correctness checks are outside the measurements. The test project and full solution Release build compiled with 0 warnings/errors. A focused xUnit attempt stalled before completion, so no timing or xUnit pass is reported. External command is recorded in `docs/roadmap/CURRENT_TASK.md`.

Prompt 73 source review did not find a secure existing contract for installer database/TLS/service identity bootstrap or account-bound offline appearance synchronization. The update service remains staging-only. These are missing source integrations, not merely untested features. No PostgreSQL, Windows services, TLS trust, MSI, or update was provisioned or executed.

## Prompt 74 source increment (base `3d4ffae`)

Appearance sync now has a browser-side pending queue keyed by deployment realm, tenant and account. It carries only theme and animation preferences with the base account version. After a successful account-scoped appearance read, replay checks exact authenticated identity and optimistic version, uses the authorized account endpoint, and clears the queue only after a newer version is returned. Account-switch validation runs after token renewal. Local installation sessions neither enqueue nor replay cloud preferences. Queue storage remains local browser storage; server API/database behavior and RLS have not been exercised.

The updater now has an explicit state-machine contract with discovery, package verification, pre-upgrade backup, service stop, installer handoff, health check, application-only rollback and compatibility rejection for unsafe database rollback. A local-only, opt-in `ProtectedFileUpdateLifecycleStore` encrypts bounded journal records using the application Data Protection provider, writes via same-directory atomic moves, and uses an exclusive file handle to coordinate single-host leases/CAS. It rejects record tampering, unsafe paths and reparse ancestors. Runtime setup requires existing local journal/key-ring directories and a pinned private-key certificate in the CurrentUser certificate store of the executing service identity; no key or directory is created automatically. `Updates:LifecycleSharedKeyRing=true` is rejected because shared file lease semantics are not qualified. Durable key recovery, certificate rotation under service identity, and multi-host operation are unverified. The store is registered only when all explicit config is present. No hosted updater is wired and no concrete discovery, backup, installer, service, health or rollback adapter is supplied; therefore update application is not operational.

Bootstrap source provides validation-only default mode, explicit apply confirmation, staging, refusal to replace an existing install, and fake operator rollback scenarios. The concrete deployment operator refuses Apply until protected database config, trusted TLS provisioning and authorized migration providers exist. No machine settings, accounts, services, ACLs, certificates or databases were modified. The current MSI remains disabled and uses LocalService. Existing installation keys are current-user CNG keys with non-exportable policy; identity changes require authorized enrollment under the eventual identity, never export/copy. Windows service identity and shared API/worker key access remain an unresolved design requirement.

### Prompt 74 verification

- Gym Web Vitest: 43 passed, 0 failed.
- SuperAdmin Vitest: 28 passed, 0 failed.
- Both React TypeScript production builds passed; both app ESLint checks passed. Each Vite build transformed 3,439 modules; build phases were 1.44 s (Web) and 1.50 s (SuperAdmin). These are frontend build observations, not runtime performance benchmarks.
- Backend test-project Release build: 0 warnings, 0 errors.
- Focused backend VSTest matched one test assembly then returned no discovery/results; it was interrupted after about 25 seconds, exit 1. 0 xUnit tests executed or counted. Synthetic updater/store tests compile but are not xUnit-verified.
- Full solution Release build: failed to resolve `Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494` for the two `.esproj` projects because the SDK package was not available in configured sources and the NuGet service index could not be reached. Other .NET projects, including the backend test project, compiled in that attempt.
- `git diff --check` passed (line-ending conversion warnings only). The bootstrap PowerShell test script was not executed under the existing execution policy. No permission or security changes were made.
- No PostgreSQL, MSI, Windows service, updater, TLS, signing, browser-authenticated, or physical-device test was performed. A direct temporary console benchmark (separate from xUnit) ran the existing synthetic 24,000-fact attendance aggregator workload with 3 warmups and 9 samples: median 5.110 ms; median current-thread allocations 5,118,112 bytes. This does not measure API/database/startup/browser or production-scale performance.

Keep the installation bootstrap, dedicated service identity/CNG enrollment, hosted updater integration, trust-root/signing, production backup/restore, database/RLS, offline staff, financial, hardware and device synchronization blockers open.

## Prompt 75 continuation

`ConfiguredUpdateAdapters.cs` adds a bounded HTTPS update-feed reader and an adapter over `SignedUpdateStager`. The feed transport defaults to normal platform TLS validation, rejects redirects, bounds the response, and requires the package URI to match the configured origin. The stager adapter validates the configured origin, uses the existing signed-manifest verifier, publishes through the existing content-addressed staging path, and revalidates package signature/integrity/path before it can be returned to the lifecycle. Synthetic regression tests were added for feed acceptance, redirect/foreign-origin rejection, signed staging and tamper detection. These tests compile but are not xUnit-verified.

The adapters are intentionally not registered or run by a hosted updater. The store now exposes bounded nonterminal-operation enumeration, but no restart-resume runner consumes it. There are no concrete backup verification, Windows service coordination, privileged MSI handoff, health check, or rollback compatibility providers. Authenticated deployment feed/credential/trust provisioning and production signing are absent. Wiring an incomplete runner would risk executing an update without those controls.

The existing bootstrap cannot safely make live installation changes from the current contracts. WiX config installs two disabled services as shared LocalService. Local API activation creates a non-exportable CurrentUser CNG installation key; Device Worker opens that same key under its process identity. Moving services to separate virtual accounts without redesigning key access or performing authorized re-enrollment would break sync signing. Protected database configuration, TLS/certificate handling, migration identity and service health/recovery providers are absent. No live account, ACL, certificate, database or service was changed.

Using the verified user NuGet cache in a process-scoped `NUGET_PACKAGES` setting resolved the JavaScript SDK probe. Full `Gymvoryn.slnx` Release build passed with 0 warnings and 0 errors. Focused updater xUnit still matched one test assembly and emitted no results before bounded interruption (0 cases executed). Frontend evidence remains Web 43/43 and SuperAdmin 28/28 from the unchanged frontend source; production builds and ESLint passed.

Bench.exe diagnostic review found no matching binary, dump or crash log in workspace/TEMP. Five generic Windows Application Error/WER events in the bounded date window involved `dotnet.exe` or unrelated `FalconAttendance.Api.exe`; none named Bench.exe. Exception code `0xe0434352` is insufficient to determine the cause. The separate direct synthetic aggregation benchmark remains 5.110 ms median / 5,118,112 bytes median allocation for 24,000 facts, 3 warmups and 9 samples. No broad runtime benchmark is claimed.

## Prompt 76 integration update

The previous foundation gaps now have a connected hosted update execution path: opt-in runtime wiring, authenticated HTTPS discovery, the existing signature-validating package stager, single-host protected journal, bounded restart recovery and synthetic worker tests. The Local API passes configuration into the identity host. Package execution remains gated on separately registered qualified backup, service lifecycle, MSI handoff, health and rollback providers; those providers are not present, so normal installation leaves the worker disabled. No unsigned or unverified package can be passed to the lifecycle.

The test project now declares `IsTestProject=true`. Before this correction, `dotnet test` could exit zero while MSBuild explicitly skipped tests. With the correction, the project and tests build, but VSTest again stalls after matching the test assembly and before discovery/results in the sandbox. Do not count those xUnit cases. The full solution Release build passed with 0 warnings and 0 errors. No test, installer, service or updater execution is claimed.

A managed benchmark exception wrapper was added and existing synthetic attendance aggregation benchmark now emits structured diagnostics. No `Bench.exe` source or matching crash evidence was found and no `Bench.exe` was launched; its prior exception remains unexplained. No new performance measurements are claimed.

## Prompt 77 owner baseline and current-source correction

Owner reported on checkpoint `9b78051`: 394 discovered, 343 passed, 8 failed, 43 skipped. The 43 skipped are separate from passes. Six updater lifecycle tests failed because their synthetic backup timestamp was a fixed noon while `TimeProvider.System` was earlier; production correctly rejects future backup verification. The fixture now uses a fixed test clock and a separate regression preserves future-backup rejection. The mismatch fixture now uses a different hash. The attendance benchmark had only 18 observed hour groups because its confirmed flag excluded `i % 24` hours divisible by 4. The aggregation contract now emits stable 24/7/168 axes including zeros. Journal reparse validation uses the ordinary-user junction helper and an explicit conditional skip attribute.

Bootstrap source now reads protected, versioned runtime/setup credentials in Windows-service mode, uses current-user DPAPI for the pre-provisioned Data Protection key ring, validates certificate fingerprint/private-key availability, and configures loopback-only HTTPS. It refuses absent/tampered configuration and does not run migrations or mutate services/accounts/certificates/ACLs.

Current-source full Release build: succeeded, 0 warnings and 0 errors. PowerShell AST parsing and `git diff --check` passed. Focused VSTest matched the test assembly then stalled before discovery/results; interrupted after 20 seconds. No current xUnit results are claimed. Changes compile but are not test-verified. The owner must rerun the corrected source in normal Developer PowerShell.

Operational limitations remain: MSI service account still LocalService and services disabled; no protected-config provisioning UI/CLI, dedicated-account/key reenrollment, migration runner, concrete update backup/service/MSI/health/rollback providers, live service readiness, installer recovery or isolated install/update qualification. No machine operations were run. No commercial-readiness claim is made.

### Prompt 77 current-source addendum

`ProtectedLocalDeploymentConfigurationProvider` now reads and writes bounded authenticated Data Protection payloads with separate runtime and setup database roles. Local API service mode requires pre-provisioned protected config and a DPAPI key ring, validates an installed TLS certificate fingerprint/private-key access, rejects configured non-TLS listeners, and binds HTTPS to loopback. `AuthorizedLocalMigrationRunner` and the three-flag Local API command use the protected setup role and do not start the web host. The migration path is explicit source, not executed or installer-integrated; it does not establish backup safety or database qualification.

Current Release build: passed, 0 warnings/0 errors. Current focused and full backend test attempts each matched the test DLL and stalled before discovery/results, then were interrupted (0 cases executed/reported in either run). Therefore the owner's 394/343/8/43 run at `9b78051` remains the last actual xUnit result and does not verify these changes. The PowerShell files received parser-only validation. No machine or database operation was performed.

The eight baseline failures have source/fixture corrections, including an additional future-backup rejection regression and attendance zero-grid coverage. They remain unconfirmed until the owner runs the exact committed source in normal Developer PowerShell.

Checkpoint: `1d32efa26fc9a769811f1525eed6e61e2976b0d6` (`Harden local deployment bootstrap and fix regressions`). This commit contains the current-source Prompt 77 test-fixture corrections, protected config/migration source, and validation record. It does not establish xUnit results or live deployment qualification.

## Prompt 78 � hosted recovery race and installer boundary

Owner xUnit result at `881af49`: 401 discovered, 357 passed, 1 failed, 43 PostgreSQL-dependent skipped. The one failure at `UpdateLifecycleTests.cs:165` was a test race: it asserted immediately after `BackgroundService.StartAsync`, which does not await completion of the async worker's first poll. A persisted Staged operation is eligible for recovery with no fresh feed offer. `UpdateLifecycleWorker` resumes and validates that record before attempting discovery; a discovery `IOException` is caught after recovery. The test now awaits a completion signal plus the observed discovery failure with a five-second bound and asserts one verified-backup call and one installer handoff.

The updated test project and full Release solution both built with 0 warnings and 0 errors. Focused and full backend xUnit attempts matched the test assembly but stalled before discovery/results and were interrupted; current executed/pass/fail/skip counts are unavailable, and 0 current cases were counted.

Installer review found no safe service-account integration contract already present. MSI source and validator require disabled LocalService services; the bootstrap's real deployment operator refuses Apply. Enabling an arbitrary local account or gMSA requires owner-selected identity semantics, safe credential provisioning, authorized installation-key enrollment under that identity, and tested ACL/key access. A verified backup/recovery gate, authorized schema migration, service readiness and install rollback also remain open. No machine or database actions occurred.

## Prompt 80 � dedicated service identity

Added source for an explicit, elevated, opt-in local account provisioning flow. It uses `NetUserAdd`/SCM/LSA directly, generates an internal random password, limits service changes to `GymvorynLocalApi` and `GymvorynDeviceWorker`, leaves their disabled start type unchanged, loads the target profile and self-tests DPAPI protection, verifies privileged-group absence and required service/deny logon rights, and uses a temporary LSA-protected retry credential so a partial two-service change can be retried without resetting the profile password. Failure recovery attempts to restore the exact initial built-in service identity. External account validation is read-only and requires both services to already use the same dedicated local account.

The installer bootstrap has an explicit confirmed invocation with no secret arguments. Both service processes check their configured identity before starting. Existing activation remains the non-exportable CNG enrollment path; it is not run by the bootstrap and has not been qualified under this identity. Full Release build passed (0 warnings/errors), PowerShell AST validation passed, and `git diff --check` passed. Focused xUnit stalled before discovery, so no new test case is counted.

This is source implementation only. No live machine change occurred. The installer still needs protected DB/TLS provisioning, pre-migration backup, separate migration execution, service readiness and complete failure/data recovery integration. MSI packaging, profile/key ACL validation, actual account/service execution, activation/re-enrollment, and customer-data preservation remain blockers.

## Prompt 81 � connected configuration and migration gate

The Local API's confirmed provisioning command now securely collects two database connection strings and the 64-hex activation operator code through hidden console input. It accepts a separate explicit HTTPS cloud origin and TLS SHA-256 fingerprint. `LocalServiceIdentityProvisioner` opens the protected service profile under the final account (or current account if already running there), verifies role connections, runs restricted role-claim checks, then calls `ProvisionTrustedAndSave`. That validates the installed machine cert's private key, validity, server-auth EKU, `localhost` and loopback IP SANs, trusted Windows chain and revocation at setup. It encrypts settings with the account DPAPI protector, verifies the staged file, atomically publishes under the service profile and clears the pending LSA-protected provisioning secret only after success. Local API consumes protected connection strings and activation values in service mode and uses profile-local config/key-ring defaults. The existing activation endpoint generates the non-exportable current-user CNG key when called by Local API under the final identity; actual first-run activation remains unverified.

Migration safety source adds a fresh verified backup gate requiring installation scope, correct pre-upgrade/safety purpose, authenticated artifact, full-database format/category coverage and age bounds. Current real backup exporters are branch-scoped or partial, so the Local API migration command now fails closed before any SQL action. This protects existing data but means initial migration and upgrade cannot yet complete. Bootstrap `Apply` remains refusal-only; post-MSI identity/config provisioning is separate and leaves both services disabled. The existing readiness endpoint is available after eventual authorized startup.

Full Release solution build passed with 0 warnings/errors. Config/TLS/migration test sources compiled. Focused xUnit stalled before discovery; no cases are counted. PowerShell AST parsed; `Test-Bootstrap.ps1` was denied by execution policy and the policy was not modified. No machine, DB, certificate, migration, service or user data was touched.

## Prompt 82 — backup source and migration gate increment

Source adds the complete-format PostgreSQL custom dump contract (`postgres-custom-full-v1`), extension metadata check, full isolated restore path, catalog-only fresh/existing preflight, and migration composition. Existing or ambiguous state must publish and pass encrypted owner-scoped verification immediately before migration. Only an inventory proven empty may migrate without a data backup. Incomplete backups or preflight errors stop before schema changes.

Verification: `dotnet build Gymvoryn.Tests/Gymvoryn.Tests.csproj -c Release --no-restore` succeeded with 0 warnings/errors. Focused VSTest matched the test assembly but did not discover/report tests within 30 seconds; interrupted, so zero xUnit results are claimed. Full `.slnx` Release build reached all .NET projects (including Local API and test project) but failed in the Web/SuperAdmin project load with two NuGet service-index warnings and three errors resolving `Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494`. No PostgreSQL, backup, restore, migration, activation, service startup, or MSI operation was executed.

The workflow is not yet registered in the Local API command or MSI bootstrap and remains fail-closed. Protected provisioning still lacks the backup-reader passfile/role connection, tool binary digests, installation owner binding and recovery-key/storage settings. Full DB restore, forced-RLS backup access, external media, migration safety under actual data, service readiness/recovery, and first-run activation remain unqualified. Do not remove these release blockers.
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
## Prompt 83 — Installation-wide backup integration source increment

From source HEAD `4f8069c`, the Local API deployment path now loads the configured separate backup connection, local storage location, PostgreSQL 17 utility directory and pinned hashes from the authenticated protected configuration. The provider creates a temporary process-scoped passfile under the existing restricted service profile and validates tool path, version and digest before each PostgreSQL utility call. A service-identity DPAPI recovery key ring is provisioned/opened and preserves prior key IDs on rotation.

A new local-only migration plus an idempotent setup-role preflight adds SELECT coverage for the dedicated `gym_backup_reader` over every public table/sequence. Forced RLS remains forced. Only this non-runtime reader receives a SELECT-only policy; the normal `gym_local` tenant policy is unchanged. Role/database/schema rights, role memberships, table writes, unforced RLS, conflicting policies and inaccessible large objects fail closed. Existing-install migration and the updater's backup gate use the existing full encrypted provider. Both now route through `BackupRunner` with protected catalog records, so backup artifacts can participate in retention and isolated restore lookup.

Release solution build: passed with 0 warnings and 0 errors. Gymvoryn.Tests project build: passed with 0 warnings/errors. Local API project build: passed with 0 warnings/errors. Git whitespace check: passed. A focused xUnit run matched one assembly, then VSTest could not connect to testhost within the bounded 10-second setting and aborted before discovery; executed/passed/failed counts are unavailable (none reported by VSTest). `PostgresTests`, `pg_dump`, `pg_restore`, real restore, migration, service, activation and MSI operations were not executed.

The source increments do not qualify complete installation recovery. A protected recovery-stage database credential/passfile and installed isolated restore orchestrator are still missing; migration safety verifies an encrypted complete artifact, not a real restore. A role able to read legacy large objects must be safely provisioned or backup remains blocked. Bootstrap/MSI service lifecycle/readiness and customer-data-preserving rollback remain external qualification work. Do not claim commercial readiness.
Prompt 83 local source checkpoint: `efbaac0` (`Connect installation backups to local migrations`). The checkpoint is local only. It contains the restricted backup reader/RLS integration and its source/tests; qualification boundaries above remain unchanged.
## Prompt 84 installation workflow integration (current source)

Source added a protected `gym_recovery_stage` credential field and verifier, an encrypted backup restore verification coordinator over `RestoreEngine`, an explicit first-run activation operator CLI, and bootstrap state journaling/recovery. Restore staging checks the pre-provisioned loopback TLS PostgreSQL 17 database is empty, restores into that isolated stage, and validates installation binding, migration marker, extension set and forced RLS. Staging has no cutover. Activation requires interactive confirmation and delegates non-exportable CNG binding to the service-hosted Local API.

Evidence: full solution Release build passed with 0 warnings and 0 errors. PowerShell AST parser passed. Focused xUnit did not produce discovery/results and was interrupted; there are no xUnit results for this working source. No live operations, service start, database migration, backup/restore, activation, MSI or updater were run.

Limitations: existing-database migration now requires a restore-verification callback and fails closed without it, but the production Local API/MSI does not yet wire the restore coordinator into that callback; stage free-space evidence is caller-supplied; `GymvorynDeploymentOperator` remains fail-closed and lacks concrete service start/health. Therefore existing-database migration, installation completion and updater handoff are not operationally integrated. Keep all deployment/recovery qualification blockers open.
## Prompt 85 integration delta

Local API migration now requires successful stage restore evidence for the exact backup and migration operation before migrating an existing database. Stage capacity is measured from the actual PostgreSQL data volume, with default tablespace and reparse checks. New synthetic tests cover binding and fail-closed paths; test execution remains unverified because sandbox VSTest did not reach discovery. Full solution Release build passed with 0 warnings/errors. PostgreSQL, Windows service, activation, MSI and updater integration remain unqualified.