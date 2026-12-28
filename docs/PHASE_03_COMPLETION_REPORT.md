# Gymvoryn Phase 3 completion report

Power Your Fitness Business.

Verified 2026-12-28 in a synthetic, isolated environment. Baseline 42543d2. The local commit containing this report is the Phase 3 checkpoint. Use `git log -1 --format=%H -- docs/PHASE_03_COMPLETION_REPORT.md` at handoff to retrieve its hash. No remote publication. All 17 projects remain. No Phase 4 work.

## Scope

- ASP.NET Core Identity password hashing and a custom opaque bearer authentication handler. Every cloud human account requires password and TOTP or a one-use recovery code. Sessions have a 15-minute maximum lifetime, rotating renewal and server-side revocation.
- Separate platform and gym route groups, platform database identity and tenant-scoped operational data. Verified sessions populate scoped tenant, user and audit contracts. RLS still uses transaction-local settings. Five additional protected tables store accounts and memberships, custom roles, branch grants, sessions and security events in each database.
- Eight protected roles, a permission catalogue, restricted immutable custom roles, live assignment checks and branch-level enforcement. A tenant cannot provision platform administrators. The first root is created only through an interactive operator command.
- Cloud invite, activation, login, renewal, logout, profile, login history, password change, reset, recovery rotation and administrative operations. API permission and branch checks are server-side. Both React clients received TypeScript contracts only.
- Offline local verification requires an authorized installation and a separate, short-lived staff grant. The verifier and provisioning agent are intentionally absent from production registration. Rotation and revocation invalidate version-bound installation proofs. No licensing or sync implementation.

## Verification results

| Check | Final observed result |
| --- | --- |
| Forced NuGet restore and full nonincremental Release build | Passed. Zero warnings and zero errors |
| xUnit | 83 discovered, 83 passed, 0 failed, 0 skipped |
| Retained suite | 65 passed including all 13 prior PostgreSQL cases. Migration assertions updated for two migrations and 12 forced RLS tables |
| Added cases | 10 unit cases and 8 API integration cases with real PostgreSQL. Total 21 PostgreSQL cases |
| Cloud and local migrations | Both applied via EF on fresh databases. No pending model changes. Both complete exported SQL scripts also applied via psql as gym_migrator to separate empty databases. Twelve forced RLS tables each |
| Release host checks | Both API processes returned 200 for liveness, 503 for unconfigured readiness and 400 for an insecure HTTP identity request |
| Frontends | Gymvoryn.Web and Gymvoryn.SuperAdmin production builds and ESLint passed. No browser UI or frontend test suite added |
| Dependency scans | No known advisories reported for all 15 C# projects including transitive packages or either npm tree including development, peer and optional dependencies |

The test host ran the shared ASP.NET Core middleware with in-process HTTPS requests, ephemeral Data Protection keys, controlled time and restricted PostgreSQL connections. Coverage includes password hashing, MFA enrollment, incorrect and reused codes, recovery consumption and rotation, lockout, logout, renewal, expiry, profile update, manual locking, password changes and reset, permission denial, branch and tenant isolation, disabled users, suspended tenants, history, audit permissions, authenticated OpenAPI generation, offline expiry and missing installation verification. The offline verifier exists only in the test assembly. The Phase 2 pooling, rollback, foreign-key, concurrency and audit tests passed again.

The first expanded run found missing scoped history-read grants. The migration now permits reads within RLS and rejects runtime updates and deletes. SQL review caught a missing statement terminator in exported scripts. It was corrected before executing both scripts. No warnings were suppressed.

The official PostgreSQL 17.12 EDB Windows archive matched vendor SHA-256 `a8cc32b7b87f849fe02f53a07a08f5f3fea1941bd607d347f1454e0502806a08`. Each temporary server listened only on 127.0.0.1. Random synthetic credentials, SCRAM and separate bootstrap, migration, provisioning, gym_console, gym_cloud and gym_local identities were used. No production data, Windows service or machine security changes. All five clusters stopped. The temporary directory was removed and its absence checked.

## Decisions and limits

Infrastructure references the ASP.NET Core framework and Otp.NET 1.4.1. TestHost 10.0.16 and OpenAPI 10.0.12 support test execution. The system uses a single role per scoped account with branch grants. Platform and gym routes share a cloud process, so a compromised host remains a trust boundary. RLS does not prevent a compromised runtime credential from selecting another tenant setting. Login selectors never establish request identity.

This is not a production security sign-off. Live TLS, multi-host key rotation, remote provisioning, actual authenticator apps, physical devices, interactive console delivery, browser behavior, rate-limit load, disaster recovery and adversarial review were not exercised. The bootstrap service was exercised directly. The offline production path remains disabled until a trusted verifier and secure grant distribution exist. Revocation reconciliation and time rollback defenses remain future requirements.

## Reference documents

- [Authentication and endpoint inventory](architecture/AUTHENTICATION.md)
- [Authorization boundaries](architecture/AUTHORIZATION.md)
- [Offline identity](architecture/OFFLINE_IDENTITY.md)
- [Permission matrix](security/PERMISSION_MATRIX.md)
- [Identity security](security/IDENTITY_SECURITY.md)
- [Provisioning and migrations](development/ADMIN_PROVISIONING.md)

## Created files (27)

- Gymvoryn.Application/Security/AccessRules.cs
- Gymvoryn.Application/Security/InstallationCredentials.cs
- Gymvoryn.Infrastructure/Identity/Administration.cs
- Gymvoryn.Infrastructure/Identity/Credentials.cs
- Gymvoryn.Infrastructure/Identity/IdentityContracts.cs
- Gymvoryn.Infrastructure/Identity/IdentityHosting.cs
- Gymvoryn.Infrastructure/Identity/IdentityModel.cs
- Gymvoryn.Infrastructure/Identity/IdentityService.cs
- Gymvoryn.Infrastructure/Identity/IdentityStore.cs
- Gymvoryn.Infrastructure/Identity/OfflineProvisioning.cs
- Gymvoryn.Infrastructure/Migrations/Cloud/20261228150220_IdentityCloud.Designer.cs
- Gymvoryn.Infrastructure/Migrations/Cloud/20261228150220_IdentityCloud.cs
- Gymvoryn.Infrastructure/Migrations/IdentitySecurity.cs
- Gymvoryn.Infrastructure/Migrations/Local/20261228150222_IdentityLocal.Designer.cs
- Gymvoryn.Infrastructure/Migrations/Local/20261228150222_IdentityLocal.cs
- Gymvoryn.SuperAdmin/src/api/identity.ts
- Gymvoryn.Tests/Database/IdentityApiTests.cs
- Gymvoryn.Tests/Database/IdentityTestHost.cs
- Gymvoryn.Tests/Unit/IdentityPolicyTests.cs
- Gymvoryn.Web/src/api/identity.ts
- docs/architecture/AUTHENTICATION.md
- docs/architecture/AUTHORIZATION.md
- docs/architecture/OFFLINE_IDENTITY.md
- docs/development/ADMIN_PROVISIONING.md
- docs/security/IDENTITY_SECURITY.md
- docs/security/PERMISSION_MATRIX.md
- docs/PHASE_03_COMPLETION_REPORT.md

## Modified files (14)

- Gymvoryn.Cloud.API/Program.cs
- Gymvoryn.Domain/Organizations/Installation.cs
- Gymvoryn.Infrastructure/Gymvoryn.Infrastructure.csproj
- Gymvoryn.Infrastructure/Migrations/Cloud/CloudDbContextModelSnapshot.cs
- Gymvoryn.Infrastructure/Migrations/Local/LocalDbContextModelSnapshot.cs
- Gymvoryn.Infrastructure/Persistence/Model.cs
- Gymvoryn.Local.API/Program.cs
- Gymvoryn.Tests/Database/PersistenceTests.cs
- Gymvoryn.Tests/Database/PostgresTests.cs
- Gymvoryn.Tests/Gymvoryn.Tests.csproj
- docs/architecture/DATABASE_SCHEMA.md
- docs/architecture/POSTGRESQL_SECURITY.md
- docs/architecture/TENANT_BOUNDARIES.md
- docs/development/DATABASE_SETUP.md

No removed files.

## Phase 4 recommendations subject to separate approval

Build distinct platform and gym authentication screens, enrollment and recovery flows, in-memory ticket handling, accessible error states, branch selection and permission-aware navigation. Include browser tests for session expiry, revocation, cross-origin restrictions and denied access. Keep authorization on the server and retain the offline provisioning gate.
