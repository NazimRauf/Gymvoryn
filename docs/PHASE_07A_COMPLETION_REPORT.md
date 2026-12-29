# Phase 7A · Commercial subscriptions and billing

Baseline 1da976a. All 17 projects preserved. The local commit containing this report identifies this checkpoint. No remote publication.

## Scope

The Billing project now calculates commercial periods, discounts, taxes, immutable invoice lines, allocations, refunds, reversals, credit notes and dated entitlement grants. The cloud API exposes versioned plan publishing, account statements, subscription commands, manual collection, approval, per-currency reporting and an owner-only statement. CloudDbContext adds migration 20261230010000_Billing. Both catalog and financial journal are append-only for runtime roles. No local migration or sync expansion was required.

[API contracts and reconciliation](architecture/SAAS_BILLING.md) · [Lifecycle and hourly scheduler](architecture/SUBSCRIPTIONS.md) · [Entitlements](architecture/ENTITLEMENTS.md) · [Security](security/BILLING_SECURITY.md) · [Operator guide](frontend/BILLING_GUIDE.md)

## Verification

| Check | Result |
| --- | --- |
| Release solution rebuild | 0 warnings, 0 errors |
| Backend | 115 passed, 0 failed, 0 skipped |
| Included PostgreSQL integration tests | 31 passed |
| Included Chrome workflows | 3 passed |
| Web and SuperAdmin Vitest | 15 and 14 passed |
| Combined | 144 passed, 0 failed, 0 skipped |
| React production builds and ESLint | Both passed, shared lint passed |
| Offline local asset smoke check | Passed with offline sign-in disabled |
| Advisory checks | No known vulnerabilities reported by either npm audit or transitive NuGet scans of all 15 C# projects |

The temporary PostgreSQL 17.12 EDB archive matched the prior verified SHA-256. Loopback clusters used synthetic gyms, generated credentials and restricted roles. Cloud and local migrations ran. The tests covered concurrent manual payments, duplicate references, idempotent retry, partial verification, credit and refund balances, immutable history permissions, tenant RLS, simultaneous renewal scans, calendar boundaries, trial expiry, estimated recurring versus collected revenue and suspension. Clusters stopped and temporary resources were removed.

Chrome exercised plan publication, yearly assignment, invoice search, payment recording, verification, receipt display, the commercial dashboard and the owner view. An early full run timed out during invoice search. The test now waits for the destination heading and checks the filter. The final suite passed. The solution formatter reported workspace loading warnings and Vite noted an external temporary output directory. Builds used fresh output for local tests.

[Synthetic plan comparison](frontend/screenshots/platform-plans.png) · [Subscriptions](frontend/screenshots/platform-subscriptions.png) · [Billing](frontend/screenshots/platform-billing.png) · [Dashboard](frontend/screenshots/platform-commercial.png) · [Owner view](frontend/screenshots/gym-subscription.png)

## Operating limits and decisions

No default prices or provider integrations. Turn on Billing__SchedulerEnabled explicitly for the hourly worker. Automatic invoice scans were exercised directly without a real one-hour wait. Payment verification is manual and permits the same authorized approver. Print output, physical receipts, every correction path, every limit denial, production load and jurisdiction-specific compliance were not independently verified. The service currently replays full histories before paging, uses two decimal places and models one subscription stream per gym. Changes take effect at period boundaries. No proration or reopening cancelled streams. Unassigned gyms retain previous access. Growth controls cover new branches and installation registrations only. Offline licensing, production offline human login and later modules remain outside scope.

## Inventory

### Created

- Gymvoryn.Billing/Commercial.cs
- Gymvoryn.Infrastructure/Identity/CommercialApi.cs
- Gymvoryn.Infrastructure/Migrations/Cloud/20261230010000_Billing.cs
- Gymvoryn.Tests/Database/BillingTests.cs
- docs/architecture/ENTITLEMENTS.md
- docs/architecture/SAAS_BILLING.md
- docs/architecture/SUBSCRIPTIONS.md
- docs/frontend/BILLING_GUIDE.md
- docs/frontend/screenshots/gym-subscription.png
- docs/frontend/screenshots/platform-billing.png
- docs/frontend/screenshots/platform-commercial.png
- docs/frontend/screenshots/platform-plans.png
- docs/frontend/screenshots/platform-subscriptions.png
- docs/security/BILLING_SECURITY.md
- frontend/Billing.tsx
- docs/PHASE_07A_COMPLETION_REPORT.md

### Modified

- Gymvoryn.Cloud.API/Program.cs
- Gymvoryn.Infrastructure/Gymvoryn.Infrastructure.csproj
- Gymvoryn.Infrastructure/Identity/Directory.cs
- Gymvoryn.Infrastructure/Identity/IdentityHosting.cs
- Gymvoryn.Infrastructure/Identity/InstallationRegistry.cs
- Gymvoryn.Tests/Database/BrowserTests.cs
- Gymvoryn.Tests/Database/PersistenceTests.cs
- Gymvoryn.Web/tests/browser.mjs
- frontend/Workspace.tsx
- frontend/checks.tsx
- frontend/client.ts
- frontend/organizations.css

No files removed.
