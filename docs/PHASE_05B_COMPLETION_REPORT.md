# Gymvoryn Phase 5B completion report

Power Your Fitness Business.

Verified locally on 2026-12-29 against b510bc8. All 17 existing projects retained. No production database access, remote publication, commercial license issuance, synchronization engine or Phase 6 work. Retrieve the local checkpoint with `git log -1 --format=%H -- docs/PHASE_05B_COMPLETION_REPORT.md`.

## Delivered

- [Installation architecture and API reference](architecture/INSTALLATION_ACTIVATION.md). Platform directory per gym, branch association, creation, expiry, state transitions, revocation, rotation, replacement, predecessor reference and security history. SuperAdmin can manage, PlatformAdministrator can view. Gym roles have no platform installation grant.
- [Machine identity](security/INSTALLATION_IDENTITY.md). Hashed invitations, Windows user-scoped non-exportable P-256 signing keys, 60-second one-use challenges, separate installation authentication, scoped provisioning and health proofs and 90-day key validity. The protocol has no transferable human bearer token.
- [Local provisioning](architecture/LOCAL_PROVISIONING.md). Setup requires a dedicated operator secret, loopback HTTPS and a configured trusted cloud origin. Proof precedes a minimal tenant and branch projection. Confirmation commits local_binding and the selected graph together. Interrupted setup resumes using the same CNG key. Existing foreign bindings are refused. An internal agent can verify a bound installation and enroll restricted staff with a locally hashed password. Human offline login remains disabled.
- [Activation and recovery guide](deployment/INSTALLATION_ACTIVATION_GUIDE.md). Includes migration commands, operator configuration, controlled private handoff, replacement limits and screenshots. [Installation Center](frontend/screenshots/platform-installations.png) and [local activation wizard](frontend/screenshots/local-activation.png) use isolated test data. Codes are absent from the captures.

## Results

| Verification | Result |
| --- | --- |
| Complete .NET Release build with restore | Passed, zero errors and zero warnings |
| .NET tests including browser cases | 103 passed, 0 failed, 0 skipped |
| PostgreSQL integration cases within .NET | 27 passed |
| Chrome workflows within .NET | 3 passed, including the new two-host setup workflow |
| React component tests with mocked requests | Gym Web 13 passed, SuperAdmin 13 passed |
| Total | 129 passed including all 122 baseline cases |
| Production builds | Gym Web, SuperAdmin and local-mode Web passed |
| ESLint | Both projects and shared source passed |
| Dependency checks | No known advisories reported by both npm audits or by NuGet including transitives for all 15 C# projects |

Cloud migration 20261229000200_Activation and local migration 20261229000201_LocalActivation were applied on fresh databases. The migration inventory and generated script checks cover four cloud and three local migrations and 14 cloud and 12 local forced RLS tables. Real restricted-role tests include invitation creation, authorization denial, concurrent claims, forged proof, expiry, replay, wrong purpose, tenant and branch mismatch, stale versions, suspension, key rotation, replacement, revocation, audit protection, cross-binding rejection, interrupted setup recovery and verified staff enrollment. The two extra role cases and the mocked invalid-code case are included in the totals.

The live Chrome tests exercised creation through the platform portal and a separate synthetic invitation through the local portal. Kestrel used ephemeral HTTPS certificates. The browser bridge trusted only the run certificate and the test cloud client used isolated custom root trust. Production uses normal certificate validation. Selected automated accessibility and viewport checks passed. The separate local asset check passed with API and external network requests blocked. This does not demonstrate offline sign-in.

The EDB PostgreSQL 17.12-1 Windows binary archive matched the previously verified [vendor checksum](https://get.enterprisedb.com/postgresql/postgresql-17.12-1-windows-x64-binaries.zip.sha256) a2cd8a774389347b70be7748ac4a37ef43cb6ee539c5fc3e85ae264b15e4a04c. Six temporary loopback clusters were started, including one stopped during initial test database setup. The test harness used random SCRAM credentials and separate bootstrap, migration and runtime logins. The tests delete their synthetic CNG keys. All servers stopped and the temporary directory was removed and verified absent. No permanent service or machine trust change was made.

An intermediate database-only run intentionally skipped the browser case. Final testing enabled both GYM_TEST_POSTGRES and GYM_BROWSER. For repeat runs prepare the existing two empty loopback test databases plus gymvoryn_setup_test and gymvoryn_wizard_test owned by the restricted migration identity on the same temporary cluster. Build local Web into an isolated folder and set GYM_WIZARD_DIST to that absolute path. Vite warned that the external test output directory would not be emptied. It was fresh and removed after testing. An initial shared lint failure on the expiry display was corrected and verified.

## Limitations

The tested environment is Windows with synthetic identities. Site-specific TLS, dedicated service-account isolation, production capacity and recovery drills remain deployment checks. There is no automatic heartbeat, challenge retention job, hardware attestation, background key renewal or offline revocation broadcast. The setup account must be protected and temporary setup access removed. Installation replacement preserves registry history and does not restore data. See the linked security notes before production use.

## File inventory

### Created (18)

- Gymvoryn.Infrastructure/Identity/BoundInstallationVerifier.cs
- Gymvoryn.Infrastructure/Identity/InstallationEndpoints.cs
- Gymvoryn.Infrastructure/Identity/InstallationProtocol.cs
- Gymvoryn.Infrastructure/Identity/InstallationRegistry.cs
- Gymvoryn.Infrastructure/Identity/LocalActivation.cs
- Gymvoryn.Infrastructure/Migrations/Cloud/20261229000200_Activation.cs
- Gymvoryn.Infrastructure/Migrations/Local/20261229000201_LocalActivation.cs
- Gymvoryn.Tests/Database/ActivationBrowserTests.cs
- Gymvoryn.Tests/Database/ActivationTests.cs
- Gymvoryn.Web/tests/activation.mjs
- docs/PHASE_05B_COMPLETION_REPORT.md
- docs/architecture/INSTALLATION_ACTIVATION.md
- docs/architecture/LOCAL_PROVISIONING.md
- docs/deployment/INSTALLATION_ACTIVATION_GUIDE.md
- docs/frontend/screenshots/local-activation.png
- docs/frontend/screenshots/platform-installations.png
- docs/security/INSTALLATION_IDENTITY.md
- frontend/Activation.tsx

### Modified (13)

- Gymvoryn.Application/Security/AccessRules.cs
- Gymvoryn.Domain/Organizations/Installation.cs
- Gymvoryn.Infrastructure/Identity/IdentityHosting.cs
- Gymvoryn.Infrastructure/Identity/IdentityStore.cs
- Gymvoryn.Local.API/Program.cs
- Gymvoryn.Tests/Database/PersistenceTests.cs
- Gymvoryn.Tests/Unit/IdentityPolicyTests.cs
- Gymvoryn.Web/tests/browser.mjs
- frontend/Login.tsx
- frontend/Organizations.tsx
- frontend/Workspace.tsx
- frontend/checks.tsx
- frontend/organizations.css

No files removed.
