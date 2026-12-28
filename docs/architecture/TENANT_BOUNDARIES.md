# Tenant boundaries

## Trusted identity

Only a host adapter that has verified user authentication or installation credentials and checked authorization may provide ITenantContext. Scope it to one request or job. A path, header, query, payload, tenant code or client-selected GUID is never proof of access. Validate any tenant selection against current membership, revocation and operational state before creating the context. Resolve IUserContext and ICurrentUser from the same trusted principal. Never derive actor identity from submitted audit fields.

AddGymvorynApplication registers a scoped TenantGuard and singleton TimeProvider. Missing context, null identity and the empty GUID all fail closed. RequireTenantId supplies the query boundary. RequireOwnership compares stored ownership. RequireForUpdate checks ownership before comparing versions. These calls require explicit use by handlers. No endpoints, middleware, background access or automatic query filters are provided here.

## Future handler sequence

1. Verify credentials, actor or installation permissions, tenant status and any branch restriction. Scope every lookup, cache key, export, sync operation and background job to the validated tenant.
2. Load by tenant and resource ID together. Prevent cross-tenant references using compound keys. Use a consistent not-found response where revealing existence would leak information.
3. Check ownership and version before mutation. Recheck current authorization and persisted version at commit. Write the audit entry and idempotency record atomically.
4. Return only authorized DTOs. Use application/problem+json for failures, including status, stable code and safe detail. Validation errors may name schema fields only. Never serialize exceptions, failed Result values, internal domain codes, submitted credentials, biometrics or raw contact data into diagnostics.

## Provisioning exception

Tenant creation is a platform operation with no existing tenant scope. AddTenantProvisioning is opt-in. A trusted host must supply ITenantProvisioningPolicy and ITenantRegistry. Deny provisioning before writing if permission is absent. The normal application registration supplies neither implementation. Registry uniqueness is tested with an in-memory test double only.

## Pending controls

Authentication, permission enforcement, scoped persistence, row isolation, transaction concurrency, audit retention, encryption and key management, offline credential expiry, revocation propagation, rate limiting and API exception mapping require future work. Revalidate stale offline permissions on reconnect. No credential trust, device SDK, license signing or deployment changes are included.
