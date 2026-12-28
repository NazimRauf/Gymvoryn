# PostgreSQL security boundary

## Role contract

Use dedicated databases and distinct login credentials. A trusted DBA provisions the following roles outside the application. Do not grant runtime schema ownership, object ownership, inherited memberships, SET ROLE access, replication, superuser, database creation, role creation or BYPASSRLS. Restrict CONNECT to the relevant database. Revoke default public schema creation and prevent untrusted schema objects in search_path. Use a clean database without custom default grants. Keep database administration out of both API processes.

| Role | Access |
| --- | --- |
| gym_migrator | Owns migration objects in the isolated target database. DDL only during controlled changes. Keep credentials separate between environments. |
| gym_cloud | Tenant-scoped cloud reads, profile column updates, branch inserts and controlled detail/status/version updates, audit inserts, queue and checkpoint operations. |
| gym_local | Local equivalent plus read-only singleton binding access. |
| gym_console | Platform identities and [cloud onboarding](TENANT_ONBOARDING.md). Registry reads and controlled writes, founding owner insertion, scoped branch column grants and invoker-rights counting. No gym account reads. |
| gym_platform | Explicit cloud registry path. Reads and inserts registry rows, limited status and detail updates. Never used as a tenant role. |
| gym_local_setup | Local provisioning path for the binding and registry. Never available to normal local operations. |

The runtime has no DELETE, TRUNCATE or registry write grant. Audit history is read and insert only. Use independent monitored backups for tamper resistance against privileged operators. Do not log tokens, credentials, raw rejected inputs, personal details, biometric records or keys. Event identifiers can still be sensitive and require access controls and retention limits.

## Tenant scope

All seven business tables have ENABLE and FORCE ROW LEVEL SECURITY in the migration. Tenant policies apply USING and WITH CHECK to the tenant owner column. Tenants uses Id. Missing and reset settings compare as SQL null. Local predicates also require the protected binding. Only the separate registry roles have broader policies on their two registry tables. A local singleton and foreign keys restrict even registry inserts.

TenantGuard requires a nonempty ID from a trusted ITenantContext. Phase 3 registers a scoped adapter after verified session lookup. Never populate it directly from client fields. See [authentication](AUTHENTICATION.md) for the five additional RLS tables, platform boundary and local restrictions. ExecuteAsync checks the runtime identity, rejects unsafe role attributes and memberships, begins a transaction and uses parameterized set_config with the transaction-local flag. Local operations also verify the binding. EF applies filters and validates changed ownership. Scoped transactions must not share a DbContext across tenants. Keep Npgsql pool resets enabled.

## Limits

A PostgreSQL custom setting is writable by the connected role. RLS guards missing predicates and wrong-row operations within the chosen scope. A compromised cloud runtime, arbitrary SQL execution or stolen database credentials could select a different scope. Do not expose raw SQL or arbitrary session settings. Avoid bulk APIs that bypass domain checks. Restrict database network access and isolate provisioning. Consider stronger independent per-tenant database identities if hostile runtime code is in scope. Unique constraints may disclose existence through errors. Map failures to safe application errors at the host boundary. Database owners and machine administrators can alter enforcement.

The APIs check the expected runtime username in configuration. Non-loopback connections require VerifyFull and trusted server certificates. Never bypass certificate validation. Liveness is process-only. Readiness checks the role and protected tables and, locally, existence of a binding. A successful probe does not prove a valid credential, tenant authorization or correct policy behavior. The development TLS trust limitation from Phase 0 remains independent.

Live policy testing is required before deploying or calling this boundary verified. Production installation activation, remote revocation delivery, least-privilege deployment review, encryption at rest, secret rotation and audit retention remain pending.
