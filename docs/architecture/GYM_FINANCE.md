# Gym member finance

The cloud gym realm owns member accounts. No platform or SaaS billing model participates. The current unit of posting is one member in one home branch and one currency per command. The server chooses tenant, actor, business day and UTC time. The UI lists one selected branch and separates currency totals.

## Contracts

GET /api/v1/gym/finance requires branch. Optional member, page, search, from, to, method and export select account, one-based page, name or number, inclusive business dates, payment method and audited export. The response returns people, invoices, payments, authorized history, per-currency metrics and member version. Each list pages in groups of 20. Metrics cover the entire selected account or branch irrespective of list filters. Export returns a JSON page including the accompanying financial data.

POST /api/v1/gym/finance accepts operation, member, branch, expected member version, action and currency. Use a new UUID for each new instruction. On timeout retry the exact original request before issuing a new instruction. Reload the statement after conflicts. The response is the committed event. GET on the member statement is the read path for receipt reprints.

- invoice takes lines of name and amount, due date, fixed discount or percent, tax amount and discount reason.
- payment takes amount, method, optional cash reference or required noncash reference and allocations of invoice UUID and amount. Excess becomes advance on posting.
- verify and reject reference the payment as source. Rejection requires reason. verifyAdvance requires reconciliation permission and reason.
- allocate references the original deposit and takes amount equal to the allocation sum.
- credit references an invoice. refund and reverse reference the original payment. Supply amount, reason and any invoice allocations to reopen.

## Database

Apply 20270102010001_CloudMemberFinance and 20270102010002_LocalMemberFinance with the existing migration identities after backing up both stores. Each creates member_finance, adds the membership event composite reference key and enforces tenant operation, reference, period and member version uniqueness. The cloud generates revisions. Local imports retain them. Runtime roles receive select and insert under forced tenant RLS. Local policy also requires the bound branch. Correct mistakes with compensating events and roll migrations forward. No destructive downgrade.

The design reads full branch event history to derive balances before paging. Benchmark and add verified read projections before high-volume rollout.
