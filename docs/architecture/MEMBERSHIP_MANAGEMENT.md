# Branch membership management

A package belongs to one tenant branch. Create the same code separately at another branch to offer it there. A code identifies a version stream within that branch. A package edit publishes a new version. Deactivation replaces destructive deletion. Each period snapshots the package, terms, days or calendar units, daily schedule, renewal and freeze policy, price, joining fee, currency and fixed discount. No member payments are recorded.

## API

Cloud gym sessions use /api/v1/gym/memberships. GET requires branch, accepts member and page, and returns today, package versions, period projections, history, account-specific eligibility, status and package counts, renewal count and expiration windows. Periods and events page independently in groups of 20. Set export=true for an audited JSON page requiring memberships.export. Package versions are returned together. The client must reload after a version conflict.

POST uses operation UUID, branch, action and expected stream version. For package, provide plan with the next version and branch. Use day, week, month or year and a positive duration. For assign or renew provide member, package (version operation ID), start and optional approved discount. For freeze, resume, cancel or suspend supply member, period and reason. Freeze also requires until. Commands return the committed event. Retry the identical body with the original operation ID after a lost response.

Gym realm and memberships.view are required. Assignment requires create. Other actions require update. Only owners publish packages. Discounts, cancellation and suspension require approve. Write access also requires an active tenant and memberships in commercial plan and license policy. Branch ownership is checked server-side. Platform sign-in gives no automatic access.

## Storage

Apply 20270101010001_CloudMemberships and 20270101010002_LocalMemberships independently using the established migration roles. Back up both stores first. Roll forward on failure. Each creates append-only membership_events with tenant, branch, operation, revision, stream, version, member, package event reference, dates and JSON snapshot. Composite references preserve tenant and branch ownership. Runtime grants permit reading and inserting under forced RLS. Local policy additionally matches the bound installation branch. Unique operations, stream versions, positive duration checks and a branch expiry index protect history.

The membership obligation contract uses tenant, member and stable period ID, amount and currency. Future financial integration must consume each period once, verify the commercial terms, and record settlement separately. Never issue a receipt from assignment or renewal alone.
