# Offline identity

Local.API uses LocalDbContext, the gym_local database login and the protected local_binding singleton. There is no platform route, local self-registration, enrollment, or remote replication of identity tables. The production local login path fails closed because no IInstallationVerifier is registered.

## Restricted foundation

An isolated provisioning agent must establish authorized staff membership and verify installation credentials before invoking OfflineProvisioning with a separate gym_local_setup connection. This internal adapter is neither registered in Local.API nor exposed as an HTTP endpoint. It accepts only Trainer or Receptionist, a separate locally chosen password and an expiry no later than the proof expiry or 24 hours after provisioning. Never reuse or transfer the cloud password, password hash, TOTP secret, recovery codes or session records. The database limits the cache duration. Local role grants are computed from the locally stored role and reduced to the assigned installation branch.

The verifier contract supplies installation ID, tenant, branch, credential version and UTC expiry. Every login and session validation checks the current proof against the active local registration, branch, ownership, version, grant, account and tenant. Installation.RotateCredential advances the version and invalidates previous proofs. Revocation is terminal. A future credential issuer must rotate credentials and record actor, installation, action, outcome and correlation in an authorized transaction. No signing, issuance or verifier implementation is present.

Offline sessions last at most 15 minutes, with one hour total renewal and the cache deadline as a hard cap. A password alone is insufficient without a verified installation. The tests inject a verifier only into the isolated test host. There is no production bypass.

## Reconnection requirements

Before refreshing authorization, authenticate the installation and recheck cloud account status, tenant, branch, role, credential version and revocations. Disable stale memberships, advance stamps and reject stale permissions before refreshing the approved subset. Reconcile security events using idempotent operations. Never extend a local lease from local activity alone. Clock rollback detection, credential distribution, remote revocation, trusted time, reconciliation and secure provisioning transport remain pending. An isolated machine cannot learn a new remote revocation instantly.
