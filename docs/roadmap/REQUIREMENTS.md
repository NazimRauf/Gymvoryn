# Requirements index

This file is a durable index. Phase-specific checklists remain authoritative for detailed status and evidence.

- [Phase 12 — reporting and business analytics](PHASE_12_REQUIREMENTS.md): active; incomplete; each item is tracked as implemented, unit verified, database verified, partially implemented, deferred or unavailable.
- [Themes and animation](THEME_AND_ANIMATION_REQUIREMENTS.md): authorized Phase 13 scope; source now includes cloud account/tenant/branch preference APIs, isolated SuperAdmin preferences, built-in gym logo marks, appearance caching, and account animation modes. Database, offline synchronization, full surface coverage and deployment qualification remain open.
- [Phase 13 implementation](PHASE_13_REQUIREMENTS.md): appearance, responsive UX, measurable performance, Windows installer and signed update acceptance, with implementation status and evidence.
- [Bidirectional device synchronization](../architecture/BIDIRECTIONAL_DEVICE_SYNC.md): mandatory commercial release requirement; physical writes remain disabled pending exact documentation and qualification.
- [Release blockers](../RELEASE_BLOCKERS.md): cross-phase unresolved blockers, including PostgreSQL/RLS, backup recovery, vendor/hardware, offline authentication and disconnected financial posting.

## Preservation invariants

- Keep all 17 solution projects and 74 ZKTeco/Hikvision/Dahua device candidates.
- Preserve tenant/branch ownership, forced RLS, restricted runtime roles, MFA, audit, licensing, protected credentials and offline-first contracts.
- Never claim a skipped test passed. Separate unit, database, synthetic, manufacturer-documented and physical evidence.
- Do not push, read private login files, weaken host security or use production databases for qualification.

Prompt 68 authorized Phase 13. Prompt 69 implementation and current verification are recorded in `PHASE_13_REQUIREMENTS.md`, `CURRENT_TASK.md`, `PROGRESS.md` and `../PHASE_13_IMPLEMENTATION_REPORT.md`. Phase 12 database and release gates remain preserved. Automatic bidirectional device synchronization remains a separate mandatory commercial release requirement; physical writes stay disabled pending exact protocol qualification.
