# Phase 11 completion report

## Status

**PHASE 11 SOFTWARE FOUNDATION — PARTIAL VERIFICATION.** Local encrypted-file and synthetic planning/inspection checks are available. No approved PostgreSQL test environment was configured during this work; real database backup and restore are unverified. No commercial production readiness is claimed.

## Implemented

- `Gymvoryn.Backup` provides owner-scoped contracts, validated policy/schedule calculations, job state transitions, a single-worker file lease, bounded local/removable storage, atomic artifact publication, interrupted-job inspection, retention, restore planning, isolated target contracts, ledger checks and read-only journal reconciliation.
- Versioned streaming AES-256-GCM/HKDF-SHA256 encrypted envelopes have an authenticated final manifest, random per-archive key, versioned RSA-OAEP-SHA256 key wrapping and integrity/truncation checks. Local active key resolution uses a pinned Windows certificate. Recovery-custodian and new-PC custody are not qualified.
- Controlled `pg_dump`/`pg_restore` wrappers validate pinned utility hashes, PostgreSQL 17, safe structured process arguments, restricted roles, endpoint naming, timeouts and cancellation. Neither utility has been executed in this environment. `LogicalDump` is not wired to the worker.
- Cloud branch exports include selected member, membership, finance, device, access and synthetic observation records. The encrypted branch JSONL inspector validates format, owner, category, bounded record size/depth/count, primary identities, duplicates and selected relationships before restore planning. This prevents a malformed scoped export from being treated as inspectable; it is not a database importer.
- The Gym Web Backup Center shows real configured branch catalog/job/policy data and supports authorized export requests, policy configuration, integrity checks and non-destructive restore planning. SuperAdmin monitoring reports branch aggregates without backup contents or key material.

## Explicit limits

There is no restore execution endpoint or live cutover, off-site/network/object storage provider, immutable storage, WAL/PITR, incremental backup, media backup, backup email/SMS, platform DR API, full synchronization-state export, or measured RPO/RTO. Branch backup coverage is limited to the tables listed in [backup architecture](architecture/BACKUP_ARCHITECTURE.md); it excludes files/media, credentials, raw biometrics and private keys. Export manifests do not carry per-table row counts, so a trusted/authorized exporter returning an incomplete query result cannot be distinguished from a legitimately empty category by the inspector. `BranchInspection` verifies shape, scope, identities and selected foreign keys, not a database-wide completeness proof.

The current non-API restore boundary is `Gymvoryn.Backup/Recovery.cs` (`RestoreEngine`, `PostgresStage`) and the implemented owner-facing route is `Gymvoryn.Infrastructure/Identity/BackupApi.cs` (`MapBackups`, verify/plan only). `Gymvoryn.Backup/PostgresTools.cs` defines the pinned `pg_dump` and isolated `pg_restore` process boundary; it has not executed and `LogicalDump` is not wired to a provider. `Gymvoryn.Backup/RecoveryKeys.cs` and `BackupBinding.Keys` in `BackupApi.cs` describe the machine certificate wrapper path, but the separate recovery custodian workflow is not exposed/qualified. The local catalog in `Gymvoryn.Backup/LocalStore.cs` is JSON plus an exclusive file lease, not a durable transactional database job queue. Reparse-point checks are present, but filesystem race/crash behavior is unqualified.

Financial ledger/reconciliation helpers are unit-level checks, not real database restore verification. New-computer activation, device credential replacement and authoritative sync reconciliation remain operational blockers.

## Verification

Full backend run: 283 discovered, 241 passed, 42 PostgreSQL-dependent skipped, 0 failed. This includes 6 focused branch-inspection cases; those were not double-counted. Gym Web: 29 passed. SuperAdmin: 18 passed. Combined: 330 discovered, 288 passed, 42 skipped, 0 executed failures. The full `.slnx` Release build passed with 0 warnings and 0 errors. Both React production builds and application ESLint checks passed; shared frontend ESLint, disconnected local bundle checks, and local Chrome API-outage/theme workflows for both apps passed. NuGet advisory scan reported no vulnerable packages in all 15 C# projects. Both npm audits reported 0 vulnerabilities. `git diff --check` passed (line-ending notices only).

The file-level encryption and synthetic restore/planning tests do not count as PostgreSQL backup or restore. No real database test was available or run. The local test host stalled before results inside the restricted sandbox; the approved focused/full test invocations outside it completed successfully.

## Phase 12 starting point

Start only after explicit authorization. First provision an approved isolated PostgreSQL 17 test environment, run actual `pg_dump` → encrypted artifact → verification → isolated `pg_restore`, and qualify RLS, restricted roles, ledger and synchronization invariants. Then implement an authorized restore execution/reconciliation workflow with safe cutover controls and independently tested recovery-key custody. Do not remove existing release blockers based on synthetic tests.

## Local checkpoints

Phase 11 checkpoints in history: `9816b2c` contracts/policy, `f334cb8` encryption and PostgreSQL process boundary, `65de080` local storage/jobs/retention, `27e069b` restore plan and isolation, `53a94bf` reconciliation checks, `895f6f4` branch workers/API/UI/aggregate monitoring, and `4a47bf3` branch archive validation.
