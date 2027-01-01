# Installation backup qualification procedure

Status: source is implemented; PostgreSQL backup/restore and Windows deployment are not qualified.

This procedure is for a disposable, synthetic qualification environment only. Do not use a production database, permanent service, or customer data. It does not change Windows security settings.

## Prerequisites

- An owner-approved temporary PostgreSQL 17 cluster bound only to `127.0.0.1`, started as a temporary process rather than a Windows service.
- Trusted loopback TLS with `localhost` and `127.0.0.1` SANs for the installation workflow. Keep certificate validation and revocation checking enabled.
- Two clean databases (`gymvoryn_cloud_test`, `gymvoryn_local_test`) and the existing restricted roles required by `docs/development/DATABASE_SETUP.md`, plus a local `gym_backup_reader` LOGIN. The local backup login must have no role memberships, no `BYPASSRLS`, superuser, role/database creation, replication, database `CREATE`/`TEMP`, schema `CREATE`, or table write privileges.
- Approved PostgreSQL 17 `pg_dump.exe`, `pg_restore.exe`, and `psql.exe` paths and independently checked SHA-256 values. Never use an unverified binary.
- A temporary, restricted output directory and a disposable DPAPI-protected service-profile key ring. No recovery secret or credential goes in source control, argv, transcripts, or logs.

## Run backend and database checks

From normal Visual Studio 2026 Developer PowerShell at the repository root, use the user NuGet cache and secure environment configuration for all eight existing `GYM_TEST_*` connection variables plus `GYM_TEST_LOCAL_BACKUP` (database `gymvoryn_local_test`, user `gym_backup_reader`). Do not put connection strings inline in the command history.

```powershell
$env:NUGET_PACKAGES = 'C:\Users\Techno One IT\.nuget\packages'
$env:GYM_TEST_POSTGRES = '1'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore --logger 'console;verbosity=normal' --diag "$env:TEMP\Gymvoryn-installation-backup-test.diag.log"
$testExit = $LASTEXITCODE
Remove-Item Env:GYM_TEST_POSTGRES
Remove-Item Env:NUGET_PACKAGES
"Backend xUnit exit: $testExit"
```

Retain the test runner's discovered, passed, failed and skipped counts. `LocalBackupReaderCanReadCompleteForcedRlsDatabaseWithoutChangingRuntimeIsolation` verifies SELECT access across public tables, forced RLS, absence of write grants, and unchanged unscoped/scoped `gym_local` behavior. Its actual PostgreSQL execution is mandatory before declaring the RLS backup path qualified.

## Run installation backup and restore checks

1. Start from a fresh disposable local database, apply the local migration chain as `gym_migrator`, and seed only synthetic tenant, branch, installation and application records through authorized setup paths.
2. Provision the already restricted `gym_backup_reader` database login with a separate password. Configure `gym_local`, `gym_local_setup`, and `gym_backup_reader` in the protected local deployment workflow under the final service identity. Keep the temporary passfile service-profile restricted and confirm it is removed when the operation ends.
3. Confirm `pg_dump`, `pg_restore`, and `psql` resolve to the approved PostgreSQL 17 binaries and that the configured hashes match those files. Use a local encrypted destination and the service-account protected recovery-key ring.
4. Run the explicitly authorized local migration/backup command against an existing synthetic installation. Confirm the backup artifact is published only after full archive generation and authenticated encryption verification, then inspect the protected catalog entry and manifest coverage. The command must stop before migrations if role checks, RLS coverage, extension checks, tool hashes, encryption, integrity or storage validation fail.
5. Restore the encrypted archive only into a fresh isolated `gym_stage_<32 lowercase hex>` database through a restricted `gym_recovery_stage` login and the existing `PostgresStage` route. Verify schema, row counts, ledger invariants, local binding, forced RLS, runtime role restrictions and sequences/large objects. There is not yet a protected recovery-stage credential/provider wired into Local API, so this production-flow step is currently blocked and must be done by an authorized isolated qualification harness; it does not permit live cutover.
6. Interrupt a second synthetic backup in the isolated harness, restart the worker, and verify incomplete staging artifacts are cleaned without replacing the previous verified recovery point. Verify catalog/retention cleanup touches only managed artifacts and preserves safety/pre-upgrade copies.
7. Dispose only the temporary databases, cluster and credentials after saving sanitized test output. Do not stop or remove unrelated PostgreSQL processes or databases.

## Current evidence boundary

The implementation has compiled as source. No `pg_dump`/`pg_restore` run, PostgreSQL migration, forced-RLS integration run, actual encrypted database backup, actual restore, service start, activation, MSI install or customer-data recovery was performed in this source batch. A checksum/authenticated envelope verification is not proof that PostgreSQL can restore the archive. Data files outside PostgreSQL and non-exportable Windows/CNG keys are not contained in the database archive.
## Prompt 84 source delta

Protected deployment configuration now has an optional recovery-stage connection and the provisioning flow verifies it as `gym_recovery_stage`. Source provides `LocalInstallationRestoreCoordinator` over the existing encrypted store and `PostgresStage`; it validates a pre-provisioned empty `gym_stage_<32hex>` database and keeps restore staging separate from any cutover. This source was compiled but not executed against PostgreSQL. The current migration command does not invoke this coordinator, so this does not satisfy the pre-migration restorability gate for existing databases. The documented external qualification steps remain required.
## Prompt 85 source wiring

The Local API migration callback now runs the existing isolated restore coordinator against the exact newly published pre-upgrade backup before authorizing an existing-database migration. The coordinator measures default-tablespace volume availability through the protected stage connection and refuses non-default tablespace/reparse layouts. The callback binds evidence to backup ID/hash, owner, isolated stage ID and migration operation. It is compiled source, not executed PostgreSQL evidence. A fresh stage database is consumed by a successful restore; the installer does not yet provision/rotate stage databases automatically.