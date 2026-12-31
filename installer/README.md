# Gymvoryn Windows test installer

This directory contains WiX authoring for a per-machine x64 MSI and a reproducible packaging script. The MSI installs self-contained Local API and Device Worker files and places local-portal internet shortcuts on the Desktop and Start Menu. Both services are registered disabled. The installer does not run database migrations, provision credentials, configure a TLS certificate, enable either service, delete customer data, or claim the installation is ready. Setup, repair, and major upgrade leave database/configuration outside Program Files untouched; uninstall removes the product files and service registrations only.

## Current deployment boundary

The Local API uses `ConnectionStrings:LocalDatabase`, and activation needs a temporary, separate `ConnectionStrings:LocalSetup`. Existing installation docs require Local API to run in the Windows profile that owns its bound installation private key, and require HTTPS on loopback with an appropriately trusted certificate. The product has no qualified protected production configuration provider, no customer-facing database/credential wizard, and no installer migration identity. Therefore MSI services remain disabled and this package is an unsigned test package, not a production-ready installer. The build script accepts only a loopback HTTPS origin for shortcuts. It does not create or trust a certificate. Migration identity remains separate and must not be supplied to the runtime services.

The package uses built-in `NT AUTHORITY\LocalService` accounts for both service definitions. This is a low-privilege account choice, but its compatibility with installation-key custody and customer device permissions has not been deployment-qualified. A deployment that needs another service identity requires an approved service-account/profile contract and a protected credential provisioning path; do not put service passwords on the command line, in an MSI property, in a package, or in logs.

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

- Protected machine-bound runtime configuration for LocalDatabase; temporary LocalSetup migration credential lifecycle; no secrets in MSI, registry, process arguments, logs or plaintext production files.
- Explicit service identity/profile and private-key custody decision; current LocalService package selection is not qualified.
- Trusted loopback TLS certificate provisioning and Kestrel endpoint contract. The URL shortcut does not provision either.
- Separate migration operator identity, approved schema backup, reviewed cloud/local migration execution, and readiness checks. MSI never runs migrations.
- Build/test the WiX source against accepted WiX 7.0.1 after the owner-controlled EULA/fee gate; run MSI install/upgrade/repair/uninstall in an isolated Windows VM and verify external user data preservation and rollback.
- Production MSI signing, update-signing trust, service recovery/ACL review, and real installed service start/stop/health qualification.
