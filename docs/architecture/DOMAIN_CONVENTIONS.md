# Gymvoryn domain conventions

## Ownership and lifecycle

Tenant is the organization root. It stores immutable GymDetails snapshots to avoid a second gym identity. Details include a trimmed name of up to 150 characters, one contact email parsed by MailAddress, a three-letter ASCII currency code normalized to uppercase, and a resolvable IANA zone or UTC. Defaults are PKR and Asia/Karachi. Currency format validation does not establish that a code is issued or supported for settlement. The runtime needs time zone data. Contact validation does not verify mailbox control.

The immutable tenant code accepts 1 through 32 ASCII letters, digits and internal hyphens. Trim and uppercase before comparing. The authoritative registry must atomically reject duplicate canonical codes. A provisional offline code can collide, so reconcile it before activation at the authoritative store. Never change the entity GUID to resolve a code collision.

Tenant.OpenBranch binds a named branch and address to one tenant. Branch.RegisterInstallation binds a named installation to that branch and tenant. Ownership has no public setter. Parent references supply effective status in memory. Future persistence must reconstruct the correct parent graph and enforce composite ownership keys. An installation describes a registration only and confers no access or license.

| Entity | Initial | Allowed changes |
| --- | --- | --- |
| Tenant | Active | Suspend, reactivate from suspended, close from active or suspended |
| Branch | Active | Same transitions while tenant is active |
| Installation | Active | Suspend or reactivate under operational parents, revoke from active or suspended even under inactive parents |

Closure and revocation are terminal. Suspension preserves each child's own state. Operational checks include all ancestors. Inactive tenants cannot edit details or open branches. No automatic cascade writes, generic soft delete or domain event queue. Introduce events only for concrete consumers with transactional delivery requirements.

## Writes and synchronization protocol for future adapters

- BaseEntity generates a GUID locally and records UTC creation. Version starts at 1. MarkUpdated increments the local version and records UTC modification. A failed transition leaves state unchanged. TimeProvider.System is available to application services. Timestamps can drift or repeat.
- Before mutation require ownership and compare the caller's expected version against the loaded version. At commit compare tenant, entity ID and original version atomically. A zero-row update is a conflict after authorization checks. In-memory comparison alone cannot prevent races.
- Generate one nonempty operation GUID per logical write and retain it across retries. Bind it to the validated tenant and originating installation or actor. Persist a unique tenant and operation pair, request fingerprint and outcome in the same transaction as the change. Replay identical requests and reject reuse with different content or scope.
- Track the last accepted server revision separately from local Version. The authoritative server assigns monotonic tenant revisions on commit. Compare the supplied base revision with the current server revision. Queue divergent writes for explicit resolution. Never pick a winner from wall-clock time alone.
- Use versioned tombstones for deletable replicated data, retaining tenant, entity ID, operation and revision until relevant replicas acknowledge or rebootstrap. Use reversal or correction entries for financial, attendance and audit history. Do not blanket-delete or soft-delete those records.
- Future audit writes should include validated tenant, actor or installation, operation, entity, action, UTC time and version change. Commit them with the business write through a unit of work. Exclude raw personal details and credentials. Retention, access control, durable audit and synchronization are pending.
