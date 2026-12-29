# Agreement billing

New accepted assignments and renewals post exactly one invoice using the immutable membership period ID as the invoice operation. Joining fee, package name, price, discount, currency and dates come from the accepted snapshot. The due date is the start plus the configured due days. Price changes do not recalculate old charges. Cancellation and freeze never delete invoices. Review corrections explicitly.

The invoice is an obligation, independent of commercial SaaS billing. Automatic accrual is part of membership acceptance. Separate financial command permissions and the finance feature control collection. Historical periods created before the migration are not silently charged. Reconcile historical obligations before rollout. Manual service invoices accept explicit tax amounts. No jurisdictional tax policy is assumed.

## Eligibility

The active member, valid agreement, authorized branch, schedule and any visit conditions still apply. When settlement is required a missing invoice or credited balance fails closed. Defaults require zero outstanding after verified posting. The owner can explicitly permit a minimum verified installment, a balance within a credit limit, or a business-date grace period from the start. These are alternative allowances. Zero disables each exception. Pending payments never contribute. A refund changes subsequent eligibility calculations. No physical access action occurs.

Membership pricing approval is the existing memberships approval policy. Manual invoice discounts require finance.discount and finance.approve above GymFinance:DiscountApprovalThreshold, which defaults to zero. A joining fee waiver can be represented by an approved equivalent fixed discount. There is no campaign scheduler, automatic back-billing or installment calendar.
