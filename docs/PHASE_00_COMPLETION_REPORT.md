# Gymvoryn Phase 0 completion report

Verified on 2026-12-28 on Windows with .NET SDK 11.0.101 targeting net10.0 and Node 26.14.0. Scope ends at Phase 0.

## Changes

- Preserved all 17 solution projects, comprising 15 C# projects and two React projects. No application source was rewritten.
- Added the missing ProjectReference to Gymvoryn.Devices.Core in Gymvoryn.Devices.ZK.Push/Gymvoryn.Devices.ZK.Push.csproj.
- Added Gymvoryn.slnLaunch with the three shared startup groups below. Preserved the ignored Gymvoryn.slnLaunch.user file. Its old New Profile starts all projects, including libraries. Select a named shared profile instead.
- Extended .gitignore for IDE caches, build and test artifacts, local configuration, credentials, database files and sidecars. Verified representative exclusions with git check-ignore, including node_modules, .vs, .env, certificates and database files.
- Retained the three Phase 0 regression tests in Gymvoryn.Tests/Unit/EntityLifecycleTests.cs. Removed Gymvoryn.Tests/UnitTest1.cs after confirming its only Fact had an empty body.
- Added docs/PHASE_00_COMPLETION_REPORT.md.

## Dependencies and security

- Fresh dotnet restore Gymvoryn.slnx with --force, --no-http-cache, an empty temporary packages directory and NuGetAuditMode=all succeeded for 15 projects. Configured sources were nuget.org and the Visual Studio offline source.
- The mixed solution package listing returned exit 1 because NuGet cannot audit .esproj files. Repeated dotnet list package --vulnerable --include-transitive --no-restore using a temporary solution containing all 15 C# projects. Exit 0 with zero known vulnerable packages across all 15.
- npm audit including development, optional, peer and transitive dependencies returned exit 0 in each React project. Each reported 262 dependencies and zero advisories at every severity. Results reflect available advisories on the verification date.
- No security controls, certificate trust or dependency versions were changed.

## Release verification

- dotnet build Gymvoryn.slnx -c Release --no-restore --no-incremental succeeded against the fresh restore with zero warnings and zero errors.
- dotnet test Gymvoryn.Tests -c Release --no-build passed 9 of 9 with zero failures or skips. Four base entity tests, two tenant tests and three lifecycle tests remain. The previous count of ten included the empty placeholder.
- npm run build and npm run lint passed separately for Gymvoryn.Web and Gymvoryn.SuperAdmin. Neither package defines a test script.

## Startup and limitations

Validated shared profile JSON, Start actions, solution membership and file paths. Launched matching Release processes and Vite directly on loopback, then stopped them. Visual Studio UI selection and debugger attachment were not exercised.

| Shared profile | Observed result |
| --- | --- |
| Local API + Gym Web | Development GET /openapi/v1.json on 5148 and Web / on 5173 both returned 200. |
| Cloud API + SuperAdmin | Development GET /openapi/v1.json on 5059 and SuperAdmin / on 5173 both returned 200. |
| Device Worker | Production host started and logged two service heartbeats five seconds apart. |

The pairs ran separately. HTTP-only launches logged missing HTTPS redirect port warnings. With the HTTPS launch URLs, Kestrel bound both listeners and HTTP returned 307 to port 7035 for Local and 7157 for Cloud. The local development certificate exists but is untrusted. Trusted browser TLS remains unverified. No validation bypass was used. Smoke tests cover startup, not business endpoints or physical devices.

## Local Git baseline

Reviewed the staged inventory and scanned staged text for credential indicators. Matches included ignore rules, a user-secrets identifier, cancellation tokens and js-tokens package references. No apparent credentials or local build outputs were identified. Both PNG assets had identical SHA-256 hashes. The initial local snapshot includes 79 files with this report. Git had no configured author, so the commit uses a command-scoped Codex identity. No push or publication. No Phase 1 work.
