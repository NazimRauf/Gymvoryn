# Gymvoryn Phase 5A completion report

Verified locally on 2026-12-28 from a50e98f. Preserved the existing branch editing work, preferences and nine tests. All 17 solution projects remain. No production database, installation activation, offline enablement, synchronization, licensing or remote publication. To identify the local checkpoint containing this report use `git log -1 --format=%H -- docs/PHASE_05A_COMPLETION_REPORT.md`.

## Delivered

- [Tenant onboarding and API contracts](architecture/TENANT_ONBOARDING.md). The authorized cloud transaction writes a unique tenant, primary branch, inactive owner, preferences and audit events. A duplicate operation cannot create a second registration. Registration requires a platform SuperAdmin session.
- [Owner provisioning](security/OWNER_PROVISIONING.md). Existing MFA enrollment, 30-minute invitation digest, one-time activation, TOTP and recovery codes. Explicit handoff only.
- [Branch administration](architecture/BRANCH_MANAGEMENT.md). Tenant and branch lifecycle, versioned edits, fixed ownership and codes, authorized branch visibility and defaults. No hard deletes.
- [Portal guide and screenshots](frontend/SUPERADMIN_GUIDE.md). Five-step wizard, searchable filtered directory with server pagination, tenant and branch profiles, status confirmations, contact and regional preferences, logo choices, owner status, status history and registry totals.
- Cloud migration 20261229000100_Onboarding. Three cloud migrations and two unchanged local migrations. Forced RLS on all twelve protected tables per store. New scoped console column grants for branch management and a limited founding owner insert policy. Tenant and branch operations use authenticated sessions and protected SecurityEvents. No new external runtime dependencies.

## Final verification

| Check | Actual result |
| --- | --- |
| Release solution, no incremental build | 0 errors, 0 warnings |
| .NET test run | 97 passed, 0 failed, 0 skipped |
| PostgreSQL API and persistence subset | 24 passed within the .NET run |
| Real Chrome flows | 2 passed within the .NET run |
| Gym Web Vitest with mocked API | 12 passed |
| SuperAdmin Vitest with mocked API | 13 passed |
| Combined count | 122 passed, 0 failed, 0 skipped |
| React production builds | Both passed. Initial JS 441.82 KB and 441.83 KB, 146.91 KB gzip each |
| ESLint | Web, SuperAdmin and shared frontend passed |
| Dependency checks | Both npm audits clear. All 15 C# projects clear including transitive NuGet packages |

The count comprises 107 baseline cases, nine earlier domain cases, three new PostgreSQL tests and three new UI cases. Browser workflows were expanded in place. The database checks include both migrations, rollback after a late validation failure, duplicate codes and operation IDs, enrollment and expiry, replay, MFA, denied staff provisioning, scoped reads after pooled transactions, cross-tenant rejection, stale writes, profile updates, branch and tenant closure, history and protected audit records. The migration inventory test now retains its original identity checks and also requires the third cloud migration.

Chrome used synthetic identities and production bundles against an ephemeral Kestrel host through the existing certificate-verifying HTTPS bridge. Registration, directory search, branch creation and settings edits ran against live APIs. Owner activation ran separately through the API test host. Browser checks covered selected axe WCAG A/AA rules, reduced motion and overflow at 1024, 768 and 390 pixels. The tests do not certify every accessibility rule or system certificate trust.

PostgreSQL 17.12 came from the [EDB Windows archive](https://get.enterprisedb.com/postgresql/postgresql-17.12-1-windows-x64-binaries.zip). The archive differed from the previous report's digest and matched the [vendor checksum for this build](https://get.enterprisedb.com/postgresql/postgresql-17.12-1-windows-x64-binaries.zip.sha256) a2cd8a774389347b70be7748ac4a37ef43cb6ee539c5fc3e85ae264b15e4a04c. Nine temporary loopback clusters used random SCRAM credentials and separate bootstrap, migrator and restricted runtime roles. All were stopped. The temporary directory was deleted and its absence verified.

Earlier runs exposed a migration SQL delimiter error, stale migration count, excessive console branch SELECT grant and an owner UI that displayed platform-only controls. All were corrected. The original console SELECT-star denial test is unchanged. The optional whitespace formatter warned while loading the solution. The Release build was clean. Solution-wide NuGet listing rejected the two JavaScript projects, so each C# project was checked separately. Shared ESLint ran from the repository root against source files.

## Limitations

No automated email or SMS delivery. Recovery of an expired first invitation through the controlled operator command was documented without a production recovery drill. No arbitrary image uploads. Branding uses built-in marks. Language, date and receipt preferences are stored for future consumers. Operating hours were deferred until scheduling requirements exist. Pending registrations are an active subset. Dashboard branch aggregation iterates gym scopes and has no large-scale performance certification. Existing tenants without founding-owner metadata display legacy status. No production upgrade, backup restore, external certificate trust or offline provisioning was tested.

## File inventory

### Created or carried forward as new (18)

- Gymvoryn.Domain/Organizations/GymPreferences.cs
- Gymvoryn.Infrastructure/Identity/Directory.cs
- Gymvoryn.Infrastructure/Identity/Onboarding.cs
- Gymvoryn.Infrastructure/Migrations/Cloud/20261229000100_Onboarding.cs
- Gymvoryn.Tests/Database/OnboardingApiTests.cs
- Gymvoryn.Tests/Unit/OnboardingTests.cs
- docs/PHASE_05A_COMPLETION_REPORT.md
- docs/architecture/BRANCH_MANAGEMENT.md
- docs/architecture/TENANT_ONBOARDING.md
- docs/frontend/SUPERADMIN_GUIDE.md
- docs/frontend/screenshots/gym-branches.png
- docs/frontend/screenshots/gym-settings.png
- docs/frontend/screenshots/platform-branches.png
- docs/frontend/screenshots/platform-directory.png
- docs/frontend/screenshots/platform-wizard.png
- docs/security/OWNER_PROVISIONING.md
- frontend/Organizations.tsx
- frontend/organizations.css

### Modified (14)

- Gymvoryn.Domain/Organizations/Branch.cs
- Gymvoryn.Infrastructure/Identity/IdentityHosting.cs
- Gymvoryn.Tests/Database/PersistenceTests.cs
- Gymvoryn.Web/tests/browser.mjs
- docs/architecture/AUTHORIZATION.md
- docs/architecture/DATABASE_SCHEMA.md
- docs/architecture/POSTGRESQL_SECURITY.md
- docs/architecture/TENANT_BOUNDARIES.md
- docs/development/ADMIN_PROVISIONING.md
- docs/frontend/screenshots/gym-dashboard.png
- docs/frontend/screenshots/platform-dashboard.png
- frontend/Workspace.tsx
- frontend/checks.tsx
- frontend/client.ts

No files removed.
