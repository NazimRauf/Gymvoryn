# Phase 13 — appearance, performance, installer and updates

**Authorization:** Prompt 68 authorized Phase 13 after Phase 12 source closeout. Prompt 69 explicitly continues Phase 13 across appearance, animation/UX, performance, Windows installer, and secure update workstreams.

**Current checkpoint:** ca79af38be4ffd557e48dbefc4dbca3e062e21a1 (ca79af3). This document is the durable acceptance baseline; implementation notes distinguish source, frontend tests, database evidence, and deployment qualification.

## Status vocabulary

- **Implemented:** source exists, but this label alone does not imply qualification.
- **Unit verified:** relevant automated unit/UI tests executed on the stated source.
- **Database verified:** executed against an approved isolated database.
- **Partially implemented:** some behavior exists; named requirements remain.
- **Externally blocked:** source or qualification depends on an unavailable owner-controlled tool, database, certificate, or deployment contract.
- **Not implemented:** no product implementation exists.

## A. Premium themes and personalization

- [x] Implement all ten selectable themes: Midnight Gold, Ocean Blue, Emerald Fitness, Crimson Power, Royal Purple, Cyber Neon, Arctic White, Luxury Rose, Titanium Gray, Sunset Orange.
- [x] Preserve light, dark, and system modes and semantic design tokens.
- [x] Implement preference order: account, branch, tenant, system.
- [x] Persist cloud gym account, tenant, and branch theme preferences in source.
- [x] Persist SuperAdmin account appearance separately from tenant branding.
- [x] Add optimistic versions, ownership references, restricted API routes, tenant RLS and forced RLS in migration source.
- [x] Allow authorized tenant/branch semantic colors and tenant selection of the existing built-in logo marks: monogram, mountain, strength.
- [x] Add live theme preview, application, reset/inheritance actions and preference-source labels.
- [x] Add account animation mode persistence for Disabled, Minimal, Smooth, Premium; local mode uses a device-local fallback.
- [x] Use account/tenant/branch scoped non-secret browser cache for offline appearance rendering and clear inherited inline branding when scope changes.
- [x] Platform appearance remains independent of gym branding.
- [ ] Execute migration and API persistence, optimistic concurrency, tenant isolation, account ownership and forced-RLS tests against approved isolated PostgreSQL.
- [ ] Synchronize offline appearance changes through the existing offline-first protocol. Browser cache is not synchronization.
- [ ] Add a dedicated full Appearance and Personalization settings page; current controls are in a compact theme menu.
- [ ] If custom uploaded logos are required, define and qualify an authorized bounded asset-storage contract. Current product uses only built-in logo marks.
- [ ] Audit token application to every chart, table, form, dialog, navigation surface and page; complete responsive, keyboard, screen reader, focus and contrast browser checks.

## B. Animation and UX

- [x] Support Disabled, Minimal, Smooth and Premium motion modes.
- [x] Respect `prefers-reduced-motion`; reduced motion overrides Premium.
- [x] Use existing motion dependencies and local assets.
- [x] Animate existing login, menu/dialog, and workspace transition surfaces without delaying action execution.
- [ ] Finish/verify coverage for dashboard-card entrances, counters, all charts, skeletons, notification and success confirmations for payments, member registration and attendance.
- [ ] Qualify responsive navigation, forms, loading/error/empty states and accessibility on supported Windows screen sizes and low-spec hardware.
- [ ] Verify all motion modes in a real browser and confirm keyboard/focus behavior.

## C. Performance

- [ ] Measure cold and warm startup, process memory, API latency, database query plans and large-list rendering on documented hardware/data sizes.
- [ ] Optimize only measured bottlenecks; add regression limits where stable and representative.
- [ ] Record actual frontend build and bundle sizes as build-output evidence, not as runtime-performance claims.

## D. Windows installer

- [ ] Select and review an installer authoring tool and signing/distribution chain. No installer project or packager was found in the repository during Prompt 69 review.
- [ ] Implement documented prerequisite checks for supported Windows/.NET/database requirements.
- [ ] Implement secure install paths, service identity/configuration and least-privilege service setup without weakening Windows security.
- [ ] Implement protected database configuration without plaintext credentials in logs, command history, registry values or installer output.
- [ ] Implement signed install/update packages, compatible upgrade checks, repair and uninstall.
- [ ] Preserve customer database, attachments, configuration and backups through upgrade, repair, rollback and uninstall; never remove data by default.
- [ ] Build and execute install/upgrade/repair/uninstall tests in an isolated Windows environment. Do not install permanent services during development without owner approval.

## E. Secure updates

- [x] Add source-only signed manifest validation using deployment-supplied trusted DER public keys, RSA-PSS/SHA-256, version/platform/expiry checks, package length and streaming SHA-256 checks, bounded input, and cancellation.
- [x] Reject untrusted/unsigned, altered, incompatible, expired, oversized, truncated and digest-mismatched packages in test source.
- [ ] Execute backend xUnit tests for the validator on current source; latest bounded sandbox attempt stalled before discovery.
- [ ] Provision/review production signing identity and trust-anchor rotation/revocation procedures. No production key is embedded or supplied.
- [ ] Integrate validation into authenticated package acquisition and installation.
- [ ] Implement atomic upgrade, health verification, safe rollback and recovery behavior; no package install or rollback code currently exists.
- [ ] Qualify signed package handling and key rotation in an isolated release environment.

## Verification snapshot for Prompt 69

- Gym Web: **39 passed, 0 failed** (Vitest, current frontend source).
- SuperAdmin: **24 passed, 0 failed** (Vitest, current frontend source).
- Full solution Release build: **0 errors, 5 NU1900 warnings** (NuGet advisory service-index connectivity; packages were not newly restored).
- Both frontend production builds and both ESLint checks passed before the latest account-animation/cache hardening and must be rerun after that final edit.
- Backend xUnit: one test assembly matched, then no discovery or result arrived in the bounded attempt; interrupted with exit 1. **0 executed/results counted**.
- PostgreSQL migration/RLS/API tests: **not executed**; no approved isolated PostgreSQL environment was available.
- No installer package was built or installed. No real signed update package, production trust anchor, update installation, rollback, or key-rotation test exists.

### Follow-up appearance contract regression

- [x] Platform appearance hydration tolerates the platform API's account-only response without gym tenant/branch color or logo fields.
- [x] Frontend fixture represents the distinct platform response and protects against treating omitted gym branding as an error.
- [x] Gym Web 39/39 and SuperAdmin 24/24 passed; both production builds and app ESLint checks plus shared frontend ESLint passed on this UI-only follow-up.
- [ ] Backend xUnit, PostgreSQL migration/RLS and persistent API behavior are not verified by this frontend regression.

## Release gates retained

Keep all Phase 12 reporting, PostgreSQL/RLS, backup/restore, accounting, worker identity/key custody, hardware/device integration, automatic member-data push/readback, standalone access, offline authentication, disconnected financial posting, installer and update blockers until their own evidence is recorded. Phase 13 appearance source does not close any of these inherited gates.
