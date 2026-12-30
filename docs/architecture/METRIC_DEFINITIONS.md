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

Undefined ratios, aging buckets, renewal/retention denominators and slot attribution are not emitted as fabricated zeros; those metrics are not yet implemented.
