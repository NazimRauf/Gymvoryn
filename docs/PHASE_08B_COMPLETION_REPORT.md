# Phase 8B verification report

Baseline bf60450. Local checkpoint only. All 17 projects retained. No payment collection, accounting, physical device control or production deployment.

## Implementation

- [Packages, persistence and API](architecture/MEMBERSHIP_MANAGEMENT.md). Cloud and local migrations add the branch-scoped membership_events ledger. GET and POST /api/v1/gym/memberships serve the directory, history, eligibility, dashboard and commands. Existing installation member exchange carries membership updates.
- [Lifecycle](architecture/MEMBERSHIP_LIFECYCLE.md). Calendar and custom durations, plan snapshots, future starts, renewal and plan changes, freeze and resume, expiration, suspension and cancellation. Payment status remains separate. No fabricated receipts or sent notifications.
- [Access checks](architecture/ACCESS_ELIGIBILITY.md). Account status, branch, effective dates and daily hours. Visit and payment requirements deny eligibility without evidence.
- [Synchronization](architecture/MEMBERSHIP_SYNCHRONIZATION.md). Signed installation exchange, bounded ordered import, durable pending intent, idempotent receipts, conflict retention and explicit manager acceptance.
- [Gym Web guide and six screenshots](frontend/MEMBERSHIP_GUIDE.md). Branch dashboard and package editing, profile agreements, renewal and lifecycle controls.
- [Open release blockers](RELEASE_BLOCKERS.md). Production offline human login remains disabled. No untrusted local endpoint was added.

## Verification evidence

| Check | Final outcome |
| --- | --- |
| Clean .NET Release build | 0 errors, 0 warnings |
| Backend harness | 140 passed, 0 failed, 0 skipped |
| PostgreSQL facts within backend | 35 passed |
| Gym Web and SuperAdmin tests | 18 and 15 passed |
| Combined | 173 passed, 0 failed, 0 skipped |
| Both React production bundles and disconnected local asset check | Passed |
| Both application ESLint runs and shared lint | Passed |
| npm audits and transitive NuGet scans | No advisories reported for either portal or the 15 C# projects |
| Browser | Live Chrome registration, package publication, assignment, freeze, future renewal and dashboard passed within the harness |

Temporary loopback PostgreSQL 17.12 used the previously verified EDB archive digest, fresh synthetic data, restricted runtime roles and independent migrations. Test clusters stopped. Browser checks used the isolated certificate, reduced motion, automated accessibility checks and overflow probes at 1024, 768 and 390 pixels. They do not constitute a manual accessibility audit. Formatting reported a solution loading warning. Vite noted the temporary external output directory would not be emptied.

Early runs exposed a cached-grant assertion failure, separate test clock mismatch, outdated migration order assertions and an ambiguous browser field. The installation fixture now uses an independent host with the shared fixture clock and key protection. The test explicitly requires forbidden on revocation and removal of the cached grant. No production rate limits changed. The final full run passed.

Tests include leap year and month end, weekly and daily boundaries, early and late renewal, frozen extensions and overlap rejection, branch, account and schedule eligibility, assignment after an interrupted response, concurrent renewals, authoritative local import, conflicting assignment review, wrong branch and tenant isolation, grant expiration and revoked access. Cloud and local tests use synthetic principals. They do not establish production offline login.

## Remaining limitations

The selected branch determines the dashboard and the package scope. Multi-branch bundles, weekday-specific schedules, actual visit accounting, communications delivery and payment verification are unavailable. The ledger reads full branch history before pagination. Qualify performance before large deployments. Export is an audited JSON request. There is no bulk export UI. Pending membership commands do not grant local access until confirmed by the cloud. No offline renewal authority is assigned to the currently signed roles.

Further testing is required for end-to-end signed staff enrollment, re-enrollment and session invalidation, prolonged disconnection, multi-page recovery, direct expired-license membership writes, custom-role export denial and the complete lifecycle of suspension and cancellation. Media transfer and scanning remain open. Preserve the production login restriction.

## File inventory

- Modified Gymvoryn.Application/Security/AccessRules.cs
- Modified Gymvoryn.Infrastructure/Identity/IdentityService.cs
- Modified Gymvoryn.Infrastructure/Identity/MemberApi.cs
- Modified Gymvoryn.Infrastructure/Identity/MemberTransfer.cs
- Modified Gymvoryn.Infrastructure/Identity/OfflineProvisioning.cs
- Modified Gymvoryn.Sync/MemberReplica.cs
- Modified Gymvoryn.Tests/Database/BrowserTests.cs
- Modified Gymvoryn.Tests/Database/MemberTests.cs
- Modified Gymvoryn.Tests/Database/PersistenceTests.cs
- Modified Gymvoryn.Web/tests/browser.mjs
- Modified frontend/Members.tsx
- Modified frontend/Workspace.tsx
- Modified frontend/checks.tsx
- Added Gymvoryn.Domain/Members/Membership.cs
- Added Gymvoryn.Infrastructure/Identity/MembershipApi.cs
- Added Gymvoryn.Infrastructure/Migrations/Cloud/20270101010001_CloudMemberships.cs
- Added Gymvoryn.Infrastructure/Migrations/Local/20270101010002_LocalMemberships.cs
- Added Gymvoryn.Tests/Database/MembershipTests.cs
- Added docs/RELEASE_BLOCKERS.md
- Added docs/architecture/ACCESS_ELIGIBILITY.md
- Added docs/architecture/MEMBERSHIP_LIFECYCLE.md
- Added docs/architecture/MEMBERSHIP_MANAGEMENT.md
- Added docs/architecture/MEMBERSHIP_SYNCHRONIZATION.md
- Added docs/frontend/MEMBERSHIP_GUIDE.md
- Added docs/frontend/screenshots/gym-membership-assignment.png
- Added docs/frontend/screenshots/gym-membership-expiration.png
- Added docs/frontend/screenshots/gym-membership-freeze.png
- Added docs/frontend/screenshots/gym-membership-packages.png
- Added docs/frontend/screenshots/gym-membership-profile.png
- Added docs/frontend/screenshots/gym-membership-renewal.png
- Added frontend/Memberships.tsx
- Added this report. No files removed.
