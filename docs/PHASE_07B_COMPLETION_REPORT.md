# Phase 7B · Signed commercial licensing

Baseline f5d8736. All 17 projects retained. Use git log -1 --format=%H -- docs/PHASE_07B_COMPLETION_REPORT.md to identify the local checkpoint containing this report. No remote publication or production changes.

## 7B.1

Gymvoryn.Licensing implements compact ES256 JWS leases, typed scope, limits, policy and verification. The dedicated cloud certificate signs only after approval, live installation proof and current commercial checks. Tenant-scoped serials, generation, public-key fingerprint, time bounds and pinned signing keys protect acceptance. CloudLicenses and LocalLicenses extend existing migration sets independently. The initial focused run passed 14 tests.

## 7B.2

The Windows background worker verifies the protected local cache, renews with the existing CNG identity and preserves the signed deadline on transport failure. Licensing runs independently of the browser. The owner can review contract and lease dates, warnings, limits and export profile and branch data. SuperAdmin manages policy, issuance approval, revocation and history. A local status probe discloses state and timing only. The cloud applies capacity gates for staff reservations, branch growth and new installations, and checks features on covered edits and sync pushes.

[Architecture and endpoints](architecture/LICENSING.md) · [Cryptography](security/LICENSE_CRYPTOGRAPHY.md) · [Offline policy](security/OFFLINE_LICENSE_POLICY.md) · [Rotation](security/KEY_ROTATION.md) · [Configuration](deployment/LICENSE_CONFIGURATION.md) · [Management guide](frontend/LICENSE_MANAGEMENT_GUIDE.md)

## Final verification

| Check | Result |
| --- | --- |
| Complete .NET Release rebuild | 0 compiler errors, 0 warnings |
| Backend | 130 passed, 0 failed, 0 skipped |
| Included PostgreSQL tests | 33 passed |
| Included live browser workflows | 3 passed |
| React tests | Web 16 and SuperAdmin 15 passed |
| Combined | 161 passed, 0 failed, 0 skipped |
| React and local builds | Both production builds and disconnected local asset smoke test passed |
| ESLint | Both portals and shared frontend passed |
| Dependency checks | No known vulnerabilities reported by npm audits or transitive NuGet checks of 15 C# projects |

Isolated temporary PostgreSQL 17.12 used the official EDB archive checked against the previously verified SHA-256. Both migration sets ran under separate migration credentials. Runtime tests used restricted identities, synthetic accounts and ephemeral signing keys. Clusters stopped and the temporary directory was removed.

Tests exercised issuance, changed payload and signature rejection, unknown pins, key rotation, binding mismatch, lease expiry, regression and serial rollback, concurrent staff reservations, owner export, cross-tenant isolation and denied audit deletion. The Windows test exercised actual installation keys and HTTPS, simulated a network failure and advanced time to test renewal and expiry. Browser coverage includes an admin policy decision and owner warnings. The local screenshot shows restricted mode before provisioning.

Earlier test runs exposed a selector ambiguity, inconsistent fixture clocks and rate limiting from redundant rapid worker polls. Tests aligned the clocks, scoped the selector and combined the worker checks. The production limiter was preserved. ESLint caught a render-time clock read, now handled by a timer. Solution formatting reported workspace-loading warnings and Vite reported a temporary external output directory. The final compiler result above is separate.

[License Center](frontend/screenshots/platform-licenses.png) · [Owner page](frontend/screenshots/gym-licenses.png) · [Local status](frontend/screenshots/local-license.png) · [Expiry warning](frontend/screenshots/license-warning.png)

## Limits

Production offline human login remains disabled pending authenticated account grants, trusted provisioning, session policy and reconnect revocation enforcement. No member or device module exists to consume those quota contracts. The export covers the profile and branches only. No new backup or restoration engine was built. Existing unassigned gyms without a policy retain Phase 7A cloud compatibility. Offline grants always require explicit policy and approval.

Production certificate custody and rollout, end-to-end operator key rollover, full database restore rollback, privileged OS tampering, every expired-mode permission combination, real prolonged outages and production load remain unverified. Time and serial metadata cannot independently defeat complete state restoration. Offline revocation is bounded by the signed deadline under a trustworthy clock. The policy defaults and rollout decisions require operator review before deployment.

## File inventory

### Created

- Gymvoryn.Infrastructure/Identity/LicenseApi.cs
- Gymvoryn.Infrastructure/Migrations/Cloud/20261230010001_CloudLicenses.cs
- Gymvoryn.Infrastructure/Migrations/Local/20261230010002_LocalLicenses.cs
- Gymvoryn.Licensing/CommercialSignature.cs
- Gymvoryn.Sync/OfflineLicenses.cs
- Gymvoryn.Tests/Database/LicenseTests.cs
- docs/PHASE_07B_COMPLETION_REPORT.md
- docs/architecture/LICENSING.md
- docs/deployment/LICENSE_CONFIGURATION.md
- docs/frontend/LICENSE_MANAGEMENT_GUIDE.md
- docs/frontend/screenshots/gym-licenses.png
- docs/frontend/screenshots/license-warning.png
- docs/frontend/screenshots/local-license.png
- docs/frontend/screenshots/platform-licenses.png
- docs/security/KEY_ROTATION.md
- docs/security/LICENSE_CRYPTOGRAPHY.md
- docs/security/OFFLINE_LICENSE_POLICY.md
- frontend/Licenses.tsx

### Modified

- Gymvoryn.Infrastructure/Gymvoryn.Infrastructure.csproj
- Gymvoryn.Infrastructure/Identity/Administration.cs
- Gymvoryn.Infrastructure/Identity/CommercialApi.cs
- Gymvoryn.Infrastructure/Identity/Directory.cs
- Gymvoryn.Infrastructure/Identity/IdentityHosting.cs
- Gymvoryn.Infrastructure/Identity/InstallationEndpoints.cs
- Gymvoryn.Infrastructure/Identity/InstallationProtocol.cs
- Gymvoryn.Infrastructure/Identity/InstallationRegistry.cs
- Gymvoryn.Local.API/Program.cs
- Gymvoryn.Sync/CloudEngine.cs
- Gymvoryn.Sync/Hosting.cs
- Gymvoryn.Sync/Worker.cs
- Gymvoryn.Tests/Database/ActivationBrowserTests.cs
- Gymvoryn.Tests/Database/BrowserTests.cs
- Gymvoryn.Tests/Database/IdentityTestHost.cs
- Gymvoryn.Tests/Database/PersistenceTests.cs
- Gymvoryn.Web/tests/activation.mjs
- Gymvoryn.Web/tests/browser.mjs
- frontend/Login.tsx
- frontend/Organizations.tsx
- frontend/Workspace.tsx
- frontend/checks.tsx
- frontend/client.ts

No files removed.
