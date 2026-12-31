# Theme, account personalization and animation requirements

**Acceptance phase:** Phase 13. Prompt 68 explicitly authorized Phase 13 after Phase 12 source closeout. The initial theme-gallery slice is now in source; this checklist remains the acceptance baseline.

**Current status:** The shared frontend provides ten themes, live preview, classic light/dark/system modes, cloud account/tenant/branch preference APIs, built-in gym logo marks and four account animation modes. Current Web/SuperAdmin tests cover account/platform theme writes, cached appearance isolation and animation-mode writes. Migration/RLS execution, cross-PC database persistence, offline synchronization, complete theme surface coverage, a full settings-page workflow and broad browser accessibility qualification remain open.

## 1. Premium theme gallery

Provide at least these ten selectable professional themes:

- [x] Midnight Gold
- [x] Ocean Blue
- [x] Emerald Fitness
- [x] Crimson Power
- [x] Royal Purple
- [x] Cyber Neon
- [x] Arctic White
- [x] Luxury Rose
- [x] Titanium Gray
- [x] Sunset Orange

- [x] Preserve existing light and dark modes; retain the classic system mode.
- [x] Use reusable semantic design tokens instead of page-specific hardcoded palettes.
- [ ] Apply tokens consistently to every page, chart, table, form, dialog, navigation surface and dashboard.
- [ ] Verify readable, accessible foreground/background contrast for every theme and state.

## 2. Tenant, branch and account appearance

- [x] Tenant default and optional branch theme are supported in the appearance API and control; database execution remains unverified.
- [x] Authorized operators can set a tenant theme, semantic brand colors and one of the existing built-in logo marks (monogram, mountain, strength). Arbitrary image upload is not supported.
- [x] Individual authenticated account theme and animation-mode preferences are implemented, including a separate platform account boundary.
- [x] Theme precedence is account, branch, tenant, then system. Database isolation is source-defined but not PostgreSQL-qualified.
- [x] Account/tenant/branch ownership is enforced by API and migration constraints/RLS source; live database verification remains open.
- [ ] Give SuperAdmin independent appearance preferences; tenant branding cannot override platform security surfaces.

## 3. Durable preference storage and offline behavior

- [x] Cloud account, tenant and branch preferences use an RLS-protected database table; platform preferences use a separate account-scoped RLS table. Migration execution remains unverified.
- [ ] Cloud source supports retrieval after login/restart/another PC; persistence is not database-verified.
- [ ] Offline rendering uses a scoped cache of non-secret appearance values. Synchronization/reconciliation through the existing offline-first protocol is not implemented.
- [~] Online failure uses the last local appearance cache. A locally changed offline preference is device-local and is not represented as server-synchronized.
- [ ] Unit verification and real database verification must be reported separately. Do not claim database persistence without an approved database test.

## 4. Appearance settings

- [ ] A theme-menu settings surface provides gallery, live preview, apply, reset, branding and animation controls; a dedicated Appearance and Personalization page remains incomplete.
- [x] Theme gallery, preview, account apply/reset, tenant/branch save/reset controls are present.
- [x] Authorized brand-color configuration and built-in logo-mark selection are present; custom logo upload/storage is unavailable.
- [x] Disabled, Minimal, Smooth and Premium modes persist to authenticated account/platform preferences in source, with a local fallback. Database persistence is unverified.
- [x] System theme uses CSS `prefers-color-scheme`.
- [x] The UI displays effective theme and branding source.

## 5. Animation behavior

- [ ] Use existing animation foundations and avoid unnecessary dependencies.
- [ ] Motion configuration, login form, dialogs, menu and workspace transitions are integrated. Complete coverage for all charts, counters, skeletons, payment/member/attendance confirmations and every page is incomplete.
- [ ] Do not let animation delay or block a critical business operation or its accessible confirmation.
- [ ] Keep assets local; do not depend on external CDNs.
- [ ] Avoid continuous background animation and optimize for low-spec Windows PCs.

## 6. Performance and accessibility

- [x] Implement Disabled, Minimal, Smooth and Premium modes in shared source.
- [x] `prefers-reduced-motion` overrides every mode, including Premium, in source and policy tests.
- [ ] Preserve keyboard navigation, focus behavior, readable contrast and screen-reader announcements.
- [ ] Make animation settings work without requiring a page reload where practical.
- [ ] Test small screens, responsive navigation, chart alternatives and low-spec behavior.

## 7. Verification checklist

- [ ] Verify all ten themes and preserved light/dark modes.
- [ ] Verify preference precedence (individual, branch, tenant, system).
- [ ] Verify user preference persistence across logout/login and browser restart.
- [ ] Verify tenant isolation and branch authorization.
- [ ] Verify offline use of the last synchronized preference.
- [ ] Verify live theme switching, reset and responsive appearance.
- [ ] Verify Reduced Motion, Disabled animation and every animation mode.
- [ ] Verify accessible contrast and keyboard focus across themes.
- [ ] Verify independent SuperAdmin appearance.
- [ ] Build both React applications and run their tests after changes.
- [ ] Execute database persistence tests only against an approved isolated database; record any skipped database checks as deferred.

## 8. Phase and release status

- **Phase 13:** Explicitly authorized by Prompt 68 and active under Prompt 69. This checklist is not closed.
- **Release blocker:** PostgreSQL migration/RLS qualification, offline preference synchronization, a dedicated settings page, full theme/animation coverage and broad accessibility/responsive qualification remain open.

## Prompt 68 implementation status update

Prompt 68 authorizes Phase 13 after Phase 12 source closeout; this supersedes the original â€œdeferred/no authorizationâ€ phrasing above. The frontend first slice now contains the ten named selectable themes and preserves classic light/dark/system modes. Shared semantic tokens and theme palettes are covered by frontend tests; the contrast helper checks text, muted text and accent against the three primary surfaces and brand ink/accent. A preview is marked as sample-only and does not claim live business figures. Existing CSS reduced-motion support is retained.

Still unimplemented: backend/database-backed account persistence, tenant default, branch override, gym logo and colors, preference precedence and offline synchronization. No user preference persistence or tenant isolation can be claimed. Animation setting modes and complete page/operation animation coverage are not implemented. Installer, secure update and rollback support remain absent. Full responsive/accessibility/low-spec production qualification is outstanding.

Prompt 68 theme source checkpoint: `ad5d5033a4274d0ad815709888a0c1d2205706bf` (`Close branch-local reporting and start theme gallery`). The theme slice passed Gym Web and SuperAdmin automated suites and production builds on this source. Persistence and branding gates remain open.

## Prompt 69 current-source correction

Prompt 69 continues the previously authorized Phase 13. In the current uncommitted source, cloud appearance preferences now cover account/tenant/branch themes, tenant semantic colors, the built-in `monogram`/`mountain`/`strength` logo choice, and account/platform animation mode. The migration forces tenant/account RLS; database execution is not verified. The frontend applies the ten theme presets, live preview, source labels, reset/save actions, a user/tenant/branch-keyed non-secret cache, and resets the prior tenant's inline colors and logo when identity/scope changes.

Current frontend verification: Gym Web 39/39 and SuperAdmin 24/24. Both production builds and ESLint passed on the preceding appearance/logo source; they must be rerun after the latest account animation persistence changes. Full solution Release build passed with 0 errors and five NU1900 advisory-feed connectivity warnings. Backend xUnit matched the assembly but returned no discovery/results within the bounded attempt; it is not counted. The cloud migration and RLS/authorization behavior remain database-unverified.

Remaining: no offline protocol synchronization; the fallback is a browser-local appearance cache. Logo choices are three built-in marks, with no uploaded custom asset contract. The control is a theme menu, not a dedicated settings page. Not all pages/charts/business confirmations have qualified animations, contrast or responsive layout. Windows installer and integrated updater/rollback are absent. The manifest validator remains a source-only signature/integrity foundation.
