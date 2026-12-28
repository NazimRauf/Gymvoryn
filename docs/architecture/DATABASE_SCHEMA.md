# PostgreSQL schema

The dedicated public schema uses quoted EF identifiers. GUIDs are uuid. Creation, modification, retries and acknowledgments use timestamp with time zone and UTC DateTimeOffset values. Entity IDs are generated offline. Status and event enums use integer values constrained by checks. Version is a positive bigint. All domain relationships restrict deletion.

| Table | Keys and checks | Purpose |
| --- | --- | --- |
| Tenants | Id PK, unique canonical Code up to 32, Status 1–3 | GymDetails is flattened into Name (150), ContactEmail (254), Currency (3), TimeZoneId (128) with Details_ prefix. Global code authority lives in cloud. |
| Branches | Id PK, TenantId FK, unique (TenantId, Id) and (TenantId, Code) | Required Name (150), Address (300), Status 1–3. Omitted code defaults to 32 uppercase hexadecimal characters from Id. |
| Installations | Id PK, unique (TenantId, Id), (TenantId, BranchId) FK to Branches | Name (100), Status 1–3. Installation registration grants no credentials. |
| Inbox and Outbox | Each has PK (TenantId, OperationId), composite installation FK and index (TenantId, State, RetryAtUtc) | Kind, EntityId, EntityVersion, SchemaVersion, OriginInstallationId, optional CloudRevision, CreatedAtUtc, Attempts, RetryAtUtc, AcknowledgedAtUtc. State 1 pending, 2 processing, 3 failed, 4 acknowledged. |
| Checkpoints | PK and FK (TenantId, InstallationId) to Installations | Nonnegative CloudRevision, UpdatedAtUtc. |
| Audit | Id PK, TenantId FK, index (TenantId, CreatedAtUtc) | ActorId, CorrelationId, Kind, EntityId, Action, Outcome and CreatedAtUtc. Tenant-scoped only. No arbitrary message text. |
| local_binding | Local only. Boolean singleton PK constrained to true, unique tenant_id and unique pair (tenant_id, installation_id) | Tenants.Id must reference tenant_id and Installations must reference the bound pair. |
| __CloudHistory or __LocalHistory | MigrationId PK | EF migration identifier and product version, separate per database. |

Cloud Phase 5A adds [onboarding columns, grants and database functions](TENANT_ONBOARDING.md). Tenants gains preferences, founding_owner, owner_active, operation_id and default_branch. Branches gains phone. Local storage remains unchanged.

The registry statuses are active, suspended and closed for tenants and branches. Installations use revoked for the terminal value. Code checks require uppercase ASCII alphanumeric endpoints and permit internal hyphens. Tenant and branch code normalization occurs in Domain. Email syntax and time zone resolution are application checks. Audit, Inbox and Outbox use a deferred reference trigger for Kind 1 tenant, 2 branch or 3 installation. Composite foreign keys prevent cross-tenant links even when UUIDs are known. Validate actor and correlation provenance before adding audit entries. The Phase 3 [identity tables](AUTHENTICATION.md) supplement this Phase 2 business schema.

Policy SQL, local binding, additional checks and triggers are migration-owned. EF model snapshots alone do not recreate them. Use migrations rather than EnsureCreated.
