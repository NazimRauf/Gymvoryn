# Human authentication

Cloud and local hosts use the ASP.NET Core Session authentication handler, Identity PasswordHasher, PostgreSQL sessions and scoped request adapters. No user-controlled claim is trusted. This is an opaque bearer protocol. No JWT, cookie or reusable refresh secret is issued.

## Realms and storage

Gym routes start at /api/v1. Cloud platform routes start at /api/v1/platform and require a different credential, database role and account. Cloud platform operations use ConnectionStrings__PlatformIdentity with the restricted gym_console login, never gym_platform. Platform identities have a zero scope key and no tenant. They cannot enter GymContext tenant operations. Gym identities use nonzero scopes, one account per tenant membership, unique normalized logins per scope and composite foreign keys. A person in two gyms has independent credentials. Local storage physically excludes platform roles.

Cloud and local migrations add Accounts, CustomRoles, BranchGrants, AccessSessions and SecurityEvents. Account includes status, lock state, assigned role, stamp, invite digest, password hash, protected TOTP seed, recovery digests and local expiry where applicable. Role permissions are stored as a validated array for custom roles. Composite references preserve ownership. PostgreSQL xmin protects updates to accounts, grants and sessions. Security events are append-only for runtime roles. All five tables force RLS in addition to the existing seven. The cloud console has no grants on operational data.

## Authentication sequence

1. A trusted administrator issues a short enrollment invitation. The user starts authenticator enrollment, submits a valid TOTP and new password, then saves eight one-use recovery codes. See [provisioning](../development/ADMIN_PROVISIONING.md).
2. Login accepts tenantId as a lookup selector for a gym, loginName, password and code. Platform login requires null tenantId. A candidate database lookup is transaction-local. Its scope never populates the request identity. Membership, active account, tenant, lock, password and factor checks must all pass. Local login has additional [installation requirements](OFFLINE_IDENTITY.md).
3. A successful response includes accessToken and expiresUtc. Send Authorization with Bearer and the opaque token over HTTPS. A nonsecret routing prefix selects a candidate partition. The entire value, including prefix, is checked against its stored SHA-256 digest. The secret contains 32 random bytes. Realm and account status, session stamp, expiry, live role and branch grants are checked again on requests.
4. Only after validation does RequestIdentity supply ITenantContext, IUserContext, ICurrentUser and IAuditContext. OperationId is generated per request. Missing identity cannot yield a permitted tenant. Scoped business reads continue through the original Phase 2 transaction guard.
5. Sessions last at most 15 minutes. Refresh requires a still-valid bearer, atomically revokes it and returns a replacement under the same absolute deadline of eight hours cloud or one hour local. Reuse of revoked credentials fails. An expired session requires login. Logout revokes the current session. Stamp rotation invalidates all sessions after lock, account changes, password changes, permission changes or recovery.

## Contract inventory

Paths below are relative to the realm prefix. All business routes require authentication by default. Health endpoints are public. Login, enrollment and activation accept anonymous requests with the required credentials. The latter two require valid invitation material.

| Method and path | Behavior |
| --- | --- |
| POST /auth/login | Login and issue a ticket |
| POST /auth/refresh, /auth/logout | Rotate or revoke current ticket |
| GET /auth/me, /auth/permissions, /auth/history | Current profile, effective grants and latest 50 login events |
| POST /auth/change-password | Verify current and replace with replacement, revoke sessions |
| GET /branches/{id} | Gym only, active authorized branch projection |
| POST /auth/enroll, /auth/activate | Cloud only, start and confirm authenticator setup |
| POST /auth/recovery-codes | Cloud only, require password and fresh TOTP, rotate codes and revoke sessions |
| PUT /auth/profile | Cloud only, own display name |
| GET and POST /users | Cloud only, list or invite in current scope |
| POST /users/{id}/reset | Cloud only, invalidate credentials and issue a new invitation |
| POST /users/{id}/{operation} | activate, deactivate, lock, unlock or revoke |
| PUT /users/{id}/role | Assign one allowed system or custom role |
| GET /roles | System definitions and tenant custom roles |
| POST /roles | Gym cloud only, create a custom role |
| PUT /users/{id}/branches/{branch}?enabled=true | Gym cloud only, grant or remove an active branch |

Development hosts map /openapi/v1.json behind authentication. The two src/api/identity.ts files describe client interfaces only. Hold tokens in memory, send no secrets in URLs and discard credentials on logout or 401. Never persist them in browser storage. Same-origin access is the default. See [Phase 4 client integration](../frontend/AUTH_INTEGRATION.md) for the two browser applications.
