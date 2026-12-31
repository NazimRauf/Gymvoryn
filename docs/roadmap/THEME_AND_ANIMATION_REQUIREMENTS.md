# Theme, account personalization and animation requirements

**Acceptance phase:** Phase 13. Prompt 68 explicitly authorized Phase 13 after Phase 12 source closeout. The initial theme-gallery slice is now in source; this checklist remains the acceptance baseline.

**Current status:** Premium theme selection and preview are implemented in the shared frontend and covered by current Web/SuperAdmin tests. User/account/database persistence, tenant/branch branding and animation settings remain unimplemented.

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

- [ ] Each tenant can configure its independent default theme.
- [ ] Authorized tenant operators can set a gym logo, brand colors and default theme.
- [ ] Support an optional branch-level theme.
- [ ] Support individual authenticated account preferences.
- [ ] Enforce preference precedence: individual user, branch default, tenant default, system default.
- [ ] Prevent cross-tenant preference leakage and unauthorized branding changes.
- [ ] Give SuperAdmin independent appearance preferences; tenant branding cannot override platform security surfaces.

## 3. Durable preference storage and offline behavior

- [ ] Persist authenticated preferences in appropriate database storage, not only browser local storage.
- [ ] Preserve preferences across logout/login, browser and computer restart, updates and database migrations.
- [ ] Support an authorized user signing in on another PC and receiving their persisted preference.
- [ ] Synchronize supported preferences with the existing offline-first architecture while preserving tenant/branch ownership.
- [ ] When offline, use the last successfully synchronized theme and clearly handle an unavailable preference record.
- [ ] Unit verification and real database verification must be reported separately. Do not claim database persistence without an approved database test.

## 4. Appearance settings

- [ ] Add a premium Appearance and Personalization settings page.
- [ ] Provide a theme gallery, live preview, apply action and reset-to-default action.
- [ ] Provide authorized brand-color customization and logo configuration.
- [ ] Provide animation enable/disable and intensity/mode settings.
- [ ] Support a system theme preference and respond safely to system changes.
- [ ] Explain effective preference source when individual, branch, tenant and system settings differ.

## 5. Animation behavior

- [ ] Use existing animation foundations and avoid unnecessary dependencies.
- [ ] Provide consistent optional animation for login branding, page and sidebar transitions, dashboard-card entrances, counters, charts, buttons, dialogs, notifications, skeleton loading, successful payment confirmation, member registration confirmation, attendance confirmation and smooth theme switching.
- [ ] Do not let animation delay or block a critical business operation or its accessible confirmation.
- [ ] Keep assets local; do not depend on external CDNs.
- [ ] Avoid continuous background animation and optimize for low-spec Windows PCs.

## 6. Performance and accessibility

- [ ] Implement Disabled, Minimal, Smooth and Premium animation modes.
- [ ] Respect `prefers-reduced-motion`; reduced motion must remain effective even when Premium is selected.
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

- **Phase 12:** No appearance implementation is implied. Continue Phase 12 reporting work; do not start Phase 13.
- **Phase 13:** The complete checklist above is required before the appearance scope can be considered complete.
- **Release blocker:** Multi-tenant premium themes, durable account preferences, tenant/branch branding, appearance settings, and accessible configurable animations remain unimplemented and unverified until source implementation and the applicable tests pass.

## Prompt 68 implementation status update

Prompt 68 authorizes Phase 13 after Phase 12 source closeout; this supersedes the original â€œdeferred/no authorizationâ€ phrasing above. The frontend first slice now contains the ten named selectable themes and preserves classic light/dark/system modes. Shared semantic tokens and theme palettes are covered by frontend tests; the contrast helper checks text, muted text and accent against the three primary surfaces and brand ink/accent. A preview is marked as sample-only and does not claim live business figures. Existing CSS reduced-motion support is retained.

Still unimplemented: backend/database-backed account persistence, tenant default, branch override, gym logo and colors, preference precedence and offline synchronization. No user preference persistence or tenant isolation can be claimed. Animation setting modes and complete page/operation animation coverage are not implemented. Installer, secure update and rollback support remain absent. Full responsive/accessibility/low-spec production qualification is outstanding.

Prompt 68 theme source checkpoint: `ad5d5033a4274d0ad815709888a0c1d2205706bf` (`Close branch-local reporting and start theme gallery`). The theme slice passed Gym Web and SuperAdmin automated suites and production builds on this source. Persistence and branding gates remain open.
