# Reporting metric definitions

- **Registered accounts**: distinct member rows in the authorized branch scope, independent of reporting date.
- **New registrations**: member registration dates inside the selected inclusive business-date range.
- **Active memberships**: latest available membership term per term ID whose existing domain status is Active at the report end date. This is a membership count, not a unique member count.
- **Assignments and renewals**: membership events whose local business date falls inside the range.
- **Recorded eligible entries**: in-entry observations not marked Denied or Reentry and not targeted by a correction. This is an observation metric and does not prove physical entry.
- **Unique visitors**: distinct member IDs among those eligible observations.
- **Cash received**: balanced journal debit movement into the `Collections` or configured `GL/` asset account on `verify` or `verifyAdvance` events in the range.
- **Refunds**: negative asset movement for member-scoped refund/reversal events in the range. Net collections equal cash received less refunds.
- **Invoice charges**: period credit movement to `Contract charges`. This is billed invoice value, not a statutory recognized-revenue assertion.
- **Other income**: credit less debit for `Income/` journal accounts.
- **Operating expenses**: debit less credit for `Expense/` journal accounts.
- **Management operating result**: invoice charges plus other income less operating expenses. It is an invoice-basis management proxy; it does not reconcile receivables, advance balances, taxes or statutory recognition.
- **Cash movement**: aggregate debit and credit activity on `Collections` and `GL/` accounts. Opening-balance and transfer events are excluded. Opening/closing balances and payment-method allocation are not currently reported.
- **Receivable aging**: outstanding invoice amount after verified allocation/credit history as of the selected report end date; actual invoice `Due` date determines Current (due date on or after as-of date), 1–30, 31–60, 61–90 and over-90-day overdue buckets. Missing due dates are reported separately. Aging is unavailable when more than 2,000 scoped source events are needed; no partial total is returned.

Undefined ratios, aging buckets, renewal/retention denominators and slot attribution are not emitted as fabricated zeros; those metrics are not yet implemented.
# 30-day membership retention

The current rate uses the latest eligible expired membership term per member whose term-end date is within the selected report period and at least 30 days before the report end. The numerator is distinct eligible members with a renewal term starting on the expiry date or within the following 30 days. The denominator is distinct cohort members with the complete observation window. If no member qualifies, the rate is unavailable (`null`), not zero. This is a renewal-retention measure only; expiration is not classified as churn.

## 30-day business exposure

Potential renewal exposure sums one stored package-version price per unambiguous active renewable membership ending in the next 30 days. Joining fees are excluded. This assumes renewal and is not guaranteed revenue. Members with multiple active terms are excluded and counted separately. Scheduled invoice exposure sums current outstanding balances whose actual due date falls in the same horizon, using ledger allocations as of the report date; it does not predict collection.
