# Gymvoryn Phase 2 verification report

Power Your Fitness Business.

**Status on 2026-12-28 — Phase 2 verified on isolated PostgreSQL 17.12.** The working tree started clean at 254d4d4. All 17 projects and 44 baseline tests remain. The local checkpoint includes this report. No remote publication. No Phase 3 work.

## Implemented scope

- Independent CloudDbContext and LocalDbContext, design factories, separate migration histories and shared Npgsql mappings. Existing EF Core 10.0.16 and Npgsql EF provider 10.0.4 retained. An explicit EF Relational 10.0.16 reference resolved six MSB3277 conflicts with transitive 10.0.15.
- Canonical tenant and per-tenant branch codes, inline GymDetails, restricted deletes, tenant-aware composite keys, local singleton binding, explicit registry adapter, version checks and scoped IUnitOfWork transactions.
- Seven protected tables per store. Tenant and installation registries, operational branches, inbox, outbox, checkpoints and tenant audit. Metadata-only messaging requires explicit enqueue. No network sync, activation or automatic event capture.
- Migration SQL defines forced RLS and separate grants for gym_cloud, gym_local, gym_platform and gym_local_setup. A distinct migration login must own migration objects. Temporary database logins existed only inside the test clusters. A transaction-local custom setting carries the trusted scope. It cannot authenticate a user or protect against arbitrary SQL execution under a compromised cloud credential.
- Both APIs register only their respective runtime context. No authentication bypass or business endpoints were added.

## Actual results

| Check | Result |
| --- | --- |
| Forced restore with transitive NuGet audit | Passed |
| Nonincremental Release solution build | Passed. 0 warnings, 0 errors |
| xUnit | 65 discovered and passed (44 baseline, 8 additional non-database cases, 13 PostgreSQL cases), 0 failed, 0 skipped |
| Cloud migration 20261228144043_InitialCloud | Generated and reviewed. PostgreSQL parser accepted 76 statements. Applied successfully with gym_migrator. No pending migrations or model changes |
| Local migration 20261228144044_InitialLocal | Generated and reviewed. PostgreSQL parser accepted 82 statements. Applied successfully with gym_migrator. No pending migrations or model changes |
| Health smoke tests without connection strings | Both APIs returned 200 for liveness and 503 for readiness with empty bodies |
| Web and SuperAdmin | Both production builds and lint passed. Neither declares a test script |
| Dependency advisories | No known findings in the transitive NuGet scan of 15 C# projects or either npm audit including development, peer and optional dependencies |
| Git review | Tracked diff and new inventory reviewed. No removed files, credentials identified or remote actions |

## PostgreSQL execution and recovery

Used the [PostgreSQL Windows distribution](https://www.postgresql.org/download/windows/) linked [EDB archive](https://get.enterprisedb.com/postgresql/postgresql-17.12-4-windows-x64-binaries.zip). SHA-256 matched the [published checksum](https://get.enterprisedb.com/postgresql/postgresql-17.12-4-windows-x64-binaries.zip.sha256) before extraction.

`a8cc32b7b87f849fe02f53a07a08f5f3fea1941bd607d347f1454e0502806a08`

Three fresh runs used 127.0.0.1 only, random ports, synthetic records, random temporary credentials and SCRAM authentication. The cluster bootstrap administrator prepared isolated databases and logins. Migration, registry and runtime roles were verified as non-superusers without BYPASSRLS. Tenant tests ran as gym_cloud and gym_local. The provisioning paths used gym_platform and gym_local_setup.

The first run failed during fixture setup because the installation insert omitted the version value. The second passed 63 of 64 cases and exposed the same omission in a negative relationship test. Both statements now supply version 1. The final run also includes a new positive database readiness check. The cross-tenant relationship test now reaches the expected foreign-key error 23503.

All 12 previously skipped cases passed. They cover cloud and local materialization, code uniqueness, pooled connection reuse after commit and rollback, missing and foreign tenant SQL, required fields, composite references, local binding, ownership modification and deletion, stale writes, outbox commit and rollback, inbox replay, foreign origins and audit permissions. The additional readiness test verified both scoped services after migration and provisioning. The earlier unconfigured API endpoint checks remain separate.

Each cluster was stopped. The temporary directory containing the test databases, binaries, credentials and logs was removed and its absence verified. No permanent service, Windows account, firewall or security change was made.

## Limits

These checks cover synthetic loopback workloads. Remote TLS, production role deployment, restore drills, identity validation, activation, adversarial runtime compromise and end-to-end synchronization remain outside this verification. No production database was accessed.

## Files created (22)

- Gymvoryn.Infrastructure/Migrations/Cloud/20261228144043_InitialCloud.Designer.cs
- Gymvoryn.Infrastructure/Migrations/Cloud/20261228144043_InitialCloud.cs
- Gymvoryn.Infrastructure/Migrations/Cloud/CloudDbContextModelSnapshot.cs
- Gymvoryn.Infrastructure/Migrations/InitialSecurity.cs
- Gymvoryn.Infrastructure/Migrations/Local/20261228144044_InitialLocal.Designer.cs
- Gymvoryn.Infrastructure/Migrations/Local/20261228144044_InitialLocal.cs
- Gymvoryn.Infrastructure/Migrations/Local/LocalDbContextModelSnapshot.cs
- Gymvoryn.Infrastructure/Persistence/Factories.cs
- Gymvoryn.Infrastructure/Persistence/GymContext.cs
- Gymvoryn.Infrastructure/Persistence/Model.cs
- Gymvoryn.Infrastructure/Persistence/PlatformRegistry.cs
- Gymvoryn.Infrastructure/Persistence/Records.cs
- Gymvoryn.Infrastructure/Persistence/Registration.cs
- Gymvoryn.Tests/Database/PersistenceTests.cs
- Gymvoryn.Tests/Database/PostgresFixture.cs
- Gymvoryn.Tests/Database/PostgresTests.cs
- docs/architecture/DATABASE_ARCHITECTURE.md
- docs/architecture/DATABASE_SCHEMA.md
- docs/architecture/POSTGRESQL_SECURITY.md
- docs/development/DATABASE_MIGRATIONS.md
- docs/development/DATABASE_SETUP.md
- docs/PHASE_02_COMPLETION_REPORT.md

## Files modified (7)

- Gymvoryn.Cloud.API/Program.cs
- Gymvoryn.Domain/Organizations/Branch.cs
- Gymvoryn.Domain/Organizations/GymDetails.cs
- Gymvoryn.Domain/Organizations/Installation.cs
- Gymvoryn.Domain/Organizations/Tenant.cs
- Gymvoryn.Infrastructure/Gymvoryn.Infrastructure.csproj
- Gymvoryn.Local.API/Program.cs

No files removed.

## Further reading and recommendations

[Architecture](architecture/DATABASE_ARCHITECTURE.md), [schema](architecture/DATABASE_SCHEMA.md), [security](architecture/POSTGRESQL_SECURITY.md), [setup](development/DATABASE_SETUP.md) and [migrations and recovery](development/DATABASE_MIGRATIONS.md).

Only after separate Phase 3 approval, prioritize validated user and installation identities, tenant membership and branch authorization, revocation handling, safe error mapping and end-to-end access tests.
