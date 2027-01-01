# Gymvoryn Windows test installer

This directory contains WiX authoring for a per-machine x64 MSI and a reproducible packaging script. The MSI installs self-contained Local API and Device Worker files and places local-portal internet shortcuts on the Desktop and Start Menu. Both services are registered disabled. The installer does not run database migrations, provision credentials, configure a TLS certificate, enable either service, delete customer data, or claim the installation is ready. Setup, repair, and major upgrade leave database/configuration outside Program Files untouched; uninstall removes the product files and service registrations only.

## Current deployment boundary

The Local API uses `ConnectionStrings:LocalDatabase`, and activation needs a temporary, separate `ConnectionStrings:LocalSetup`. Existing installation docs require Local API to run in the Windows profile that owns its bound installation private key, and require HTTPS on loopback with an appropriately trusted certificate. A confirmed post-MSI bootstrap now provisions encrypted configuration using hidden console prompts, checks both separate database roles, validates a selected preinstalled TLS certificate, and stores an operator activation code plus the explicitly supplied cloud origin under the service identity's DPAPI profile. It does not provision database roles, create or trust certificates, run migrations, or start either service. Therefore MSI services remain disabled and this package is an unsigned test package, not a production-ready installer.

The MSI initially registers both services under built-in `NT AUTHORITY\LocalService`; a separate confirmed bootstrap can convert the stopped/disabled entries to the dedicated `GymvorynService` local identity. Conversion, profile ACLs and installation-key access have not been exercised on an installed system. Do not put service passwords on the command line, in an MSI property, in a package, or in logs.

## WiX 7 owner-controlled gate

WiX 7.0.1 is the current stable SDK selected for this authoring. Its official SDK project is `WixToolset.Sdk/7.0.1`; the standard wizard is `WixToolset.UI.wixext/7.0.1`. The project does not accept WiX terms automatically. WiX v7 requires an explicit EULA acceptance (ID `wix7`) before build even when an organization is fee-exempt. Its official maintenance-fee terms state the fee applies to revenue-generating use of binary releases at annual gross revenue of at least US$10,000; official FAQ tiers are US$120/480/720 per year (or US$10/40/60 monthly) by organization size. The owner must determine coverage/exemption and accept the applicable EULA before running packaging. No tool was installed and no EULA was accepted by this work.

After the owner reviews the official [WiX maintenance-fee/EULA terms](https://docs.firegiant.com/wix/osmf/) and [fee FAQ](https://docs.firegiant.com/wix/osmf/faq/), an explicit local tool install and EULA acceptance can be performed with:

```powershell
$toolDir = Join-Path $env:LOCALAPPDATA 'Gymvoryn\wix-tools'
dotnet tool install --tool-path $toolDir wix --version 7.0.1
& (Join-Path $toolDir 'wix.exe') eula accept wix7
```

That optional tool installation is not required for SDK-style `dotnet build`, which restores the pinned WiX SDK and UI extension packages. It is shown only as the explicit owner-controlled path for the standalone WiX CLI.

## Build an unsigned test package

Prerequisites: .NET SDK 10, Node dependencies already present under `Gymvoryn.Web/node_modules`, an approved product license RTF, an owner-confirmed WiX fee state (`Covered` with retained evidence, or `Exempt`), and an owner having reviewed/accepted WiX EULA `wix7`. This script publishes Local API and Device Worker self-contained for win-x64, builds the Gym Web local mode, embeds the resulting static files under Local API `wwwroot`, and builds the MSI. It does not launch or install services.

```powershell
.installer\Build-TestInstaller.ps1 `
  -Version 1.0.0 `
  -LocalOrigin https://localhost:55443/ `
  -WiXFeeStatus Exempt `
  -ProductLicenseRtf C:\approved\Gymvoryn-License.rtf `
  -AcceptWiXEula
```

For a covered organization use `-WiXFeeStatus Covered -WiXCoverageEvidence <owner-held proof file>`. The script refuses missing EULA gesture, fee state/evidence, license, local URL, publish executables or an embedded credential/private-key file. Output is named `artifacts\installer\Gymvoryn-Test-<version>-unsigned.msi`. It is not code-signed and must not be distributed as a production release.

## Remaining release gates

- Protected configuration source exists, but database role provisioning and runtime/migration credential rotation/revocation workflows remain unimplemented and unqualified; no secrets in MSI, process arguments, logs or plaintext production files.
- Dedicated service identity/profile provisioning source exists; Windows execution, profile ACLs and authorized installation-key enrollment remain unqualified.
- Trusted loopback TLS certificate must be provisioned by an authorized operator; source validates the selected certificate and configures the HTTPS host but does not issue/trust certificates.
- Separate migration operator identity, approved schema backup, reviewed cloud/local migration execution, and readiness checks. MSI never runs migrations.
- Build/test the WiX source against accepted WiX 7.0.1 after the owner-controlled EULA/fee gate; run MSI install/upgrade/repair/uninstall in an isolated Windows VM and verify external user data preservation and rollback.
- Production MSI signing, update-signing trust, service recovery/ACL review, and real installed service start/stop/health qualification.

## Confirmed post-install bootstrap stages

The MSI continues to install both services disabled. After the owner reviews/accepts the applicable WiX terms and installs the MSI, an elevated local administrator can run these separate source bootstrap steps:

```powershell
$target = Join-Path $env:ProgramFiles 'Gymvoryn'
.\installer\Bootstrap.ps1 -TargetPath $target -ProvisionServiceIdentity -ConfirmGymvorynBootstrap
.\installer\Bootstrap.ps1 -TargetPath $target -ProvisionLocalDeployment -ConfirmGymvorynBootstrap
```

The first stage provisions the dedicated `GymvorynService` account and assigns the two stopped/disabled service registrations. The second stage uses hidden console input for separate `gym_local` and `gym_local_setup` connection strings. It verifies both database roles are non-superuser, non-bypass, non-role/database-creating and have no role memberships; it verifies a current LocalMachine TLS certificate with private-key access, server-auth EKU, `localhost`/`127.0.0.1` SANs, trusted chain and online revocation status; then it atomically writes the authenticated Data Protection payload under the service profile. Credentials are not passed on argv or printed. The machine TLS certificate and database/roles must already be provisioned by an authorized operator; these stages do not create or trust them.

The generated service-account provisioning credential remains only in machine LSA private data through protected configuration, authorized migrations, activation, and service-readiness verification. It is cleared only by the final `--complete-local-initialization` command after both services are running and the Local API verifies trusted HTTPS readiness and license state. The protected settings default to `%LOCALAPPDATA%\Gymvoryn\deployment.gvc` for the service identity, with its key ring under `%LOCALAPPDATA%\Gymvoryn\DataProtection`. Local API service mode reads those defaults and keeps `/health/live` and `/health/ready` available after a permitted start.

**These commands do not run migrations or start either service.** The migration command now refuses to proceed because neither existing backup exporter proves complete installation-wide coverage. The current branch JSONL export and six-table logical dump do not satisfy the pre-migration gate. Authorized CNG enrollment remains the existing non-exportable LocalActivation flow under the service identity and still needs a supported post-migration activation workflow. No live provisioning is performed by source validation or tests.

## Prompt 83 backup integration status

Protected local configuration now includes the installation-scoped encrypted backup directory, restricted `gym_backup_reader` connection and approved PostgreSQL utility path/hash pins. Existing-install migration and update backup gates use the full archive source and encrypted LocalStore; local backup reader grants are scoped to that dedicated login and keep forced RLS intact. Pre-migration backup publication is recorded in the protected catalog. The command remains a separate, explicitly authorized step and does not start services or complete activation. A real PostgreSQL backup, isolated pg_restore, full deployment, MSI and service-readiness operation are still unqualified; see `docs/deployment/INSTALLATION_BACKUP_QUALIFICATION.md`.
## Prompt 85 post-MSI service lifecycle source

`Bootstrap.ps1 -TargetPath $target -InitializeServices -ConfirmGymvorynBootstrap` now provides an explicit elevated post-configuration startup action. It checks both SCM service executable paths and their shared `GymvorynService` identity, verifies the protected service profile files are present, starts Local API first, waits with bounded timeouts for its default-trust HTTPS `/health/ready`, invokes the existing interactive activation command if `/health/license` is not valid, then starts Device Worker and requires final live/database/license and SCM-running checks. Failure stops only the two named services and restores disabled start modes where they were disabled; application files and databases are not removed. This does not perform database migrations. The command is source-only and has not been run on Windows.

Existing-database migrations require the restore verifier callback after backup publication. The production Local API/MSI currently does not wire that callback, so the migration runner refuses existing-database migration. Fresh migration must complete before service initialization. No live service start/activation or PostgreSQL qualification is implied by these source changes.
Prompt 85 final update: Local API's existing-database migration path now invokes the isolated restore coordinator and rejects migration without evidence bound to the exact operation and backup. `-InitializeServices` is an explicit post-MSI operator action that assumes migrations and protected deployment configuration are complete. The MSI does not launch it automatically. No PostgreSQL or Windows service test has run; updater lifecycle remains unqualified.
For the guided post-MSI initialization, after confirming the correct local database, branch invitation, trusted TLS, service identity, and (for existing databases) protected backup and isolated restore-stage credentials, an elevated administrator may run:

```powershell
$target = Join-Path $env:ProgramFiles 'Gymvoryn'
.\installer\Bootstrap.ps1 -TargetPath $target -InitializeInstallation -ConfirmGymvorynBootstrap
```

The command sends only fixed authorization switches to the Local API executable. It reads the service password only from machine LSA private data to run the protected `--migrate-local` workflow as `GymvorynService`; it does not pass a password on the command line. It then starts Local API, verifies database readiness over system-trusted TLS, runs the hidden interactive activation workflow when needed, starts Device Worker, rechecks license/readiness, and only then clears the LSA retry credential. If a step fails, services are stopped and files/database are preserved; the LSA retry credential remains for controlled recovery. Existing-database migration refuses to continue unless the Local API's isolated restore-verification callback succeeds. This flow has not been run against Windows services or PostgreSQL and does not constitute installer qualification.