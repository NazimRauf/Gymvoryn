# Phase 6 verification report

Baseline 82fbceb. All 17 projects retained. No production database, deployment, permanent service or remote publication. The local checkpoint containing this report identifies the verified revision.

## 6A · Core

The existing Sync project implements a signed installation protocol. CloudSync and LocalSync extend Inbox, Outbox and Checkpoints. The cloud adds serialized per-tenant feed heads and scoped changes. PostgreSQL triggers capture authorized edits atomically. Local branch name and address edits can travel both ways after bootstrap. Gym identity, regional settings and preferences flow from cloud. No private authentication material is replicated.

POST /api/v1/installation/sync handles bootstrap, push, pull, ack and status. See [protocol](architecture/SYNCHRONIZATION.md), [ownership](architecture/SYNC_DATA_OWNERSHIP.md) and [security](security/SYNC_SECURITY.md).

## 6B · Operations

Local API hosts an opt-in Windows background worker using CNG, a PostgreSQL lease, bounded batches, cancellation, backoff and authenticated heartbeat. A two-row scoped snapshot with a protected cursor recovers an expired checkpoint. Pending edits are retained for [owner review](architecture/CONFLICT_RESOLUTION.md).

Gym Web uses GET /api/v1/gym/sync and POST /api/v1/gym/sync/{id}. SuperAdmin uses GET /api/v1/platform/tenants/{tenant}/sync. The pages display last reported observations. Owner requests wait for worker contact. Screenshots show isolated browser fixtures.

[Gym Sync Center](frontend/screenshots/gym-sync.png) · [SuperAdmin monitoring](frontend/screenshots/platform-sync.png)

## Verification

| Check | Result |
| --- | --- |
| Full Release rebuild | 0 errors, 0 warnings |
| .NET | 106 passed including 29 PostgreSQL facts and 3 browser facts |
| React tests | Web 14 and SuperAdmin 13 passed |
| Combined | 133 passed, 0 failed, 0 skipped |
| Real PostgreSQL | Both migration paths, restricted runtime, forced RLS regression suite and sync scenarios passed |
| Both React builds and ESLint | Passed including shared lint and disconnected local asset smoke check |
| Advisories | No known vulnerabilities reported by npm audits or transitive NuGet checks across 15 C# projects |

Temporary loopback PostgreSQL 17.12 used synthetic data and disposable credentials. The browser harness exercised activation, worker contention, authenticated monitoring and command submission. The integration suite covered rollback, simultaneous duplicate uploads, changed replay, acknowledgment loss, repeated simulated transport failures, corrupted bootstrap, cloud conflict resolution and cursor expiry. The independent branch writer hit the expected lock timeout and the rollback left consecutive feed revisions.

Earlier runs exposed a shared test clock leak and test setup errors around modification timestamps and reuse of a failed context. The tests restore the clock, use valid versioned writes and open fresh contexts after failure. Database controls remain intact. The solution formatter reported workspace loading warnings. The Release compiler reported none. Vite warned that it would leave the temporary external output directory intact. A fresh directory was used.

## Limits

Production offline human authentication remains disabled. Offline edits were exercised through the trusted persistence path. No full-day elapsed outage, destructive power-cut test, production load test or real WAN qualification was performed. The owner cloud-choice flow was tested end to end. The local-choice flow lacks equivalent dedicated coverage. No physical deletion is supported for these records. Credential generation changes require approved re-binding. Rotation is operator controlled. Retention, capacity planning and key recovery need operational review.

See [test procedure](development/SYNC_TESTING.md) and [recovery](deployment/SYNC_RECOVERY_GUIDE.md).

## File inventory

### Created

- Gymvoryn.Infrastructure/Migrations/Cloud/20261229010000_CloudSync.cs
- Gymvoryn.Infrastructure/Migrations/Local/20261229010001_LocalSync.cs
- Gymvoryn.Sync/CloudEngine.cs
- Gymvoryn.Sync/Cycle.cs
- Gymvoryn.Sync/Hosting.cs
- Gymvoryn.Sync/LocalEngine.cs
- Gymvoryn.Sync/Monitoring.cs
- Gymvoryn.Sync/Protocol.cs
- Gymvoryn.Sync/Worker.cs
- Gymvoryn.Tests/Database/SyncTests.cs
- docs/PHASE_06_COMPLETION_REPORT.md
- docs/architecture/CONFLICT_RESOLUTION.md
- docs/architecture/SYNCHRONIZATION.md
- docs/architecture/SYNC_DATA_OWNERSHIP.md
- docs/deployment/SYNC_RECOVERY_GUIDE.md
- docs/development/SYNC_TESTING.md
- docs/frontend/screenshots/gym-sync.png
- docs/frontend/screenshots/platform-sync.png
- docs/security/SYNC_SECURITY.md
- frontend/SyncCenter.tsx

### Modified

- Gymvoryn.Cloud.API/Gymvoryn.Cloud.API.csproj
- Gymvoryn.Cloud.API/Program.cs
- Gymvoryn.Infrastructure/Gymvoryn.Infrastructure.csproj
- Gymvoryn.Infrastructure/Identity/IdentityHosting.cs
- Gymvoryn.Infrastructure/Identity/InstallationEndpoints.cs
- Gymvoryn.Infrastructure/Identity/InstallationProtocol.cs
- Gymvoryn.Infrastructure/Identity/InstallationRegistry.cs
- Gymvoryn.Local.API/Gymvoryn.Local.API.csproj
- Gymvoryn.Local.API/Program.cs
- Gymvoryn.Sync/Gymvoryn.Sync.csproj
- Gymvoryn.Tests/Database/ActivationBrowserTests.cs
- Gymvoryn.Tests/Database/ActivationTests.cs
- Gymvoryn.Tests/Database/BrowserTests.cs
- Gymvoryn.Tests/Database/IdentityTestHost.cs
- Gymvoryn.Tests/Database/PersistenceTests.cs
- Gymvoryn.Web/tests/browser.mjs
- frontend/Organizations.tsx
- frontend/Workspace.tsx
- frontend/checks.tsx
- frontend/organizations.css

No files removed.
