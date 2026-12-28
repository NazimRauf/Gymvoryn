# Gymvoryn Phase 4 completion report

Power Your Fitness Business.

Verified on 2026-12-28 against baseline 8f714dd. All 17 Visual Studio projects remain. The shared source directory is a private local npm dependency. The local checkpoint containing this report can be identified with `git log -1 --format=%H -- docs/PHASE_04_COMPLETION_REPORT.md`. No remote publication, production deployment or Phase 5 work.

## Delivered portals

Gymvoryn.Web and Gymvoryn.SuperAdmin have separate Vite entries, artwork, sign-in flows, API prefixes and permission-aware navigation. The new G symbol, local photography and architecture artwork, typography and theme tokens replace the starter visuals. Motion handles transitions and GSAP supplies optional ambient movement. CSS accommodates reduced motion and responsive drawers.

The portals provide credential validation, authenticator and recovery-code verification, invitation activation, display of initial recovery codes, expiration, password changes, confirmed logout, permission-aware dashboards, account details, access lists, history, service indicators and an authorized searchable staff directory. Gym Web also provides a branch selector. Unauthorized and unknown pages use dedicated feedback. Only real returned metrics appear. Other operational modules are marked upcoming. User administration is read-only in the UI. There is no fictitious billing or synchronization activity.

The typed Axios client stores the rotating bearer in memory, deduplicates refresh, handles 401 and 403 separately, cancels requests and resets private query data. A reload requires login. Backend authorization and RLS are unchanged. API production source files were not changed. Local asset packaging is supported, while local sign-in remains blocked pending secure provisioning. No private service-worker cache exists.

## Results

| Check | Observed result |
| --- | --- |
| Nonincremental .NET Release solution build | Passed, 0 warnings and 0 errors |
| Combined xUnit run | 85 passed, 0 failed, 0 skipped. All 83 prior cases including 21 PostgreSQL cases plus two live Chrome cases |
| Database verification | Independent cloud and local migrations applied in the fixture. Full scripts also applied separately under gym_migrator. Each store retained 12 forced RLS tables |
| Gym Web Vitest | 11 passed, 0 failed, 0 skipped |
| SuperAdmin Vitest | 11 passed, 0 failed, 0 skipped |
| Chrome | Live synthetic gym and console MFA sign-in, authorized dashboard, navigation, theme, sign-out, storage and unavailable API checks passed |
| Separate local-mode browser check | Static files and font loaded without external or API access. Offline sign-in remained disabled |
| Responsive and accessibility | 1440px screenshots, width checks at 1024, 768 and 390px, mobile drawer and Escape, reduced motion, light theme, automated axe WCAG 2.0 and 2.1 A/AA scans passed on tested screens |
| React verification | Both production builds and app ESLint checks passed. Shared frontend ESLint passed |
| Advisory checks | No known findings in 15 C# projects including transitive packages or either npm tree including development, optional and peer dependencies |

The mocked tests run the same suite against both realm prefixes. They include validation failures, enrollment and recovery, denied navigation, cache clearing, session renewal and revocation. The Chrome cases used actual Phase 3 middleware, synthetic credentials and PostgreSQL. Login used a freshly generated authenticator code. Browser tests used a test-only HTTPS bridge with the temporary Kestrel certificate as its trust anchor. The ordinary Windows development certificate remains untrusted. No TLS validation or machine security setting was disabled. Browser-native trust, hardware authenticators, physical devices and production HTTPS were not tested.

Initial checks caught an oversized entry bundle, a test bridge method invocation error, Windows TLS key handling, accessible labels missing the visible Soon text, a logout selector ambiguity and an assumption that the shared platform account had only one sign-in. These were corrected before the successful combined run.

## Production sizes

Vite reports decimal kilobytes. Sizes are minified before and after gzip. Images are WebP files. Fonts are served locally.

| Asset | Gym Web | SuperAdmin |
| --- | --- | --- |
| Entry JS | 441.57 / 146.84 | 441.58 / 146.84 |
| CSS | 21.51 / 8.02 | 21.51 / 8.02 |
| Lazy workspace JS | 24.59 / 8.85 | 24.59 / 8.85 |
| Lazy GSAP JS | 69.99 / 27.30 | 69.99 / 27.30 |
| Hero image | 133,988 bytes | 196,754 bytes |

Vite also emits shared runtime, layout and measurement chunks. Sizes above do not represent total page transfer. The earlier 512 kB entry was split without increasing warning thresholds.

## Test safety and limitations

PostgreSQL 17.12 was downloaded from EDB and checked against the vendor SHA-256 and the previous verified digest. Six temporary cluster runs used loopback, synthetic data, random SCRAM secrets and restricted application roles. All stopped and the temporary directory was removed. Screenshots show synthetic display names, real test permissions and generated login history. No password, invitation, seed or bearer is included.

Normal development proxy TLS requires a trusted certificate. Frame protection and other response headers require a host that consumes the supplied header rules. Full Urdu translation, comprehensive assistive technology testing, cross-browser compatibility, extended background-session behavior, production offline provisioning, operator write workflows and performance on reception hardware remain unverified or deferred. There is no claim of complete WCAG conformance.

## Screenshots

| Portal | Sign-in | Dashboard |
| --- | --- | --- |
| Gym | [Login](frontend/screenshots/gym-login.png) | [Dashboard](frontend/screenshots/gym-dashboard.png) |
| Platform | [Login](frontend/screenshots/platform-login.png) | [Dashboard](frontend/screenshots/platform-dashboard.png) |

[Design system](frontend/DESIGN_SYSTEM.md) · [Animation](frontend/ANIMATION_GUIDELINES.md) · [Authentication](frontend/AUTH_INTEGRATION.md) · [Components](frontend/COMPONENT_LIBRARY.md) · [Testing](frontend/FRONTEND_TESTING.md)

## Created files (28)

- Gymvoryn.SuperAdmin/public/_headers
- Gymvoryn.SuperAdmin/public/hero.webp
- Gymvoryn.SuperAdmin/tests/portal.test.tsx
- Gymvoryn.Tests/Database/BrowserTests.cs
- Gymvoryn.Web/public/_headers
- Gymvoryn.Web/public/hero.webp
- Gymvoryn.Web/tests/browser.mjs
- Gymvoryn.Web/tests/local-assets.mjs
- Gymvoryn.Web/tests/portal.test.tsx
- docs/frontend/ANIMATION_GUIDELINES.md
- docs/frontend/AUTH_INTEGRATION.md
- docs/frontend/COMPONENT_LIBRARY.md
- docs/frontend/DESIGN_SYSTEM.md
- docs/frontend/FRONTEND_TESTING.md
- docs/frontend/screenshots/gym-dashboard.png
- docs/frontend/screenshots/gym-login.png
- docs/frontend/screenshots/platform-dashboard.png
- docs/frontend/screenshots/platform-login.png
- frontend/Login.tsx
- frontend/Portal.tsx
- frontend/Workspace.tsx
- frontend/checks.tsx
- frontend/client.ts
- frontend/package.json
- frontend/portal.css
- frontend/region.ts
- frontend/ui.tsx
- docs/PHASE_04_COMPLETION_REPORT.md

## Modified files (24)

- Gymvoryn.SuperAdmin/index.html
- Gymvoryn.SuperAdmin/package-lock.json
- Gymvoryn.SuperAdmin/package.json
- Gymvoryn.SuperAdmin/public/favicon.svg
- Gymvoryn.SuperAdmin/src/App.css
- Gymvoryn.SuperAdmin/src/App.tsx
- Gymvoryn.SuperAdmin/src/index.css
- Gymvoryn.SuperAdmin/src/main.tsx
- Gymvoryn.SuperAdmin/tsconfig.app.json
- Gymvoryn.SuperAdmin/vite.config.ts
- Gymvoryn.Tests/Database/IdentityApiTests.cs
- Gymvoryn.Tests/Database/IdentityTestHost.cs
- Gymvoryn.Tests/Database/PostgresFixture.cs
- Gymvoryn.Web/index.html
- Gymvoryn.Web/package-lock.json
- Gymvoryn.Web/package.json
- Gymvoryn.Web/public/favicon.svg
- Gymvoryn.Web/src/App.css
- Gymvoryn.Web/src/App.tsx
- Gymvoryn.Web/src/index.css
- Gymvoryn.Web/src/main.tsx
- Gymvoryn.Web/tsconfig.app.json
- Gymvoryn.Web/vite.config.ts
- docs/architecture/AUTHENTICATION.md

No files removed.

## Recommended Phase 5 work, subject to approval

Agree the first operational workflow and its authorization model, then implement tenant onboarding and branch administration with audited server-side validation. Add end-to-end negative tests for tenant and branch access, verified empty states and browser accessibility regression checks. Keep provisioning and synchronization behind their own approval gates.
