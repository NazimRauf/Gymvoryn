# Installation activation

The existing cloud registry keeps Active (1), Suspended (2) and Revoked (3). New invitations use Pending (4). Replacement moves the old identity to Replaced (5) and creates a different pending ID for the same branch. Historical rows are retained. An existing active registry row without an unexpired registered key cannot authenticate.

## Administration

All paths below use the platform session realm and its existing MFA. The root is /api/v1/platform/tenants/{tenant}/installations. List and detail require installations.view. SuperAdmin and PlatformAdministrator can read. Only SuperAdmin with installations.configure can mutate. The scope is established after validating the session. Gym roles never inherit these permissions.

| Route relative to root | Contract |
| --- | --- |
| GET root | Tenant installations with branch, status, version, timestamps, public key, application version and predecessor |
| GET /{id} | Machine plus up to 50 recent security events |
| POST root | branchId and name. Returns id, code and expires once |
| POST /{id} | action and version. Supports suspend, resume, revoke, rotate and replace. Only rotation and replacement return fresh invitations. |

Registration validates an active branch and gym under transaction locks. No MAC address, serial number or personal device inventory is collected. Stale writes conflict. Revocation invalidates a pending invitation or disables an activated installation. Rotation immediately disables the old credential and requires a fresh key. Closed branches and suspended tenants block exchange. No license is issued.

## Machine protocol

The cloud root is /api/v1/installation. POST /challenge receives tenantId, installationId, publicKey, purpose and the code secret for activation only. Identifiers select candidates. They grant no access. The cloud checks scope and issues a random 60-second challenge for one public key, purpose and installation version. POST /activate receives challenge, publicKey, appVersion and signature. The cloud locks the installation, checks the challenge and current state, consumes the challenge and invitation, registers the key, increments version and writes the audit event in one transaction. The invitation expires in ten minutes by default, configurable from one to thirty.

The registered public key is the credential, valid for 90 days. No transferable human session is issued. POST /snapshot and POST /health require the Installation scheme and a fresh purpose-specific proof in the Authorization header. The value is Installation followed by a space and Base64 of UTF-8 JSON MachineProof. The former returns the scoped snapshot. The latter returns 204 and records application version and contact time. Last contact reflects successful proof processing only. There is no background monitor. The UI must never infer continuous connectivity from that timestamp.

## Persistence

Apply CloudDbContext migration 20261229000200_Activation after Onboarding. The cumulative cloud history contains four migrations. installation_keys and installation_challenges reference tenant and installation together and use forced RLS. The restricted console role uses transaction-local scope for these records. Existing gym registry rows and the normal tenant runtime receive no grants on the credential tables. SecurityEvents records lifecycle and successful exchange outcomes. No delete grant is added. Establish a restricted retention job for spent and expired challenges before scale deployment. Back up both stores before a reviewed upgrade. Use forward recovery or restore a consistent backup. No automatic downgrade or production migration was performed.
