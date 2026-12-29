# Synchronization authority

| Data | Authority and direction |
| --- | --- |
| Gym name, email, currency, time zone, preferences | Cloud to local profile projection. Preferences are retained in checkpoint metadata. |
| Assigned branch name and address | Bidirectional after bootstrap. Cloud validates the base version and assigns the accepted version. |
| Tenant and branch status | Cloud controls eligibility. Inactive scopes cannot fetch a final page. |
| Installation keys, validity, replacement and revocation | Phase 5B registry only. No replicated credential table. |
| Queue counters and conflict evidence | Installation reports. These are observations, never authorization. |
| Platform roles, subscriptions and entitlements | Cloud only, outside this feed. |
| Passwords, sessions, MFA, private keys, connection strings, biometrics, other branches and tenants | Excluded. |

No supported entity permits physical deletion through sync. Closure preserves history. There is no hard-delete tombstone transport in v1. A future deletable module needs a versioned tombstone, authorization, conflict handling for pending edits, and retention until all eligible cursors acknowledge or re-bootstrap. Add a typed schema, owner, dependency checks, bounded snapshot and adversarial tests before widening the allowlist. Finance requires immutable transaction IDs and reconciliation.
