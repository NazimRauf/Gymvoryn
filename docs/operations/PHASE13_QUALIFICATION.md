# Phase 13 consolidated qualification procedure

This procedure separates source checks from operational qualification. Use synthetic data and disposable, isolated test systems only. Never point a test at a production database, customer installation, or real device. Do not change Windows security settings or execution policy to make a step pass.

## 1. Record the source and prerequisites

From the repository root in Visual Studio 2026 Developer PowerShell:

```powershell
$git = 'C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\CommonExtensions\Microsoft\TeamFoundation\Team Explorer\Git\cmd\git.exe'
& $git rev-parse HEAD
& $git status --short
 dotnet --info
```

Record the exact commit, SDK/MSBuild versions, source status, and test output. Do not include private files in test data or artifacts.

## 2. Backend xUnit and PostgreSQL

Without an approved disposable PostgreSQL pair, run the backend suite normally; database-gated tests may report skipped and must remain separate from passes:

```powershell
$env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore --logger 'console;verbosity=normal'
$testExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES -ErrorAction SilentlyContinue
"Backend xUnit exit: $testExit"
```

For database qualification, an authorized operator must first prepare a fresh loopback-only PostgreSQL test instance, empty `gymvoryn_cloud_test` and `gymvoryn_local_test`, restricted migration/runtime/report-worker roles, and the eight test connection variables listed in [DATABASE_SETUP.md](../development/DATABASE_SETUP.md). Use SCRAM, temporary credentials through a secure process environment provider, synthetic data, and no service installation/firewall changes. Confirm the fixture still rejects non-loopback hosts, other database names, wrong roles, and populated public schemas. Then:

```powershell
$env:GYM_TEST_POSTGRES = '1'
$env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'
$env:VSTEST_CONNECTION_TIMEOUT = '30'
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore --blame-hang-timeout 90s --diag "$env:TEMP\Gymvoryn-phase13-postgres.diag.log" --logger 'console;verbosity=normal'
$testExit = $LASTEXITCODE
Remove-Item Env:GYM_TEST_POSTGRES,Env:VSTEST_CONNECTION_TIMEOUT,Env:NUGET_PACKAGES -ErrorAction SilentlyContinue
"PostgreSQL backend exit: $testExit"
```

Save sanitized counts, migration output, role/RLS assertions, and diagnostic logs. Recreate fresh test databases for repeat runs; do not use a destructive reset against shared databases. This qualifies only the exact commit run.

## 3. Frontend and application builds

```powershell
Push-Location .\Gymvoryn.Web
npm.cmd run test -- --run
npm.cmd run build
npm.cmd run lint
Pop-Location
Push-Location .\Gymvoryn.SuperAdmin
npm.cmd run test -- --run
npm.cmd run build
npm.cmd run lint
Pop-Location
$env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'
dotnet build .\Gymvoryn.slnx -c Release --no-restore
$buildExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES -ErrorAction SilentlyContinue
"Release build exit: $buildExit"
```

Record each app’s counts and exit codes independently. Then perform available authenticated browser workflows with approved synthetic accounts, covering tenant/branch boundaries, appearance precedence, reports/downloads, member search, payment and attendance paths. Never use credentials from private handover files. If no browser runtime or safe test account is available, record the workflow as unavailable.

## 4. WiX owner gate and isolated installer qualification

Before using WiX 7 binaries, the owner must review the [official WiX v7 EULA and maintenance-fee terms](https://docs.firegiant.com/wix/osmf/) and [official FAQ](https://docs.firegiant.com/wix/osmf/faq/). Current official terms require EULA acceptance (`wix7`) before building even if fee-exempt. The fee applies to revenue-generating binary use with at least US$10,000 annual gross revenue; coverage or exemption must be determined by the owner. The FAQ says existing paid maintainer support/maintenance is exempt. No fee status is assumed here.

The owner may install the pinned CLI and explicitly accept the EULA only after review:

```powershell
$toolDir = Join-Path $env:LOCALAPPDATA 'Gymvoryn\wix-tools'
dotnet tool install --tool-path $toolDir wix --version 7.0.1
& (Join-Path $toolDir 'wix.exe') eula accept wix7
```

An already approved WiX license decision, product-approved RTF license, and approved loopback HTTPS origin are required. Example test-MSI command, with owner-selected values:

```powershell
.\installer\Build-TestInstaller.ps1 `
  -Version 1.0.0 `
  -LocalOrigin https://localhost:55443/ `
  -WiXFeeStatus Exempt `
  -ProductLicenseRtf 'C:\approved\Gymvoryn-License.rtf' `
  -AcceptWiXEula
```

Use `Covered` only with the owner-held coverage evidence path. This produces an **unsigned test MSI**, not a release installer. First validate the MSI in a disposable Windows VM with no customer data: install, inspect service registration (both services must remain disabled), repair, upgrade, uninstall, and confirm only MSI-owned files/service registrations were changed and an external synthetic database/config directory remains intact. Capture MSI hash, logs, and VM results. Do not run these operations on a customer computer. No real production database config, migrations, TLS certificate, or service profile is supplied by this package.

## 5. Backup/restore and update qualification

Use [RECOVERY_TESTING.md](RECOVERY_TESTING.md) and an isolated PostgreSQL pair. Create synthetic source data, create and integrity-check backups, restore into a fresh isolated target, verify RLS/roles/financial/sync invariants and actual duration, and preserve the source. Do not mark recovery or RPO/RTO qualified from file encryption tests alone.

Current source includes a bounded HTTPS feed reader and a signed-stager adapter, plus synthetic tests for redirect/origin rejection and package revalidation. These adapters are not registered by a hosted runner. No bounded nonterminal-operation enumeration/runner, deployment trust provisioning, MSI handoff, pre-upgrade backup coordinator, service lifecycle, post-upgrade health evaluator, or rollback controller is available. Do not execute an update test until these integrations and a legitimate test signing key/package exist. In a disposable VM, future qualification must reject unsigned/tampered packages, stage only after signature and digest validation, keep credentials private, make a pre-upgrade recovery point, coordinate services, verify readiness after upgrade, and restore/rollback safely on failure. No production signing key or credential is present in this repository.

After the approved source adapters and test host are available, use the following exact bounded focused invocation from normal Visual Studio 2026 Developer PowerShell. The current sandbox VSTest host matches the test assembly but stalls before test discovery/results, so keep the owner-run output separate and retain the exit code:

```powershell
$env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'
dotnet build .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Test assembly build failed.' }
dotnet test .\Gymvoryn.Tests\Gymvoryn.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~Gymvoryn.Tests.Updates' --logger 'console;verbosity=normal'
$updateExit = $LASTEXITCODE
Remove-Item Env:NUGET_PACKAGES -ErrorAction SilentlyContinue
"Focused update xUnit exit: $updateExit"
```

## 6. Performance and hardware

Measure startup, dashboard, search, payment, attendance, report generation, API latency, and memory only with an instrumented build, approved synthetic tenant/database, and browser runtime. Record hardware, cold/warm conditions, dataset sizes, percentiles, and allocations. Frontend build time, unit-test time, or unseeded API launches are not runtime measurements.

Physical device tests require individually documented vendor contracts and qualified hardware. Preserve device catalog candidates and synthetic evidence separately. Do not use this procedure to enable physical writes or offline authentication.
