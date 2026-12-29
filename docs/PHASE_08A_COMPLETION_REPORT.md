# Phase 8A verification and continuation

Baseline 5ae2790. Local checkpoint only. All 17 projects retained. Scope is member accounts and offline access foundations. Production offline human sign-in remains disabled.

## Implemented

- [Member model, cloud APIs and database migrations](architecture/MEMBER_MANAGEMENT.md). Member registration, stable UUID numbers, validation, consent references, branch-constrained search, duplicate review, profile changes, lifecycle history, export and erasure review. Transactional plan checks count records and outstanding reservations.
- [Installation exchange](architecture/MEMBER_SYNCHRONIZATION.md). Explicit member protocol, reserved IDs, queue, idempotency receipts, branch snapshot pages, status changes and manager acceptance of a conflicting cloud version.
- [Staff authorization](security/OFFLINE_USER_AUTHORIZATION.md). Bounded signed grants, internal provisioning integration and denial handling. No public local login path added.
- [File controls](security/MEMBER_PRIVACY.md). Cloud RGB photographs and plain-text attachments with restricted access, audit and digest checks.
- [Gym Web workflow and five screenshots](frontend/MEMBER_MANAGEMENT_GUIDE.md). Account dashboard, filtered directory, registration, profile, status changes, camera and file inputs, identification card.

## Verification

- Clean Release solution build succeeded with zero errors and warnings. Both production React builds, local disconnected asset check, both application lints and shared lint passed. The formatting tool warned while loading the solution. Vite warned that the external temporary asset directory would not be emptied.
- 133 backend harness tests passed, zero failed or skipped. Includes 35 PostgreSQL facts and existing browser coverage. Gym Web 17 and SuperAdmin 15 passed. Total 165 passed, zero failed or skipped. Browser steps are not counted again.
- Fresh loopback PostgreSQL 17.12 clusters with restricted runtime roles exercised both migrations. Use the existing isolated setup plus gymvoryn_members_test owned by the migrator for the member replica. Both full test runs passed. The final run includes invalid signature, wrong branch and wrong user checks. Clusters stopped after testing.
- Member tests cover domain invariants, competing registrations at a one-member limit, replay, tenant isolation, platform denial, text attachment round-trip, executable rejection, RGB storage, stale updates, archive history, signed-grant expiry, local creation, lost acknowledgment, conflicting edits, cloud status pull and owner revocation. Live browser registration used synthetic data and checked that the printable section excluded the test phone.
- npm audits reported zero vulnerabilities. Transitive NuGet review returned clean results for all 15 C# projects.

## Remaining work and unexecuted checks

Do not enable production offline sign-in. Complete trusted local enrollment and session reconciliation, then test real disconnected human login and revocation. The internal signed provisioning adapter has no end-to-end host test. Member exchange is opt-in. Test prolonged disconnects, interrupted multi-page imports, conflicting duplicate reviews and reservation recovery before rollout. Add an operator conflict interface and explicit unmatched duplicate recovery. Historical events and attachments remain cloud-side. Media transfer, malware scanning, physical webcam and printer verification, exhaustive custom-role/export negatives, and end-to-end downgrade coverage remain pending. No automated privacy purge. No membership, payment, device or deployment work.

## Change inventory

- Modified Gymvoryn.Infrastructure/Identity/IdentityHosting.cs
- Modified Gymvoryn.Infrastructure/Identity/InstallationEndpoints.cs
- Modified Gymvoryn.Infrastructure/Identity/InstallationProtocol.cs
- Modified Gymvoryn.Infrastructure/Identity/OfflineProvisioning.cs
- Modified Gymvoryn.Sync/Hosting.cs
- Modified Gymvoryn.Sync/OfflineLicenses.cs
- Modified Gymvoryn.Sync/Worker.cs
- Modified Gymvoryn.Tests/Database/ActivationTests.cs
- Modified Gymvoryn.Tests/Database/BrowserTests.cs
- Modified Gymvoryn.Tests/Database/PersistenceTests.cs
- Modified Gymvoryn.Web/tests/browser.mjs
- Modified frontend/Workspace.tsx
- Modified frontend/checks.tsx
- Added Gymvoryn.Domain/Members/Member.cs
- Added Gymvoryn.Infrastructure/Identity/MemberApi.cs
- Added Gymvoryn.Infrastructure/Identity/MemberFiles.cs
- Added Gymvoryn.Infrastructure/Identity/MemberTransfer.cs
- Added Gymvoryn.Infrastructure/Migrations/Cloud/20261231010001_CloudMembers.cs
- Added Gymvoryn.Infrastructure/Migrations/Local/20261231010002_LocalMembers.cs
- Added Gymvoryn.Licensing/SignedStaffGrant.cs
- Added Gymvoryn.Sync/MemberReplica.cs
- Added Gymvoryn.Tests/Database/MemberTests.cs
- Added docs/architecture/MEMBER_MANAGEMENT.md
- Added docs/architecture/MEMBER_SYNCHRONIZATION.md
- Added docs/frontend/MEMBER_MANAGEMENT_GUIDE.md
- Added docs/frontend/screenshots/gym-member-card.png
- Added docs/frontend/screenshots/gym-member-dashboard.png
- Added docs/frontend/screenshots/gym-member-directory.png
- Added docs/frontend/screenshots/gym-member-profile.png
- Added docs/frontend/screenshots/gym-member-registration.png
- Added docs/security/MEMBER_PRIVACY.md
- Added docs/security/OFFLINE_USER_AUTHORIZATION.md
- Added frontend/Members.tsx
- Added this report. No source files removed.
