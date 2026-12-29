# Commercial billing

Gymvoryn.Billing owns commercial pricing, period arithmetic and ledger projections. Infrastructure handles cloud persistence and authenticated HTTP operations. No local financial storage, member fees, gateway or license issuance is involved.

## Persistence

Apply CloudDbContext migration 20261230010000_Billing with the existing cloud migrator before deploying API changes. LocalDbContext is unchanged. Back up the registry and ledger together and test recovery separately. The migration refuses destructive downgrade. Repair by reviewed forward migration.

saas_plans stores immutable plan versions keyed by code and version with actor and creation timestamp. saas_entries stores a JSON event per operation, keyed by tenant and sequential revision. It references the tenant, any plan version and original financial operations. Unique operation UUIDs, per-tenant invoice period starts and normalized references protect against duplication. The service takes a tenant transaction lock, checks the expected revision and writes the event and security audit in the same transaction. Identical retries by the original actor return current state. Changed or stale submissions conflict.

The event model uses typed commands for payments, allocations, approval, rejection, reversal, refund and credit notes. One payment is allocated to exactly one invoice. Its approval references the recording operation. A posted invoice snapshots customer name, plan, period, line price, discount, tax, dates and number. Numbers use GV- followed by the issuing UUID. Never edit an issued invoice. A credit reduces the unpaid amount. Refund and full remaining reversal reduce verified receipts and reopen debt. An unverified recording reserves the amount against further postings. No funds move through this application.

## HTTP contract

Cloud platform routes start at /api/v1/platform/billing.

| Method and route | Contract |
| --- | --- |
| GET /plans | All immutable versions ordered newest first within code |
| POST /plans | Plan with next version, explicit prices, currency, limits, features and trial days |
| GET /accounts | page starting at 1, search by gym or invoice, status, invoices=true, optional from and to issue dates. Returns ten accounts per page with statements and history |
| POST /accounts/{tenant} | Command with action, UUID key, expected ledger version and action-specific fields |
| GET /summary | Counts and separate amounts per currency |
| GET /api/v1/gym/subscription | Separate authenticated owner route with tenant from session |

Assignment, trial and change take terms. Financial commands reference the invoice UUID. Record takes amount, currency, date, method and unique reference. Verify and reject take the original payment key. Refund and reverse require that key, amount, currency and new reference. Credit requires the latter three. Invalid business input returns 400. Refresh after 409 before deciding whether to retry. Unknown tenants return 404.

## Accounting conventions

Prices use decimal amounts with at most two fractional digits. Fixed and percentage discounts are exclusive. The inclusive discount-through date is evaluated against period start. Tax is configured per agreement on the discounted amount. Discount and tax round separately to cents, midpoint away from zero. Annual pricing is explicit. Estimated ARR uses annual pretax discounted price or twelve times monthly price for currently active paid agreements. Estimated MRR is ARR divided by twelve per currency. Net collected is cumulative verified payments less refunds and reversals, including tax. Outstanding includes unpaid invoices even before due. There is no FX conversion, statutory accounting or income recognition.

Ledger reads currently replay history in memory before filtering and pagination. Before large-volume deployment add indexed read projections, retention planning, decimal precision rules for additional currencies and performance qualification.
