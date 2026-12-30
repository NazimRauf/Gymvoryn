# Membership analytics

The current branch report uses the latest stored membership term per term ID at the selected report end date. Active, Frozen, Suspended, Expired, Scheduled and Cancelled are existing domain states. Assignment and renewal event counts are range-filtered. Active package distribution uses the term's versioned plan code, not today's package price. Upcoming expiry counts use the `End` date from active versioned terms and cumulative windows of 7, 15 and 30 days after the report end date.

The report distinguishes member account totals from membership-term totals. It does not yet provide upcoming expiry windows, membership duration, renewals/retention/churn cohorts, returning members, package invoice/collection/outstanding comparisons, or a verified definition for a renewal-rate denominator. Expiry is not treated as confirmed churn.
