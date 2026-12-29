# Commercial licensing

Billing owns the agreement and payment ledger. Cloud licensing reads the current Phase 7A grant under the commercial tenant lock. The existing installation scheme proves possession of a separate machine key using a fresh challenge and body digest. Human authentication remains separate. A successful machine challenge does not create a user session.

## API

| Method and path | Authority and behavior |
| --- | --- |
| GET /api/v1/platform/licenses/key | licensing.view. Active key ID and SPKI, or 503 when unavailable |
| GET /api/v1/platform/licenses/{tenant} | licensing.view. Scoped directory, policy, revision and event history |
| POST /api/v1/platform/licenses/{tenant} | licensing.configure. Supply expected revision, action and either policy or installation UUID |
| POST /api/v1/installation/license | Installation proof with license purpose and signed digest of the JSON body. Issues or renews a compact JWS |
| GET /api/v1/gym/licenses | Cloud GymOwner with settings.view. Tenant inferred from session |
| GET /api/v1/gym/licenses/export | Same owner with branches.view. Profile and branch JSON, audited even when commercial access has expired |
| GET /health/license | Local status and timing only. No customer identifiers or token |

An administrator publishes policy, then approves the active installation generation. The installation retrieves its lease on the next eligible worker exchange. On each issuance the cloud rechecks the live tenant, branch, installation, generation, credential, subscription, trial eligibility, capacity and latest approval. The signed feature set is the intersection of plan and policy. Revoke denies future issues until explicit reapproval. Issued leases remain historical records.

CloudLicenses adds license_events and the license challenge purpose. The commercial transaction lock orders serials and the installation lock coordinates revocation. The console role appends events and security audit entries. Tenant reads use forced RLS. LocalLicenses adds license_cache scoped to the local binding. Local storage does not contain any cloud signing secrets.

The hosted sync worker reuses its CNG key and advisory lease. Polling checks cached evidence before requesting a replacement. Transport failures preserve the deadline. An authenticated rejection blocks the cache. A cloud branch push denied by commercial controls returns retry to preserve queued work. Health information, recovery and authorization checks remain separate from licensing.
