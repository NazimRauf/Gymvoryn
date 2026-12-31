# Requirements index

This file is a durable index. Phase-specific checklists remain authoritative for detailed status and evidence.

- [Phase 12 — reporting and business analytics](PHASE_12_REQUIREMENTS.md): active; incomplete; each item is tracked as implemented, unit verified, database verified, partially implemented, deferred or unavailable.
- [Themes and animation](THEME_AND_ANIMATION_REQUIREMENTS.md): mandatory Phase 13 acceptance scope; deferred and not implemented. Do not begin Phase 13 without owner authorization.
- [Bidirectional device synchronization](../architecture/BIDIRECTIONAL_DEVICE_SYNC.md): mandatory commercial release requirement; physical writes remain disabled pending exact documentation and qualification.
- [Release blockers](../RELEASE_BLOCKERS.md): cross-phase unresolved blockers, including PostgreSQL/RLS, backup recovery, vendor/hardware, offline authentication and disconnected financial posting.

## Preservation invariants

- Keep all 17 solution projects and 74 ZKTeco/Hikvision/Dahua device candidates.
- Preserve tenant/branch ownership, forced RLS, restricted runtime roles, MFA, audit, licensing, protected credentials and offline-first contracts.
- Never claim a skipped test passed. Separate unit, database, synthetic, manufacturer-documented and physical evidence.
- Do not push, read private login files, weaken host security or use production databases for qualification.

Prompt 66 consolidated Phase 12 source status and evidence are recorded in `PHASE_12_REQUIREMENTS.md`, `CURRENT_TASK.md`, `PROGRESS.md`, and `../PHASE_12_COMPLETION_REPORT.md`. Multi-branch scheduled execution and branch timezone support are source implemented but require PostgreSQL/RLS and current-source xUnit execution. Phase 13 appearance and device synchronization requirements remain preserved and are not part of this implementation batch.
