# Business analytics

## Read model

`GET /api/v1/gym/reports` is a read-only, branch-scoped aggregate endpoint. It is registered from `MemberApi.MapMemberApi`, passes through the existing `IdentityStore` tenant transaction and commercial feature checks, and validates the requested branch against the caller's authorized branch set. Date windows are inclusive and limited to 366 business dates. Missing dates default to the tenant's current business date and the preceding 29 dates. The tenant's configured timezone determines the current day and membership event days.

The response has separate member, membership, attendance and finance sections. The backend returns each section only if the operator has its corresponding permission: `members.view`, `memberships.view`, `attendance.view`, or `finance.reports`. CSV requires `reports.export`; only daily aggregate values are exported. No member names, identifiers, phone, attendance detail or ledger operation identifiers are returned.

## Metric definitions

- **Registered accounts** is the present count of member account rows. **Current active accounts** uses the current member status. These are current-state values, not historical snapshots at every date in the selected range.
- **New registrations** counts account registration dates inside the selected range.
- **Membership states** use the latest event for each membership period and evaluate `MembershipPeriod.Status` at the range end. Assignments and renewals count matching event dates in the range. Active-by-plan counts current active periods by package code.
- **Recorded eligible entries** counts branch entry observations whose recorded status is not denied or re-entry and which do not have a recorded correction. **Unique members** is the distinct member count among those observations. These are application observations and do not prove physical entry.
- **Collections** follows the existing financial report convention for payment/verification journal debits. **Income** and **expenses** are net journal movement on `Income/` and `Expense/` accounts respectively. Collections are not recognized income or profit. Currency is not converted.
- Daily table dates use business dates. The inclusive selected period is expanded to one daily aggregate row per date. Values are assembled from current branch records, not a cached analytics warehouse.

`AnalyticsBuilder` and `MembershipAnalyticsBuilder` validate date windows and duplicate/invalid operation identities, and return aggregate values without identifiers. `ReportsApi` limits SQL reads by tenant, branch, date and currency where the source schema allows it. Query performance against a production-sized database remains unmeasured. Cross-branch comparisons, saved report definitions, scheduled reports, PDF exports, custom dimensions and a warehouse are not implemented in this tranche.
