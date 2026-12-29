# Phase 9B verification and handoff

Baseline b2a6b0b. All 17 projects retained. No production deployment. The local checkpoint ID can be obtained with git log -1 -- docs/PHASE_09B_COMPLETION_REPORT.md.

## Delivered

- 9B.1 extends the existing immutable member journal with branch accounts, opening entries, categories, scheduled expense drafts, approvals, direct thresholds, payments, reversals, other income and same-branch transfers. See [accounts and API](architecture/FINANCIAL_ACCOUNTS.md) and [expense workflow](architecture/EXPENSE_MANAGEMENT.md).
- 9B.2 adds register assignment, cash sessions, closing and variance review, period locks, historical invoice preview and recovery, reports and restricted CSV. See [cash](architecture/CASH_MANAGEMENT.md), [reconciliation](architecture/FINANCIAL_RECONCILIATION.md), [reporting](architecture/FINANCIAL_REPORTING.md) and [Gym Web guide and nine screenshots](frontend/FINANCE_MANAGEMENT_GUIDE.md).
- GET and POST /api/v1/gym/finance/operations use existing gym authorization and ledger history. Independent migrations 20270103010001_CloudBranchFinance and 20270103010002_LocalBranchFinance. Existing installation replication supports branch events. Authority remains in the cloud.
- Signed staff grant tests use isolated test enrollment and temporary keys. Failed eligibility revokes the local session. Production offline staff login and financial writes remain disabled.

## Evidence

Release solution build passed with zero errors and warnings. Both Vite builds, disconnected asset check, both ESLint runs and shared lint passed. Formatting emitted a workspace loading warning. Vite preserved the external temporary output directory.

- Backend 154 passed, zero failures or skips, including 38 PostgreSQL tests. Temporary loopback PostgreSQL 17.12 with synthetic records and restricted roles. Both migration paths exercised. Tested concurrent opens, duplicate closing, altered retries, branch denial, historical invoice recovery and replay, income and cash summary, branch event replication and local staff revocation. Domain tests cover journal equality, thresholds, independent approval, reversal, recurring occurrence, transfer, locks and variances.
- Live Chrome workflows included in backend count. Gym workflow created a drawer, submitted a draft, posted a direct expense, transferred funds and closed with a shortage. The approval screenshot shows the queue. Independent approval is covered separately in domain tests.
- Gym Web 20 passed after extending the asynchronous expense test wait. SuperAdmin 15 passed. Combined 189 passed. npm audits reported zero vulnerabilities and NuGet direct and transitive checks were clean for all 15 C# projects.

## Outstanding qualification

See [release blockers](RELEASE_BLOCKERS.md). Synthetic grant testing does not qualify production enrollment, permission refresh or disconnected cash authority. No offline balance reservations or automatic late allocation recovery. Branch replication testing sampled an account event. Full per-action outage, lost acknowledgment and re-bootstrap matrices remain unverified. Concurrent register opening was tested separately from the payment-versus-close race, which still needs dedicated testing. Validate export and period roles across custom permission combinations, all report totals at scale, physical print output and independent financial policy before rollout. No statutory compliance claim. Recurrence requires an operator. No automated payroll, external banking, denomination worksheet or interbranch settlement.
