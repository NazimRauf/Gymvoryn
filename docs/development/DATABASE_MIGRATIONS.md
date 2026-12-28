# EF Core migration procedures

Run from the solution root. Use matching dotnet-ef 10.0.16. CloudFactory reads GYM_CLOUD_MIGRATION. LocalFactory reads GYM_LOCAL_MIGRATION. Supply only temporary migrator secrets and confirm the host, database, owner, login, PostgreSQL version and backup state before applying anything. Neither API uses these variables.

## Generate and review without applying

```powershell
dotnet restore Gymvoryn.slnx
dotnet build Gymvoryn.slnx -c Release
dotnet ef migrations script --project Gymvoryn.Infrastructure -c CloudDbContext -o "$env:TEMP\gym-cloud.sql"
dotnet ef migrations script --project Gymvoryn.Infrastructure -c LocalDbContext -o "$env:TEMP\gym-local.sql"
dotnet ef migrations has-pending-model-changes --project Gymvoryn.Infrastructure -c CloudDbContext
dotnet ef migrations has-pending-model-changes --project Gymvoryn.Infrastructure -c LocalDbContext
```

Check role prerequisites, quoted names, unique constraints, restricted deletes, version checks, grants, forced RLS, deferred triggers and local-only binding. A model diff does not inspect custom SQL. Verify the generated SQL on disposable PostgreSQL before wider use.

## Apply only to an authorized isolated development target

After review, select the corresponding command for the configured target. Do not run both against one database.

```powershell
dotnet ef database update --project Gymvoryn.Infrastructure -c CloudDbContext
dotnet ef database update --project Gymvoryn.Infrastructure -c LocalDbContext
```

Confirm the appropriate __CloudHistory or __LocalHistory entry, then verify runtime permissions, isolation, concurrency and rollback. Remove migration secrets from the process. The integration fixture applies migrations itself and requires initially empty databases.

## Evolve and recover

Generate separate named migrations using the corresponding context and output directory Migrations/Cloud or Migrations/Local. Keep initial migration SQL immutable once applied. Add forward migrations for policy changes. Never use a destructive database reset as a recovery plan.

Before changes take encrypted, access-controlled backups, including schema, policies, roles and required local binding metadata. Test restoration in isolation under a separate authorized account. Review retention and key custody. An initial Down migration removes tables and data. Avoid applying it to populated stores. Prefer a reviewed forward fix or restore to a new isolated database, validate tenant boundaries and operation checkpoints, and coordinate cutover. Never use a cloud-wide backup to recover an individual gym's local store.
