# Phase 9A verification and continuation

Baseline 0a5e8f0. Preserved all 17 projects. Gym member finances remain separate from commercial SaaS billing. No expense management, cash closing, gateways, device integration or production deployment.

## 9A.1

- [Member billing](architecture/MEMBER_BILLING.md) attaches an immutable invoice to each new accepted membership assignment and renewal. It uses the period snapshot, even if subsequent prices change. Manual invoices support services, discounts and tax amounts.
- [Ledger](architecture/FINANCIAL_LEDGER.md) records balanced journal entries, multi-invoice and partial payments, pending decisions, excess advances, allocations, refunds, reversals and credit notes. Balances are projections. Manual verification never contacts a payment provider.
- [Database and API](architecture/GYM_FINANCE.md) covers GET and POST /api/v1/gym/finance and migrations 20270102010001_CloudMemberFinance and 20270102010002_LocalMemberFinance. Runtime inserts are subject to forced RLS, composite keys, immutable versions, identifier checks, journal balancing and allocation target checks. The application enforces remaining balance under a transaction lock. This trust boundary requires restricted runtime credentials.
- [Security](security/FINANCIAL_SECURITY.md) covers permissions, approval and sensitive data. Production offline human login and disconnected payments remain disabled.

## 9A.2

- [Financial synchronization](architecture/FINANCIAL_SYNCHRONIZATION.md) extends the existing signed installation exchange. Membership intent can originate locally. Posting and settlement happen in the cloud. Authorized branch replicas receive confirmed financial history. No independent offline cash posting.
- Full-payment, minimum installment, credit limit and grace rules use versioned package settings. Membership dates, branch and account restrictions continue to apply. No physical entry decisions are made.
- [Gym Web guide and seven screenshots](frontend/FEE_COLLECTION_GUIDE.md) cover the Finance Center, member profile, statement, dues, invoice details, collection, receipt and correction controls. Default posting is pending. The isolated browser fixture explicitly authorizes immediate cash posting for an approver.

## Evidence

| Check | Result |
| --- | --- |
| Clean .NET Release solution build | 0 warnings, 0 errors |
| Backend harness | 147 passed, 0 failed, 0 skipped |
| PostgreSQL facts included above | 36 passed |
| Gym Web and SuperAdmin tests | 19 and 15 passed |
| Combined | 181 passed, 0 failed, 0 skipped |
| Live Chrome workflow | Passed in backend harness |
| Both React production builds and local disconnected asset smoke test | Passed |
| ESLint for both apps and shared sources | Passed |
| npm audits and transitive NuGet scans | Zero reported vulnerabilities in both portals and 15 C# projects |

The temporary PostgreSQL 17.12 EDB archive matched the approved SHA-256 digest. Both full runs used fresh loopback-only synthetic clusters and restricted runtime roles. The final run included database journal checks and refund replay. Clusters stopped after testing. The formatter emitted a workspace loading warning. Vite noted that its external temporary output directory would not be emptied. No warnings were suppressed.

The synthetic PostgreSQL suite exercises aggregate versions, concurrent attempts, matching replay and changed payload rejection, staff permission checks, branch and tenant isolation, runtime deletion denial, lost membership acknowledgment, single invoice per assignment and renewal, and local import. The domain suite checks balanced debits and credits, precision, discounts, mixed allocations, advances, stale pending allocation reconciliation, payment eligibility after refund, rejection, credit notes and reversal bounds.

Browser verification used Chrome with the isolated certificate, synthetic identities and synthetic amounts. It exercised membership billing, fee collection, receipt preview, PDF generation and a return to a single payment entry. The refund screenshot shows the form. Browser coverage does not establish physical printer compatibility. Earlier runs identified independent MFA key stores in the cashier test and stale member statement data after assignment. The tests now share the isolated fixture key store. Membership changes invalidate finance queries. No production security setting changed.

## Remaining qualification

See [release blockers](RELEASE_BLOCKERS.md). No disconnected payment queue, allocation reservation or offline refund capability. Do not enable offline posting. Tests for disconnected collections, multi-page replica reconstruction after restore, live staff re-enrollment and hardware printing remain unexecuted. Pending allocation reconciliation is an online mechanism. The payment-dependent eligibility tests exercise domain rules. Dedicated end-to-end expired-license, reactivation, large-volume and all custom-role permutations need further qualification.

This version issues invoices directly and uses compensating credits instead of a draft or void editor. Package discounts are contractual. There is no promotion engine or separate multi-stage refund request queue. Refund authorization requires a different actor from the collector. Existing pre-migration memberships need reconciliation. A4 and thermal widths are browser layouts. Verify local policies, legal numbering and financial treatment independently before rollout.

## File inventory

- Modified Gymvoryn.Application/Security/AccessRules.cs
- Modified Gymvoryn.Domain/Members/Membership.cs
- Modified Gymvoryn.Infrastructure/Identity/MemberTransfer.cs
- Modified Gymvoryn.Infrastructure/Identity/MembershipApi.cs
- Modified Gymvoryn.Sync/MemberReplica.cs
- Modified Gymvoryn.Tests/Database/BrowserTests.cs
- Modified Gymvoryn.Tests/Database/MemberTests.cs
- Modified Gymvoryn.Tests/Database/PersistenceTests.cs
- Modified Gymvoryn.Web/tests/browser.mjs
- Modified docs/RELEASE_BLOCKERS.md
- Modified frontend/Members.tsx
- Modified frontend/Memberships.tsx
- Modified frontend/Workspace.tsx
- Modified frontend/checks.tsx
- Added Gymvoryn.Domain/Members/MemberFinance.cs
- Added Gymvoryn.Infrastructure/Identity/FinanceApi.cs
- Added Gymvoryn.Infrastructure/Migrations/Cloud/20270102010001_CloudMemberFinance.cs
- Added Gymvoryn.Infrastructure/Migrations/Local/20270102010002_LocalMemberFinance.cs
- Added Gymvoryn.Tests/Database/FinanceTests.cs
- Added docs/architecture/FINANCIAL_LEDGER.md
- Added docs/architecture/FINANCIAL_SYNCHRONIZATION.md
- Added docs/architecture/GYM_FINANCE.md
- Added docs/architecture/MEMBER_BILLING.md
- Added docs/frontend/FEE_COLLECTION_GUIDE.md
- Added docs/frontend/screenshots/gym-finance-collection.png
- Added docs/frontend/screenshots/gym-finance-dashboard.png
- Added docs/frontend/screenshots/gym-finance-dues.png
- Added docs/frontend/screenshots/gym-finance-invoice.png
- Added docs/frontend/screenshots/gym-finance-receipt.png
- Added docs/frontend/screenshots/gym-finance-refund.png
- Added docs/frontend/screenshots/gym-finance-statement.png
- Added docs/security/FINANCIAL_SECURITY.md
- Added frontend/Finance.tsx
- Added frontend/fees.css
- Modified Gymvoryn.Infrastructure/Identity/MemberApi.cs
- Added this report. No files removed.
