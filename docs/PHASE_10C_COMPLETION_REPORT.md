# Phase 10C • software checkpoint and continuation

2026-12-30. Partial implementation. Vendor interoperability unverified. Baseline 78f0ef5728dbe852325014d588d65ccdcf6b75a1. All 17 projects preserved. Local checkpoints 3b194c5 (protocol boundary) and d1f73af (transactional fixture). To identify the report checkpoint run git log -1 -- docs/PHASE_10C_COMPLETION_REPORT.md. No remote push. Launch formatting and three pre-existing private files excluded.

## Evidence

- [Research and actual HTTP contract](devices/ZKTECO_PUSH_PROTOCOL.md) and [matrix](devices/DEVICE_COMPATIBILITY_MATRIX.md). Of 74 entries, 23 have partial manufacturer evidence. Eight of the 20 terminal candidates have an ADMS or TA Push listing at model or series level. Exact protocol versions and deployable HTTPS configurations remain unverified.
- No authorized versioned wire specification established for initialization, registration, authentication, option negotiation, log encoding, polling or acknowledgment. No SDK acquired. All three iclock research paths remain unmapped. Zero official protocol fixtures, zero vendor interoperability tests and zero physically verified devices.
- [Architecture](devices/ZKTECO_ADMS_INTEGRATION.md), [security](security/ADMS_SECURITY.md), [emulator](devices/ADMS_SIMULATOR_GUIDE.md) and [setup](devices/ADMS_DEVICE_SETUP.md). Development TestServer only. No public endpoint, permanent service, router, firewall or certificate changes.

## Implemented and exercised

Authorized expected inventory uses existing branch, installation, device limits and audit. The development inbox binds a random protected token to a registered device. Revisions require renewed local approval. Read-only probes, local status snapshots, stale checks, command delivery, acknowledgment, expiry and cancellation use the existing protected transaction boundary. No vendor commands.

HTTP fixtures validate bounded UTF-8 JSON. Local PostgreSQL commits all scans and contact history before a receipt. Repeated, delayed, overlapping and reverse-order records use stable IDs. Simulated observations preserve member mapping and event identity. The signed outbox resumes when cloud exchange runs again. The test holds cloud calls during local ingestion. It does not disconnect the operating system network. Existing tests exercise lost cloud acknowledgment. The HTTP replay test discards the first success at application level and reconstructs the server. No independent worker process kill, actual packet loss or production TLS handshake tested.

Gym Web adds expected TA Push registration guidance, physical availability, protocol evidence, simulated reception history and paged date/device review within the selected branch. Existing member search and audited future mapping remain in place. SuperAdmin counts TA Push inventory by installation and model. Real physical status is unavailable. No simulated contact is presented as a hardware result.

## Reproduction and limitations

Windows 11 Pro, Core i7-11700 at 2.50 GHz, 16 logical processors, about 31.9 GiB visible memory, .NET runtime 10.0.16. EDB PostgreSQL 17.12-1 x64 archive matched the previously verified SHA-256 a2cd8a774389347b70be7748ac4a37ef43cb6ee539c5fc3e85ae264b15e4a04c. Fresh loopback SCRAM clusters, restricted test roles, random credentials, separate cloud and local migrations and synthetic identities only.

Two focused runs measured 34 ms and 33 ms for a first ten-row in-memory HTTP request including local database persistence. The parser accepted 100 rows and rejected 101. Four simulated blocked requests occupied all slots, a fifth received 429, and failed storage returned 503. Two concurrent retries plus a partially overlapping batch produced eleven distinct rows. The controlled 60-request invalid loop reached the rate limit. These are functional observations, not sustained throughput, network or device benchmarks.

## Continuation within 10C

1. Obtain authorized wire documentation and license terms. Verify version and option negotiation, record identities, work codes, clock semantics, command results, error codes and retry rules. Do not infer support from product labels.
2. Complete an isolated local host, trusted enrollment and per-operator approval audit, protected replacement UI, dedicated accounts, startup key recovery and independent process interruption tests. Keep cloud ingestion off. No unattended legacy trust.
3. Add secure incident and telemetry transport, per-device limits, first/last contact and failure counters in the portals, stale threshold configuration, separate delivery and completion timing, multiple approved senders with real database load and outage tests. Keep unknown outcomes quarantined.
4. Complete authorized conflict adjudication, populated browser approval and review scenarios, payment and membership evaluation for qualified business attendance. Never convert simulator traffic into business attendance.
5. Follow [hardware gates](devices/HARDWARE_TESTING_GUIDE.md) and preserve [all release blockers](RELEASE_BLOCKERS.md), including offline human authentication and disconnected financial posting. No subsequent phase started.

## Final verification

The full suite measured 299 ms for the same ten-record first request. The variation from the two focused samples precludes a throughput or latency guarantee. A conflicting record after a new scan rolled back the entire batch. A rotated key required new approval and the rejected registration remained blocked. The synchronized history contained the three earlier synthetic scans and eleven distinct Push events.

Release solution build passed with zero errors and warnings. Backend 185 passed including 39 PostgreSQL facts and three Chrome workflows. Gym Web 23 and SuperAdmin 15 passed. Total 223 passed, zero failed or skipped. Both production builds, separate local build, disconnected local Chrome check and all three ESLint checks passed. Both npm audits found zero vulnerabilities. NuGet reported no vulnerable packages for 15 C# projects and does not support the two JavaScript project formats. Diff and added-source secret checks completed. Temporary servers stopped, clusters, archive, test bundles and logs removed and absence checked.

Chrome captured [ADMS center, approval unavailable state and setup](frontend/screenshots/gym-adms-center.png), [registration and server configuration](frontend/screenshots/gym-adms-registration.png), [simulated reception and command history](frontend/screenshots/gym-adms-reception.png), [diagnostics](frontend/screenshots/gym-device-diagnostics.png), [review filters](frontend/screenshots/gym-unknown-review.png) and [platform monitoring](frontend/screenshots/platform-adms-monitoring.png). Browser queues were empty. Populated synthetic attendance and approval were exercised in the integration tests only.
