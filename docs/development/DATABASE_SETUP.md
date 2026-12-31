# Development and isolated test setup

Use .NET 10 targets, an SDK compatible with the solution, EF tools 10.0.16, and a supported PostgreSQL server with PL/pgSQL and gen_random_uuid. PostgreSQL 17 is the suggested test target. No Windows service installation, new privileged account or security setting is required by the application. Have an authorized DBA prepare clean databases and the restricted roles in [PostgreSQL security](../architecture/POSTGRESQL_SECURITY.md). Use SCRAM authentication and verified TLS for remote connections. Never commit secrets.

Phase 3 also requires the restricted cloud-only gym_console login before migration. See [administrator provisioning](ADMIN_PROVISIONING.md) for privileges, configuration and enrollment.

## Development

1. Prepare gymvoryn_cloud_dev and gymvoryn_local_dev as independent databases. Limit connection privileges and public schema access. Ensure the migrator has authority over the public schema and can create the migration objects. No API role should own the database or schema.
2. Follow [migration procedures](DATABASE_MIGRATIONS.md). Provide runtime connection strings using .NET user secrets or environment variables ConnectionStrings__CloudDatabase for Cloud.API and ConnectionStrings__LocalDatabase for Local.API. Only supply the relevant credential to each process. Use the exact runtime usernames. Disable sensitive error details and parameter logging. Do not disable pool resets.
3. Provision the cloud tenant under an authorized policy using gym_platform. For an isolated local installation, use gym_local_setup to insert exactly one local_binding row with the authorized tenant and installation IDs, then the matching tenant. The trusted provisioning workflow must create the scoped branch before registering the matching installation. No public provisioning or activation endpoint exists.
4. Use /health/live for process status and /health/ready for database readiness. Missing configuration should return 503 without a diagnostic body. No request header provides identity.

## Integration tests

Use an explicitly approved disposable server at 127.0.0.1. Create two empty dedicated databases named gymvoryn_cloud_test and gymvoryn_local_test. The fixture refuses other host and database names, unexpected users and populated public schemas. Prepare the following connection strings in the test process using a secure environment provider. Never copy production credentials.

| Environment variable | Database | Login |
| --- | --- | --- |
| GYM_TEST_CONSOLE | gymvoryn_cloud_test | gym_console |
| GYM_TEST_CLOUD_MIGRATOR | gymvoryn_cloud_test | gym_migrator |
| GYM_TEST_LOCAL_MIGRATOR | gymvoryn_local_test | gym_migrator |
| GYM_TEST_CLOUD_REGISTRY | gymvoryn_cloud_test | gym_platform |
| GYM_TEST_LOCAL_REGISTRY | gymvoryn_local_test | gym_local_setup |
| GYM_TEST_CLOUD_RUNTIME | gymvoryn_cloud_test | gym_cloud |
| GYM_TEST_LOCAL_RUNTIME | gymvoryn_local_test | gym_local |

Only after verifying isolation, run in PowerShell

```powershell
$env:GYM_TEST_POSTGRES = '1'
dotnet test Gymvoryn.Tests -c Release
```

The fixture applies migrations and writes synthetic rows. There is no automatic cleanup or destructive reset. Each repeat needs a fresh isolated pair. Without explicit opt-in PostgreSQL tests report skipped. With opt-in, invalid configuration fails setup. Never count skipped tests as verification.

## Phase 12 report worker qualification addition

The current Phase 12 report worker migration expects an operator-provisioned `gym_report_worker` LOGIN with `NOINHERIT`, `NOSUPERUSER`, `NOBYPASSRLS`, `NOCREATEROLE`, and `NOCREATEDB`, no role memberships, and only CONNECT before the cloud migration grants the required table/column rights and policies. Do not reuse `gym_cloud` as a qualification substitute. A dedicated report-worker PostgreSQL integration fixture does not yet consume `GYM_TEST_CLOUD_REPORT_WORKER`; merely setting that variable will not test the worker role. A fixture change is required to parse and validate that connection against the exact loopback test database and restricted login, then execute role/RLS/claim/artifact assertions. Never write a connection string or password to source control, transcript, command-line SQL, or logs. This identity/migration combination is still unexecuted.

Normal Visual Studio 2026 Developer PowerShell, after an authorized operator has already prepared clean dedicated loopback databases `gymvoryn_cloud_test` and `gymvoryn_local_test`, and secure environment configuration has set the seven existing `GYM_TEST_*` variables:

```powershell
$env:GYM_TEST_POSTGRES = '1'
$env:NUGET_PACKAGES = 'C:\Users\Techno One IT\.nuget\packages'
$env:VSTEST_CONNECTION_TIMEOUT = '30'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore --blame-hang-timeout 90s --diag "$env:TEMP\Gymvoryn-phase12-postgres-qualification.diag.log"
$testExit = $LASTEXITCODE
Remove-Item Env:GYM_TEST_POSTGRES
Remove-Item Env:VSTEST_CONNECTION_TIMEOUT
Remove-Item Env:NUGET_PACKAGES
"Backend qualification exit: $testExit"
```

Before running, confirm the fixture in `Gymvoryn.Tests/Database` still refuses non-loopback hosts, non-test database names, unexpected role names and populated public schemas. Use synthetic rows only. No automatic drop/cleanup occurs; a DBA must dispose only the authorized temporary pair and temporary credentials after saving sanitized results. This command applies existing migrations through tests; it does not create roles, start servers, install services, change firewall rules, or reset a database. It does not yet qualify the dedicated report-worker role because the test fixture does not consume its connection variable. No approved endpoint or PostgreSQL commands were available in the Prompt 65 execution.
