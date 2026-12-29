# Phase 10B software checkpoint and continuation • 2026-12-30

Partial implementation. No native integration or hardware qualification. Baseline 0aaea31f9aa40660da3b5a730b96a3fc3f48363b. Research checkpoint 5b4bb63 and managed foundation 1e382a3. Use git log -1 -- docs/PHASE_10B_COMPLETION_REPORT.md for the final local checkpoint. All 17 projects preserved. No remote publication, permanent installation, COM registration or later phase.

## Evidence and limits

- [Manufacturer research](devices/ZKTECO_PULL_INTEGRATION.md) and [74 candidates](devices/DEVICE_COMPATIBILITY_MATRIX.md). 23 entries have partial evidence. F18, F21 and F22 mention Standalone SDK. No verified Windows terminal distribution with matching API reference and terms identified. No vendor package, checksum, version, C# contract, dependencies or redistribution permission verified. [Acquisition gate](devices/ZKTECO_SDK_SETUP.md) and [native isolation design](devices/NATIVE_SDK_ISOLATION.md).
- Software includes a fail-closed universal port, configuration validation, managed sessions, bounded history reads, retries, managed callback buffer and timing calculations. No SDK initialized. No physical connection, serial, firmware, time, users, callback, history or enrollment operation available. Zero vendor contract fixtures and zero physical verifications.
- Synthetic only. The development pump supports opt-in append-only positions. PostgreSQL saves the page and checkpoint transactionally. Tests cover rollback, replay, stale cursor, interruption, lost acknowledgment, exchange reconstruction, local service cancellation of pending probes and protected replacement. The managed session is exercised separately from the pump. No physical journal, eligibility or live event routing.
- Branch-scoped review supports member search and future mapping. PostgreSQL checks an unmatched scan, mapping, preserved historical classification and new attribution. Conflicts remain rejected. [Credential protections](security/DEVICE_CREDENTIALS.md) are internal. No cloud secret transport.
- Gym Web presents inventory, documentation and disabled communication actions. SuperAdmin shows release availability and inventory with a freshness warning. No installation health feed or measured physical timings.

## Verification

Release solution build succeeded with zero warnings and errors. 174 backend passed including the existing 39 PostgreSQL-backed cases and live Chrome workflows. 22 Gym Web and 15 SuperAdmin passed. Total 211 passed, zero failed or skipped. Both Vite builds and separate local bundle passed. Disconnected bundle check, both project ESLint runs and shared lint passed. npm audits returned zero vulnerabilities. NuGet reported no vulnerable packages for 15 C# projects. The solution scan returned a nonzero status for unsupported JavaScript project types, checked separately with npm.

Temporary EDB 17.12-1 Windows x64 verified against the Phase 10A SHA-256 a2cd8a774389347b70be7748ac4a37ef43cb6ee539c5fc3e85ae264b15e4a04c. Loopback SCRAM, random credentials, separate restricted logins, fresh cloud and local migrations, synthetic data. An initial password input option and one unavailable loopback port required retries. Servers stopped and temporary cluster tree and archive removed. No production access.

Chrome evidence uses synthetic accounts. [Configuration, SDK state, diagnostics and retrieval](frontend/screenshots/gym-pull-configuration.png), [catalog](frontend/screenshots/gym-device-catalog.png), [device diagnostics](frontend/screenshots/gym-device-diagnostics.png), [empty review queue](frontend/screenshots/gym-unknown-review.png), [platform monitoring](frontend/screenshots/platform-device-monitoring.png). Populated review was tested through the API, not Chrome.

## Continue only within approved scope

1. Complete local operator authorization and replacement delivery, dedicated identity, key recovery, rotation audit and Windows process restart tests. Qualify pending-command cancellation across processes, expiry, attempt tracking and uncertain outcomes. Never replay uncertain physical writes.
2. Add persistent per-device scheduling, configuration and timeout controls, conflict adjudication, review pagination, populated browser scenarios, and installation health with timestamped stale status. Keep unsupported controls disabled.
3. After package acceptance implement reviewed bindings in isolated matching-bitness processes. Verify apartment, handle and callback lifetime, deadlock recovery, cursor resets, historical and live deduplication, trusted physical persistence, eligibility, clock sampling and end-to-end delays. Keep attendance independent of doors.
4. For each exact SKU record hardware revision, enabled protocol, firmware build, Windows and SDK versions, signed dependencies, approved private IP and port, credential reference and branch zone. Use an isolated authorized terminal and synthetic users. Compare independent log counts, IDs, clock and time zones across reconnect, restart, lost acknowledgment, callback overflow and offline recovery. Verify read-only user and event data before separately scoped changes. Enrollment remains Phase 10G. No template transfer.
5. Retain all [release blockers](RELEASE_BLOCKERS.md), including offline human authentication and disconnected financial posting.
