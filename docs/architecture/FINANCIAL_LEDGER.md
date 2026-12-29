# Member subledger

Amounts are nonnegative decimal values with at most two fractional digits and an explicit three-letter uppercase currency code, default PKR. Percentage discounts round to two places with midpoint to even. One command uses one currency. No exchange rate or currency conversion is inferred.

| Event | Debit | Credit |
| --- | --- | --- |
| Issued invoice | Receivable | Contract charges after discount and tax payable separately |
| Verified payment | Collections | Receivable and any unallocated member advance |
| Apply advance | Member advances | Receivable |
| Credit note | Adjustments | Receivable |
| Refund or reversal | Reopened receivable and returned advance | Collections |

Payment submission without posting and rejection have no journal effect. Approval posts once. A subsequent allocation cannot count as collection again. Gross collections use posting day. Refunds and reversals are shown separately. A full reversal cannot follow any refund. Each refund is bounded by remaining allocations and advance on its original payment. Corrections preserve original amounts and actors.

Receivables and payment lots are reconstructed from immutable events. Aging starts the day after due date. UUID-based INV and RCT identifiers survive replication. An RCT identifier on a pending payment reserves its number only. The UI makes receipt copies available after posting. Reprints show current correction state.

This is an operational subledger. Contract charges do not establish recognized accounting revenue or profit. Tax treatment, deferred revenue, legal numbering and statutory compliance require professional review.
