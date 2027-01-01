# Phase 13 — appearance, performance, installer and updates

**Authorization:** Prompt 68 authorized Phase 13 after Phase 12 source closeout. Prompt 69 explicitly continues Phase 13 across appearance, animation/UX, performance, Windows installer, and secure update workstreams.

**Current checkpoint:** `ab81a1664446e351e5778ce6c5ce2462d89cd8c2` (`ab81a16`). This document is the durable acceptance baseline; implementation notes distinguish source, frontend tests, database evidence, and deployment qualification.

## Status vocabulary

- **Implemented:** source exists, but this label alone does not imply qualification.
- **Unit verified:** relevant automated unit/UI tests executed on the stated source.
- **Database verified:** executed against an approved isolated database.
- **Partially implemented:** some behavior exists; named requirements remain.
- **Externally blocked:** source or qualification depends on an unavailable owner-controlled tool, database, certificate, or deployment contract.
- **Not implemented:** no product implementation exists.

## A. Premium themes and personalization

- [x] Implement all ten selectable themes: Midnight Gold, Ocean Blue, Emerald Fitness, Crimson Power, Royal Purple, Cyber Neon, Arctic White, Luxury Rose, Titanium Gray, Sunset Orange.
- [x] Preserve light, dark, and system modes and semantic design tokens.
- [x] Implement preference order: account, branch, tenant, system.
- [x] Persist cloud gym account, tenant, and branch theme preferences in source.
- [x] Persist SuperAdmin account appearance separately from tenant branding.
- [x] Add optimistic versions, ownership references, restricted API routes, tenant RLS and forced RLS in migration source.
- [x] Allow authorized tenant/branch semantic colors and tenant selection of the existing built-in logo marks: monogram, mountain, strength.
- [x] Add live theme preview, application, reset/inheritance actions and preference-source labels.
- [x] Add account animation mode persistence for Disabled, Minimal, Smooth, Premium; local mode uses a device-local fallback.
- [x] Use account/tenant/branch scoped non-secret browser cache for offline appearance rendering and clear inherited inline branding when scope changes.
- [x] Platform appearance remains independent of gym branding.
- [ ] Execute migration and API persistence, optimistic concurrency, tenant isolation, account ownership and forced-RLS tests against approved isolated PostgreSQL.
- [ ] Synchronize offline appearance changes through the existing offline-first protocol. Browser cache is not synchronization.
- [x] Add a dedicated full Appearance and Personalization page in gym and SuperAdmin workspaces with a responsive theme gallery, preview, account reset, animation controls, and permission-gated tenant/branch branding controls.
- [ ] If custom uploaded logos are required, define and qualify an authorized bounded asset-storage contract. Current product uses only built-in logo marks.
- [ ] Audit token application to every chart, table, form, dialog, navigation surface and page; complete responsive, keyboard, screen reader, focus and contrast browser checks.

## B. Animation and UX

- [x] Support Disabled, Minimal, Smooth and Premium motion modes.
- [x] Respect `prefers-reduced-motion`; reduced motion overrides Premium.
- [x] Use existing motion dependencies and local assets.
- [x] Animate existing login, menu/dialog, and workspace transition surfaces without delaying action execution.
- [ ] Finish/verify coverage for dashboard-card entrances, counters, all charts, skeletons, notification and success confirmations for payments, member registration and attendance.
- [ ] Qualify responsive navigation, forms, loading/error/empty states and accessibility on supported Windows screen sizes and low-spec hardware.
- [ ] Verify all motion modes in a real browser and confirm keyboard/focus behavior.

## C. Performance

- [ ] Measure cold and warm startup, process memory, API latency, database query plans and large-list rendering on documented hardware/data sizes.
- [ ] Optimize only measured bottlenecks; add regression limits where stable and representative.
- [ ] Record actual frontend build and bundle sizes as build-output evidence, not as runtime-performance claims.
- [x] Debounce member directory and finance member-name searches (220 ms) while preserving immediate input feedback; a fake-timer regression verifies stale query keys are canceled.

## D. Windows installer

- [ ] Select and review an installer authoring tool and signing/distribution chain. No installer project or packager was found in the repository during Prompt 69 review.
- [ ] Implement documented prerequisite checks for supported Windows/.NET/database requirements.
- [ ] Implement secure install paths, service identity/configuration and least-privilege service setup without weakening Windows security.
- [ ] Implement protected database configuration without plaintext credentials in logs, command history, registry values or installer output.
- [ ] Implement signed install/update packages, compatible upgrade checks, repair and uninstall.
- [ ] Preserve customer database, attachments, configuration and backups through upgrade, repair, rollback and uninstall; never remove data by default.
- [ ] Build and execute install/upgrade/repair/uninstall tests in an isolated Windows environment. Do not install permanent services during development without owner approval.

## E. Secure updates

- [x] Add source-only signed manifest validation using deployment-supplied trusted DER public keys, RSA-PSS/SHA-256, version/platform/expiry checks, package length and streaming SHA-256 checks, bounded input, and cancellation.
- [x] Reject untrusted/unsigned, altered, incompatible, expired, oversized, truncated and digest-mismatched packages in test source.
- [ ] Execute backend xUnit tests for the validator on current source; latest bounded sandbox attempt stalled before discovery.
- [ ] Provision/review production signing identity and trust-anchor rotation/revocation procedures. No production key is embedded or supplied.
- [ ] Integrate validation into authenticated package acquisition and installation.
- [x] Add bounded HTTPS package staging source that checks manifest signature/version/platform/expiry and streaming package hash/length before same-directory atomic, content-addressed publication; rejects non-HTTPS/redirect outcomes and cleans partial files.
- [ ] Implement atomic upgrade, health verification, safe rollback and recovery behavior; no package install or rollback code currently exists.
- [ ] Qualify signed package handling and key rotation in an isolated release environment.

## Verification snapshot for Prompt 69

- Gym Web: **39 passed, 0 failed** (Vitest, current frontend source).
- SuperAdmin: **24 passed, 0 failed** (Vitest, current frontend source).
- Full solution Release build: **0 errors, 5 NU1900 warnings** (NuGet advisory service-index connectivity; packages were not newly restored).
- Both frontend production builds and both ESLint checks passed before the latest account-animation/cache hardening and must be rerun after that final edit.
- Backend xUnit: one test assembly matched, then no discovery or result arrived in the bounded attempt; interrupted with exit 1. **0 executed/results counted**.
- PostgreSQL migration/RLS/API tests: **not executed**; no approved isolated PostgreSQL environment was available.
- No installer package was built or installed. No real signed update package, production trust anchor, update installation, rollback, or key-rotation test exists.

### Follow-up appearance contract regression

- [x] Platform appearance hydration tolerates the platform API's account-only response without gym tenant/branch color or logo fields.
- [x] Frontend fixture represents the distinct platform response and protects against treating omitted gym branding as an error.
- [x] Gym Web 39/39 and SuperAdmin 24/24 passed; both production builds and app ESLint checks plus shared frontend ESLint passed on this UI-only follow-up.
- [ ] Backend xUnit, PostgreSQL migration/RLS and persistent API behavior are not verified by this frontend regression.

## Release gates retained

Keep all Phase 12 reporting, PostgreSQL/RLS, backup/restore, accounting, worker identity/key custody, hardware/device integration, automatic member-data push/readback, standalone access, offline authentication, disconnected financial posting, installer and update blockers until their own evidence is recorded. Phase 13 appearance source does not close any of these inherited gates.

## Prompt 70 current-source status

- [x] Dedicated Appearance page is available from both workspaces. Ten themes, live preview, account reset, animation modes and existing tenant/branch color/logo controls are reused. Frontend regression checks the page and all ten theme choices in both portals.
- [ ] Offline account preference synchronization is unavailable; only the last scoped appearance cache is used offline. No local-to-cloud appearance outbox or synchronization contract exists, and local staff authentication boundaries must not be weakened.
- [x] Added bounded member and finance search debounce. This reduces query-key churn after typing; it does not establish database query-plan or API latency performance.
- [x] Added signed package staging after HTTPS download using the existing injected-key manifest validator, bounded length/hash checks, redirect outcome rejection, protected pre-provisioned directory checks, temp cleanup and atomic content-addressed publication. Stager test source exists, but VSTest did not return discovery/results, so those tests are not counted as passed.
- [ ] Update lifecycle remains incomplete: no authenticated manifest source/configuration, production trust anchor/signing custody, updater host integration, installer execution, health check, or rollback implementation exists. The stager exposes a default `HttpClient` factory with redirects disabled and platform certificate validation; production use remains unconfigured/unqualified.
- [ ] Installer remains externally blocked: no WiX/Inno Setup/NSIS authoring project, tool, or cached package is available; the application has no reviewed installer/service deployment contract. No services or tooling were installed.
- [ ] Runtime startup/memory/API/database query measurements remain unavailable. Current frontend observations: Gym Web/SuperAdmin tests 41/41 and 26/26; Vite transformed 3,438 modules; main bundle approximately 468.1 kB raw / 155.16 kB gzip; build phases approximately 0.75/0.83 seconds. These are build/test observations only.
- [x] Current-source .NET solution Release build succeeded with 0 errors and 5 NU1900 vulnerability-index connectivity warnings. It compiled the update stager and test project; backend xUnit remains unverified (no discovered/executed results).
- [x] Both app ESLint checks and shared frontend ESLint passed. Both React production builds passed.

## Prompt 71 source checkpoint (`f2f4590`)

- **Installer authoring: Partially implemented.** Added WiX 7.0.1 per-machine x64 MSI source, wizard, major-upgrade authoring, shortcuts, self-contained app/worker package inputs, source validation and reproducible test-package script. Package registers Local API and Device Worker disabled under LocalService. Database/TLS secret provisioning, migration setup, operational readiness, service identity/key access, production signing and rollback are not implemented/qualified. No MSI was built or installed.
- **WiX tool approval: Externally gated.** The tool was not installed. The EULA `wix7` was not accepted and fee coverage/exemption was not assumed. The owner must review the official terms and approve the relevant command documented in `installer/README.md`. An approved product RTF is also an input.
- **Windows reparse regression: Source fixed; xUnit unverified.** HTTPS request rejection and junction protection are separate tests. If the test account cannot create a junction, the reparse test gets a visible skip reason, so protection is not silently passed. Current focused VSTest stalled before discovery/results.
- **Performance:** no new runtime benchmark. Existing test/build-time observations and debounce evidence are not startup, memory, API, database or workflow latency qualification.
- **Secure updates:** signed staging still is not integrated with an authenticated feed, installer, backup/health gate or rollback. Unsigned updates remain prohibited.

## Prompt 72 follow-up (`9e5ef2c`)

- [x] Installer MSI version argument now enforces major/minor 0–255 and build 0–65535. PowerShell AST and boundary checks passed; MSI compilation/install did not run.
- [ ] Working deployment installer is still incomplete: protected DB/TLS configuration, distinct migration setup, service profile/key access, operational service enablement/readiness and isolated upgrade/repair/uninstall/data-preservation qualification are missing. WiX v7 EULA/fee/product-license decisions are owner-gated.
- [ ] Secure updater remains staging-only; authenticated discovery, installer handoff, backup checks, service coordination, health check, failure recovery and rollback are absent source integrations.
- [ ] Account-authenticated appearance preference synchronization has no safe protocol. Existing offline sync carries tenant/installation scope, not the authenticated account. Do not reuse it or enable offline staff authentication.
- [ ] Runtime benchmarks for startup, dashboard, search, payments, attendance, reports and memory remain unavailable. No benchmark result is inferred from build/test times.
- [x] Consolidated owner qualification procedure prepared at `docs/operations/PHASE13_QUALIFICATION.md`; it describes execution prerequisites and does not close any gate.

## Prompt 73 status (`c116786`)

- [x] Added a synthetic `AttendanceTimeAnalyticsBuilder` microbenchmark (24k facts, warmup, nine samples, median elapsed/allocation output, correctness checks outside the timed region). It compiled, but xUnit did not return a result; benchmark timing remains unavailable.
- [ ] Operational installer bootstrap remains missing in source: protected DB configuration, TLS provisioning, service profile and CNG key access, explicit migration command/configuration, first-start checks and recovery. MSI compile/install/repair/upgrade/uninstall remain unqualified.
- [ ] Updater lifecycle remains missing in source after staging: authenticated discovery, signer/trust source, verified installer handoff, backup gate, service coordination, health and rollback.
- [ ] No safe authenticated account-preference sync contract exists between cloud account and installation-local identity; browser account cache is not a cross-system sync channel.
- [ ] Startup, dashboard, search, payment, attendance, report API, and memory benchmarks are not available. Synthetic builder timing is a narrow harness only and has no measured result.

## Prompt 74 status (working source based on `3d4ffae`)

- [x] Account-aware appearance pending sync source: realm + tenant + account key; appearance-only payload; authenticated account match; optimistic account-version check; queue retained on conflict/failure; local-service sessions are excluded. Frontend tests passed on current source (Web 43/43, SuperAdmin 28/28). PostgreSQL/API/RLS sync execution remains unverified.
- [x] Update lifecycle state-machine and protected single-host journal source: bounded Data Protection-protected records, atomic file replacement, interprocess lock, duplicate offer rejection, lease/CAS, reparse checks, and rollback compatibility gate. The backend test assembly builds cleanly. Focused VSTest stalled before discovery/results (0 executed); the synthetic xUnit tests are not counted as passed.
- [ ] Production updater execution is still incomplete: no hosted lifecycle runner, authenticated discovery adapter, backup provider, installer invocation, service coordinator, post-upgrade evaluator or signed production feed/trust-root provisioning is wired. Multi-host operation is rejected explicitly.
- [x] Installer bootstrap orchestration and fake-operator scenarios are source-present. The concrete operator fails closed. No approved protected database configuration writer, trusted TLS/certificate provisioner, migration authorization flow, dedicated service identity creation or readiness/rollback adapter exists yet. Existing MSI service identity cannot be changed without resolving LocalActivation's user-scoped non-exportable CNG key sharing; authorized enrollment must create keys under the eventual identity.
- [ ] PowerShell bootstrap test execution is unavailable under current execution policy. No policy override was attempted. Installer/MSI and service operations were not run.
- [ ] Representative startup/API/database/memory benchmark execution remains unavailable. A separate temporary console harness ran the 24k in-memory attendance aggregation workload (3 warmups, 9 samples): median 5.110 ms, 5,118,112 current-thread allocated bytes. This is not xUnit or production-scale evidence. Frontend build phase observations (Web 1.44s; SuperAdmin 1.50s; 3,439 modules each) are build metrics only.
- [ ] Full solution Release build is blocked on this machine by missing JavaScript SDK `Microsoft.VisualStudio.JavaScript.Sdk/1.0.6165494` and NuGet service-index connectivity; backend/test project build is separately successful with zero warnings/errors.

## Prompt 75 status

- [x] HTTPS update feed and signed stager adapters are source-integrated with the existing manifest validator/stager. Feed size is bounded, redirects and foreign package origins are rejected, system TLS validation remains enabled, and staged content is revalidated before lifecycle use. Synthetic test source covers accepted feed, redirect/origin rejection, stage, and tamper recheck. Tests compile but did not execute under xUnit.
- [x] Full solution Release build passes with 0 warnings/errors when the verified process-local `NUGET_PACKAGES` points at the user's existing `.nuget\packages` cache.
- [ ] Do not call updater integration complete: no hosted runner or dependency registration, concrete verified-backup gate, service coordinator, elevated installer handoff, post-upgrade health check, or qualified rollback adapter. The store now supports bounded nonterminal-operation enumeration, but it is not wired into a runner. No production feed credentials/trust root/signing lifecycle exists. Update execution remains disabled.
- [ ] Bootstrap implementation remains fail-closed. Database configuration protection, TLS provisioning, restricted migration, service readiness/recovery and dedicated service identity are not connected. Existing shared LocalService identity is coupled to a non-exportable CurrentUser CNG key used by both API and device worker; preserve re-enrollment under the final approved identity and never export/copy the key.
- [x] Bench.exe investigation found no matching dump, executable or crash log. Generic WER/Application Error matches referred to dotnet.exe or unrelated FalconAttendance.Api.exe; root cause of the reported exception remains unknown.
- [ ] Broad startup/API/database/payment/attendance/report/memory performance qualification remains unmeasured. Direct synthetic attendance aggregation benchmark is 5.110 ms median and 5,118,112 current-thread bytes over 9 samples/24k facts; it is not xUnit or production-scale evidence.

## Prompt 76 operational integration checkpoint

Source changes now at an uncommitted continuation after baseline `3681e26`:

- Added the bounded hosted `UpdateLifecycleWorker` around the existing `UpdateLifecycle` and encrypted single-host journal. It resumes up to 20 persisted nonterminal operations and uses a journal lease; update discovery and signed package staging are registered only when an explicit `Updates:WorkerEnabled=true` configuration passes HTTPS, staging-path, public-key, version, platform, polling and durable-store checks.
- Local API now passes its configuration into identity hosting, so the opt-in runtime configuration is actually visible to the update-store and worker registration.
- A feed outage no longer blocks already-staged operation recovery; an un-staged record is left pending until an authenticated matching offer is available. Journal scans enforce record bounds, integrity and reparse-point checks and order work by last update time.
- Added synthetic worker restart/feed-outage and disabled-worker tests. Added a managed benchmark exception boundary that emits elapsed time, HRESULT, message, stack and structured JSON. `Gymvoryn.Tests.csproj` now sets `IsTestProject=true`; prior dotnet test commands were silently skipped by MSBuild without that metadata.

Verification on this source:

- Full solution Release build: passed, 0 warnings, 0 errors (using the existing local package cache; offline restore was limited to that cache).
- Backend test project Release build: passed, 0 warnings, 0 errors.
- Focused xUnit invocation: assembly matched, then VSTest stalled before discovery/results; interrupted after a bounded wait. 0 executed, 0 passes reported for this invocation. New worker and benchmark test source is compiled but not xUnit-verified.
- `git diff --check`: passed.
- No MSI, Windows service, database, credential, certificate or update package was operated. No live updater provider is currently registered in the product. Worker enablement intentionally fails closed until qualified backup, service coordinator, installer handoff, health and rollback interfaces are supplied.

Open operational gates: protected deployment database configuration and TLS/service profile; authorized migration/runtime credential separation; dedicated shared least-privilege service identity and CNG key re-enrollment under that identity (the existing MSI `LocalService` profile is shared but not dedicated); five concrete updater providers; production signing and authenticated feed trust; isolated MSI/update recovery qualification. Do not export existing private keys. The installer and updater are not production-ready.

## Prompt 77 correction and bootstrap source status

Owner external backend result against `9b78051`: 394 discovered, 343 passed, 8 failed, 43 skipped. This is the owner-reported baseline; the 43 skips are not passes. The six lifecycle failures shared a fixture clock defect: `FakeBackup` returned `2027-01-01T12:00Z` while the test used `TimeProvider.System` at an earlier instant, so the production future-backup rejection correctly blocked each test. Tests now inject a fixed clock matching the fixture and retain a regression that future backups are rejected. The package-mismatch fixture now uses a hash different from the manifest.

The attendance benchmark's 18 observed hours came from its fixture: `hour = i % 24` combined with every `i % 4 == 0` being unconfirmed excludes every hour divisible by four. The API aggregation now returns stable 24-hour, 7-weekday and 168-cell ISO heatmap axes, with zero-count buckets and no peak when there are no timed facts. Regression tests assert empty and sparse-axis behavior. The journal reparse-point test now uses the existing ordinary-user Windows junction helper and an xUnit fact attribute that reports an explicit skip reason if junction creation is genuinely unavailable.

Installer source now includes read-only shared service-identity preflight, a versioned authenticated-encrypted local deployment configuration payload, separate `gym_local` and `gym_local_setup` credentials, reparse/bounds/tamper checks, DPAPI-protected service key-ring loading, SHA-256 certificate lookup/private-key access validation, and loopback-only Kestrel HTTPS (default port 55443; configured port bounded to 1024–65535). Development mode continues to require an explicit LocalDatabase configuration. These changes do not create accounts, certificates, ACLs, services, databases or migrations.

Current-source verification: full solution Release build passed with 0 warnings and 0 errors; installer PowerShell files parsed with the PowerShell AST parser; git whitespace check passed. Current focused VSTest matched one test assembly but stalled before discovery/results and was interrupted after a bounded wait. No current xUnit cases are counted. Owner's 8 failing tests have source corrections, not a verified zero-failure rerun.

Remaining installer gates: MSI still installs both disabled services as `LocalService`, not the dedicated shared Gymvoryn account. The bootstrap cannot provision/reconfigure that account or re-enroll the existing non-exportable CNG key. The protected configuration has no customer-facing provisioning executable/wizard; setup credentials are protected but authorized schema migrations are not implemented. Actual certificate trust-chain, service-key ACL, service startup/readiness/recovery, customer-data preservation and isolated MSI qualification remain open. The update worker remains disabled until the five qualified backup/service/installer/health/rollback providers are registered.

### Prompt 77 source completion classification

- **Implemented, build-verified:** updater lifecycle fixture corrections; stable attendance axes; conditional Windows junction test fixture; protected local configuration reader/protector; distinct runtime and migration role validation; loopback HTTPS endpoint contract; explicit local migration command path.
- **Implemented, xUnit unverified:** regression tests for future backup timestamp rejection, stable/sparse attendance grid shape, protected configuration tamper/role/TLS profile handling, and migration authorization. Focused and full test attempts emitted no discovery or case results.
- **Not implemented / owner action:** credential/config provisioning UX or installer bootstrap integration; dedicated shared service identity; SCM account configuration; installation-key enrollment under final identity; trusted TLS issuance/SAN/chain qualification; recoverable install rollback; reviewed pre-migration backup gate. No existing customer data lifecycle behavior has been qualified.
- **Externally unverified:** current test results, PowerShell bootstrap script execution, database migration/RLS, Windows service/installer operation, certificate private-key ACLs, recovery, updater adapters and package signing. Preserve all prior release gates.

Checkpoint: `1d32efa26fc9a769811f1525eed6e61e2976b0d6` (`Harden local deployment bootstrap and fix regressions`). This commit contains the current-source Prompt 77 test-fixture corrections, protected config/migration source, and validation record. It does not establish xUnit results or live deployment qualification.

## Prompt 78 regression and installer integration status

- **Implemented, build-verified:** hosted recovery regression waits for asynchronously persisted completion and separately observes temporary feed failure. It asserts the eligible staged operation still passes backup validation and installs once. No production update security behavior was changed.
- **xUnit unverified:** owner baseline had 401 discovered / 357 passed / 1 failed / 43 skipped at `881af49`. Focused and full current-source test runs stall after assembly matching with zero test results in this sandbox. Owner needs to verify the revised test against the committed source.
- **Installer source remains incomplete:** protected local config and explicit migration path exist, but MSI registers disabled LocalService services and bootstrap's concrete operator refuses Apply. A dedicated identity, provisioning channel, authorized installation-key enrollment under final identity, verified pre-migration recovery, service readiness and rollback are not integrated.
- **Owner decisions needed:** local named account versus domain gMSA; safe secret/protected-config provisioning and ACL custody; authorization to enroll the installation identity; backup/recovery policy for migration and failed install. No live operation was performed.

Prompt 78 source checkpoint: `02a58c33c03710278535955d50f7be4c68244bf5` (`Make staged update recovery test deterministic`). Test source awaits persisted completion and feed-failure observation before assertions. Test execution remains unverified in the sandbox; the owner-run command is above.

### Prompt 80 � service identity slice

- [x] Add explicit, opt-in dedicated local service-account provisioning for the two existing stopped/disabled SCM entries. Passwords are generated in-process and are never command-line/config/log values. A short-lived LSA-protected retry value permits interrupted provisioning recovery; services roll back toward their initial LocalService configuration where possible.
- [x] Initialize a service-user profile and DPAPI-protected Data Protection key ring; reject reparse traversal; validate group membership and required service-only logon rights. Add shared identity checks to Local API and Device Worker startup.
- [x] Add pure identity and logon-right policy tests. Current source compiles; xUnit did not reach discovery in this sandbox.
- [ ] Windows account/LSA/SCM/profile ACL behavior and externally provisioned-account path require isolated Windows execution. No privileged operation was performed.
- [ ] Authorized installation-key enrollment still uses the existing non-exportable LocalActivation CNG flow under the final service identity; that setup path has not been exercised or qualified. Never export or copy a key.
- [ ] Protected DB/TLS provisioning, verified pre-migration backup, separate authorized migration, health/readiness and full install rollback remain outstanding. Keep services disabled until those checks are satisfied.

Prompt 80 checkpoint: `ca5a100` (`Provision dedicated local service identity`). Source build and PowerShell parsing passed; focused xUnit did not reach discovery, and Windows provisioning was not run.

### Prompt 81 � protected configuration and migration safety

- [x] Add an authorized post-MSI protected config workflow with hidden runtime/setup DB credential and activation-code entry; explicit HTTPS cloud origin and cert fingerprint; final-identity DPAPI protection; staged verification and atomic publish.
- [x] Validate both DB identities, disallow superuser/BYPASSRLS/role or database creation and role memberships; validate trusted loopback server TLS plus online revocation at configuration time. Runtime startup validates chain trust, certificate identity/SAN/usage/date/private-key access without online revocation dependency.
- [x] Add installation-scoped full backup contract and migration gate with ownership/integrity/purpose/freshness/category checks. Current migration command refuses to proceed because no complete backup provider is present.
- [x] Integrate the bootstrap with explicit identity/configuration switches and Local API's service profile defaults/authorized activation settings. Services remain disabled.
- [ ] Complete full database backup source/keys/storage and execute the actual pre-migration verify path. Current limited exports do not qualify.
- [ ] Wire authorized migration to the real complete backup provider; run isolated schema/migration/RLS tests; implement service recovery and customer-data preservation checks.
- [ ] Execute Windows profile, certificate private-key ACL, CNG enrollment, MSI install/upgrade/repair/uninstall and service health workflows in an approved isolated Windows environment.

Prompt 81 source build: full Release solution succeeded with 0 warnings/errors. Focused xUnit did not reach discovery. Bootstrap script AST parsing passed; script execution was blocked by policy without changing it.

Prompt 81 implementation checkpoint: `e86373c` (`Add protected post-install bootstrap stages`). The Release solution build passed; xUnit did not reach discovery, PowerShell bootstrap tests were blocked by current execution policy, and no live machine/database operations occurred.

### Prompt 82 — installation backup safety source

- [x] Add an installation-scoped PostgreSQL custom full archive source and isolated-only full restore routing in source.
- [x] Add fail-closed catalog preflight to distinguish only truly empty fresh databases from existing or ambiguous local databases.
- [x] Require encrypted, published, immediately re-verified full installation backup before migration of any existing/ambiguous database; retain no-backup path solely for proven empty fresh databases.
- [x] Add synthetic unit-test source for backup contract and migration ordering. **Unit execution status: unverified** because VSTest stalled before test discovery in this sandbox.
- [ ] Wire the workflow into protected Local API migration command and production MSI/bootstrap operator. Current entry still refuses migrations.
- [ ] Provision and validate `gym_backup_reader`/PGPASSFILE, PostgreSQL tool hashes/version, installation owner identity, durable recovery key ring and backup directory through protected setup. Do not accept plaintext credentials in config/argv/logs.
- [ ] Execute PostgreSQL 17 full backup and isolated restore; test forced-RLS coverage, migration role, customer data invariants, interrupted backup recovery, activation, service readiness and rollback.
- [ ] Qualify external-media preservation (PostgreSQL archive includes DB-held data only), installation CNG identity binding, first-run activation, service startup, and MSI upgrade/repair/uninstall.

Source build is not database or deployment qualification. Services stay disabled until all required gates pass.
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
## Prompt 83 installation-wide backup implementation status

- [x] Protect backup connection, storage directory and pinned PostgreSQL utility paths/hashes in the existing service-identity deployment configuration.
- [x] Create and clean a restricted short-lived pgpass file under the service profile; reject unsafe reparse/ACL state.
- [x] Keep a DPAPI-protected recovery-key ring under the service identity, retaining old key IDs during rotation.
- [x] Add local-only backup-reader migration and pre-export coverage provisioning. The reader is checked for least privilege and receives SELECT-only access through an additional forced-RLS policy. Existing runtime tenant role policy is not changed.
- [x] Connect configured full encrypted backup provider to existing-install migration and update backup gates; use `BackupRunner` catalog records for protected-point retention/restore discovery.
- [x] Add source regression coverage for policy inventory, database mismatch/TLS refusal, and synthetic catalogued pre-migration artifact.
- [ ] Execute test suite against current assembly: sandbox VSTest host connection timed out before discovery.
- [ ] Apply cloud/local migrations and exercise forced-RLS backup role against approved disposable PostgreSQL 17.
- [ ] Execute actual pg_dump and encrypted artifact verification; execute actual isolated pg_restore with a protected recovery-stage credential/provider.
- [ ] Qualify installation-key activation, MSI/service startup, health/readiness and recovery under authorized Windows deployment.

No production database, credentials, service or machine settings were used. Database-only archive coverage excludes external media and non-exportable OS/CNG keys. An encrypted archive integrity check is not restore qualification.
Prompt 83 local source checkpoint: `efbaac0` (`Connect installation backups to local migrations`). The checkpoint is local only. It contains the restricted backup reader/RLS integration and its source/tests; qualification boundaries above remain unchanged.
## Prompt 84 installation workflow status

- [x] Add source-only isolated restore coordinator using existing encrypted backup and restore contracts; reject unsafe stage configuration and verify empty-stage/forced-RLS invariants in source.
- [x] Add optional protected `gym_recovery_stage` connection provisioning and role validation; add configuration secrecy/isolation regression cases (compiled, not executed by xUnit in this sandbox).
- [x] Add explicit first-run activation operator CLI with hidden one-time inputs, readiness check, exact branch confirmation and license initialization polling.
- [x] Add bootstrap installation journal and interrupted/published-install recovery that preserves customer files; PowerShell AST parsed successfully.
- [x] Existing-database migration runner now requires a successful isolated-restore verifier callback after archive publication; it rejects migration without evidence. Production Local API/MSI does not yet wire the coordinator callback.
- [ ] Implement concrete production bootstrap service start/readiness/recovery adapter and connect MSI to migration/activation.
- [ ] Integrate restore/service providers with secure updater lifecycle.
- [ ] Execute PostgreSQL 17 backup/restore, Windows service-profile and activation, MSI, updater, and recovery tests in an approved isolated environment.

Full Release build of current source: passed, 0 warnings and 0 errors. Focused xUnit produced no discovery or test results. No live operations were performed; this checklist is source status, not deployment qualification.
## Prompt 85 restore and capacity integration

- [x] Local API migration now invokes restore verification after the exact pre-upgrade backup is published and before migration.
- [x] Restore evidence binds the migration operation, installation, backup ID/hash and isolated stage ID; mismatched, stale or failed evidence blocks migration.
- [x] Capacity is measured through the protected loopback stage connection from the actual PostgreSQL data volume. Custom tablespaces and reparse paths are refused.
- [ ] Execute this path against an approved isolated PostgreSQL 17 instance; verify pg_restore phases, RLS policies, data invariants and capacity failure behavior.
- [ ] Connect the guided MSI/bootstrap stages and concrete SCM/readiness workflow; reuse qualified backup/restore and service providers in updater lifecycle.

Current-source full Release build: 0 warnings/errors. xUnit was not completed in the sandbox; no current test counts are claimed.
## Prompt 85 service lifecycle source delta

Added explicit `Bootstrap.ps1 -InitializeServices -ConfirmGymvorynBootstrap`: read-only identity/image/profile checks, automatic start configuration only after operator confirmation, API-first SCM startup, bounded running and trusted HTTPS live/database-readiness/licensing checks, activation command handoff when no valid license is present, then Device Worker start. Failed start stops only the two named Gymvoryn services and restores disabled start modes where applicable. PowerShell AST parse passed; no service was started. Production installation remains gated by the missing Local API restore-verifier wiring for existing databases; no updater handoff or MSI operation was run.
## Prompt 85 final source status correction

- [x] Local API existing-database migration invokes isolated restore verification and validates exact operation/backup/install evidence.
- [x] Restore coordinator measures actual local PostgreSQL default-tablespace volume space and rejects non-default tablespace/reparse conditions.
- [x] Concrete post-MSI PowerShell SCM startup/readiness source is implemented with bounded checks, activation handoff and service recovery; it remains unexecuted.
- [ ] Connect MSI to the complete guided protected configuration, migration, activation and service workflow. MSI still installs services disabled.
- [ ] Register qualified service, installer handoff, health and rollback providers with secure updater lifecycle.
- [ ] Run current xUnit/PowerShell test suites in an approved normal environment and qualify PostgreSQL 17 backup/restore and live service workflow.

Build and parser evidence only; no current xUnit result or live deployment qualification.
## Prompt 85 final identity migration and retry-credential integration (source only)

The protected service-account retry password now remains only in LSA private data after protected configuration provisioning. New Local API operator switches run the existing authorized migration command while impersonating the final `GymvorynService` identity; inputs contain no password. A separate finalization switch checks both SCM services are automatic/running and verifies Local API database readiness and an accepted license state over trusted HTTPS before deleting the LSA retry credential. Bootstrap `-InitializeInstallation -ConfirmGymvorynBootstrap` sequences migration, API start/readiness, interactive activation if needed, worker start/readiness, then credential cleanup. Synthetic fake-adapter tests cover success order, migration refusal, readiness failure, and completion failure. Concrete Windows/LSA/SCM and PostgreSQL operations remain unexecuted.