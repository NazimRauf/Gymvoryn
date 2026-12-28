# Frontend verification

## Local commands

Use the existing solution root and a compatible Node installation. The verified environment used Node 26, Chrome on Windows, .NET 10 targets and PostgreSQL 17.12. Keep frontend beside the two app directories. Install both projects because the browser runner and axe-core live under Gymvoryn.Web.

```powershell
foreach ($project in 'Gymvoryn.Web','Gymvoryn.SuperAdmin') {
    Push-Location $project
    npm.cmd ci
    npm.cmd run build
    npm.cmd run lint
    npm.cmd test
    npm.cmd audit --include=dev --include=optional --include=peer
    Pop-Location
}
node Gymvoryn.Web/node_modules/eslint/bin/eslint.js --config Gymvoryn.Web/eslint.config.js frontend
```

### Mocked component and client tests

Each app runs eleven Vitest cases from frontend/checks.tsx with its own realm prefix. React Testing Library exercises invalid form submission, keyboard input and password visibility, recovery input and generic failures, invitation and activation, protected deep links, denied navigation, theme controls, unavailable API feedback, cache clearing, logout, concurrent refresh, revocation, failed renewal, regional formatting and the local sign-in block. The mock Axios adapter exists only in the test entry. These tests do not verify production credentials or database access.

### Real browser with isolated identity middleware

Follow [test database setup](../development/DATABASE_SETUP.md) for two empty isolated databases, all restricted logins including gym_console and process-only connection strings. Use the two default cloud-mode production builds, Chrome and the installed playwright-core package. Never use a production database or customer credentials.

```powershell
$env:GYM_TEST_POSTGRES = '1'
$env:GYM_BROWSER = '1'
dotnet build Gymvoryn.slnx -c Release
dotnet test Gymvoryn.Tests -c Release --no-build
```

The browser cases are opt-in. Without both flags they report skipped. Use a fresh isolated pair per run. No destructive cleanup is performed by the fixture. The integration tests share the single synthetic platform administrator within a fixture so they exercise the normal first-account constraint.

The fixture runs Kestrel on a random loopback port using the actual identity middleware, store, static production files, an in-memory test key provider and controlled test time. It provisions synthetic accounts with the normal enrollment service. Login details and a fresh TOTP travel over redirected standard input. The runner strips database variables from its child process environment. The Playwright routing bridge forwards requests to the real server using Node HTTPS with only the temporary certificate as its trust anchor. No fabricated login responses, certificate verification bypass, browser trust exception or system certificate installation are used. The browser does not directly negotiate the server TLS connection. Normal browser trust of the development certificate remains unverified and the local .NET development certificate is untrusted.

Chrome exercises the two sign-ins, MFA, dashboards, mobile navigation, Escape, theme change, logout including HTTP 204, absence of local and session storage entries, and a reload with API requests blocked. It rejects external requests. It captures the four desktop screenshots under docs/frontend/screenshots. The tests run with reduced motion and check the media preference and computed transition duration. Horizontal overflow checks cover 1024, 768 and 390 CSS pixels in addition to the 1440 desktop captures.

Automated axe-core checks use WCAG 2.0 and 2.1 A and AA tags on the dark sign-in and dashboard pages and the light mobile dashboard. They do not certify overall conformance. Manual screen-reader, cross-browser, high zoom and low-end hardware testing remain recommended.

### Local assets without internet

Build a separate output directory to avoid replacing the cloud gym build. Use an empty temporary folder under your control.

```powershell
Push-Location Gymvoryn.Web
$env:VITE_GYM_MODE = 'local'
$bundle = Join-Path $env:TEMP ([guid]::NewGuid().ToString('N'))
npm.cmd run build -- --outDir $bundle
Remove-Item Env:VITE_GYM_MODE
node tests/local-assets.mjs $bundle
Pop-Location
```

This test fulfills only static bundle requests from disk. It blocks external and API calls and checks a locally packaged font, local API unavailable state, theme selection, disabled login, and automated accessibility. It proves that the assets work without an external network origin when served locally. No service worker provides cached navigation when the local static server is down. Production offline authentication remains disabled.
