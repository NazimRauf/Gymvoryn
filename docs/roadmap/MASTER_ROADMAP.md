# Gymvoryn master roadmap

Product: **GYMVORYN — Power Your Fitness Business.**

## Current delivery state

- Phases 1–10G: prior work exists; hardware, offline and database qualification blockers remain in `docs/RELEASE_BLOCKERS.md`.
- Phase 11: backup/recovery software foundation has partial verification; real PostgreSQL backup/restore and recovery qualification remain open.
- **Phase 12: Advanced reporting and business analytics — source closeout in progress; external database and release qualification remain open.** Requirements/evidence are in `docs/roadmap/PHASE_12_REQUIREMENTS.md` and `docs/PHASE_12_COMPLETION_REPORT.md`.
- **Phase 13: authorized and active.** Appearance source now has cloud persistence, theme and brand selection, built-in logo marks, account/platform animation modes, reduced-motion handling and frontend coverage. Windows installer and integrated updater are not implemented. See `docs/roadmap/PHASE_13_REQUIREMENTS.md` and `docs/PHASE_13_IMPLEMENTATION_REPORT.md`.
- Phase 14 onward: no implementation authorization recorded here.

## Cross-phase commercial release requirements

- Preserve vendor-neutral automatic member data synchronization as documented in `docs/architecture/BIDIRECTIONAL_DEVICE_SYNC.md`: member identity and supported RFID/PIN data, membership validity/renewal/freeze/suspension and payment eligibility, multiple schedules, branch/door permissions, revocation, offline queues, reconnect retries, idempotency and trusted readback. No raw biometric template synchronization or undocumented physical writes.
- Preserve all open requirements in `docs/RELEASE_BLOCKERS.md`. No phase may remove a blocker without supporting implementation and verification evidence.

## Continuity sources

Read `AGENTS.md`, `CURRENT_TASK.md`, `PROGRESS.md`, `REQUIREMENTS.md`, the active phase checklist and `docs/RELEASE_BLOCKERS.md` before continuing.
