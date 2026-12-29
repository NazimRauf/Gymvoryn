# Revised Phase 10A software checkpoint

Base 0fa5ffa03126aeb6f15bfa1ba0f68e5cb11553f1. All 17 projects preserved. The prior Gymvoryn.slnLaunch formatting change is excluded. Use git log -1 -- docs/PHASE_10A_COMPLETION_REPORT.md for this local checkpoint. No publication or service installation.

## Verification

- Release solution build completed with zero warnings and errors.
- 166 backend tests passed including 39 PostgreSQL facts. The device recovery scenario extends MemberOfflineRoundtrip. The quota and attendance scenario extends ScopedDeviceQuotaAndAttendance. Expanded assertions are counted once per test.
- Gym Web 21 and SuperAdmin 15 tests passed. Total 202 discovered and passed, zero failed, zero skipped.
- Both Vite builds, local disconnected bundle check, frontend and shared ESLint passed. The temporary out-of-project build directory produced Vite's preservation notice. npm audits reported zero vulnerabilities. NuGet transitive scans returned clean results for 15 C# projects.
- Temporary PostgreSQL 17.12, EDB archive SHA256 a2cd8a774389347b70be7748ac4a37ef43cb6ee539c5fc3e85ae264b15e4a04c, loopback only. Fresh cloud and local migrations, restricted runtime roles, synthetic identities and temporary keys. No production access.
- Initial failures included a test-host request limit and a dashboard tenant lookup rejected by the tenant guard. Separate isolated device test traffic and the existing scoped timezone query addressed them. The final full suite passed without relaxing rate limits or changing authorization.

## Implementation

The [universal core](devices/UNIVERSAL_DEVICE_ARCHITECTURE.md) has seven development simulator profiles. The [matrix](devices/DEVICE_COMPATIBILITY_MATRIX.md) retains all 74 targets, 15 with partial manufacturer evidence. None is physically verified. See [SDK inventory](devices/VENDOR_SDK_INVENTORY.md) and [research](devices/DEVICE_PROTOCOL_RESEARCH.md). No proprietary binaries acquired.

CloudAttendance and LocalAttendance are the original uncommitted Phase 10A migrations extended before initial release. Fresh databases were tested. Any environment already carrying experimental versions needs a reviewed forward migration before reuse. Both tables enforce RLS and restricted append-only writes. See [management and endpoints](architecture/ATTENDANCE_MANAGEMENT.md). Registration, concurrent quota enforcement, stale edit rejection, mapping uniqueness, owner exception, correction, denial and platform aggregate privacy have integration coverage.

The development device pump uses the installation key and protected cached license. Local secrets use scoped data protection. [Device exchange](architecture/ATTENDANCE_SYNCHRONIZATION.md) adds a bounded installation feed to POST /api/v1/installation/sync. Local simulated scans persist independently of human login. [Command processing](architecture/DEVICE_COMMANDS.md) accepts only read-only simulator probes. No raw templates, unlocking or physical commands.

PostgreSQL testing exercised wrong key and unknown device denial, mapping retrieval, duplicate and unknown scans, durable pending rows, simulated lost acknowledgment after server processing, service object reconstruction, retransmission, protected secret round trip and wrong protector rejection, health probe replay, expiry and dangerous action rejection. Manual check-ins use existing membership and settlement checks. Simulator events remain separate observations and do not authorize access.

## Browser evidence

Chrome tests used synthetic accounts and real test APIs. Responsive and accessibility checks covered the captured states. Empty history or unavailable metrics in screenshots reflect the fixture.

- [gym-device-catalog](frontend/screenshots/gym-device-catalog.png)
- [gym-device-registration](frontend/screenshots/gym-device-registration.png)
- [gym-device-center](frontend/screenshots/gym-device-center.png)
- [gym-device-configuration](frontend/screenshots/gym-device-configuration.png)
- [gym-device-diagnostics](frontend/screenshots/gym-device-diagnostics.png)
- [gym-device-commands](frontend/screenshots/gym-device-commands.png)
- [gym-manual-attendance](frontend/screenshots/gym-manual-attendance.png)
- [gym-live-attendance](frontend/screenshots/gym-live-attendance.png)
- [gym-attendance-dashboard](frontend/screenshots/gym-attendance-dashboard.png)
- [gym-member-attendance](frontend/screenshots/gym-member-attendance.png)
- [platform-device-monitoring](frontend/screenshots/platform-device-monitoring.png)

## Outstanding software qualification

- The worker is development-only. Tests reconstructed the exchange against PostgreSQL and synthetic keys. A real Windows worker process crash, CNG/DPAPI profile recovery, key rotation, dedicated OS and database service identity and power loss remain unverified. The existing restricted gym_local role is shared. No general offline human login or financial posting.
- Secret replacement is an internal local primitive. The operator-facing protected replacement workflow and service provisioning are outstanding. No cloud credential collection.
- Unknown simulated users are counted. An operator resolution workflow, historical simulated eligibility evaluation, full per-device timing and drift telemetry, distributed command cancellation and attempt history remain outstanding. The dashboard shows selected branch manual counts, not occupancy. SuperAdmin reports inventory, not live hardware status.
- Replay from revision zero is the recovery design. Additional restore, forced rollback, cross-scope tampering, multi-page snapshot and interrupted worker tests are outstanding. The simulator command path does not execute non-idempotent work.
- See [release blockers](RELEASE_BLOCKERS.md) and [operator guide](frontend/DEVICE_MANAGEMENT_GUIDE.md). Before Phase 10B obtain separate approval, exact authorized ZKTeco device and firmware, private isolated endpoint, protected test credentials, verified vendor SDK, correct architecture, API documentation and license review. See [qualification guide](devices/HARDWARE_TESTING_GUIDE.md). No later phase started.
