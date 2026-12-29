# Eligibility contract

MembershipEligibility.Check evaluates an authorized member and their period for a branch at a tenant-local time. The API loads both through authenticated tenant and branch scope. The period must belong to the requested member. Never accept a client-supplied snapshot as proof.

The result carries Allowed and Reason. Reasons include account, branch, period, schedule, visits_unverified, settlement_unverified and eligible. A suspended account, future term, freeze, suspension, cancellation, expiry or wrong branch denies eligibility. Daily access uses minutes from midnight with an exclusive closing minute. Use 0 through 1440 for all day. Overnight and weekday-specific schedules are unsupported. Visit caps and settlement requirements fail closed because there is no verified visit or payment ledger.

This result does not authenticate a person, authorize a physical device or control emergency egress. Never use it to block an exit.
