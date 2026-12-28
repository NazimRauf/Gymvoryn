# Gymvoryn database architecture

Power Your Fitness Business.

## Stores

Cloud.API resolves CloudDbContext and Local.API resolves LocalDbContext. Both are scoped EF Core 10 contexts backed by Npgsql. Domain and Application remain provider independent. Shared mappings live in Infrastructure. Each database has its own connection, migration set and history. They must be physically distinct databases. The APIs never migrate on startup.

Cloud holds the authoritative tenant and installation registries. The isolated platform host may supply PlatformRegistry to Phase 1 TenantRegistration after ITenantProvisioningPolicy authorization. Only this path uses platform credentials. Branches belong to a tenant. Audit and message metadata have a tenant scope. Future subscription, platform billing and licensing records belong in the control plane. Future members, memberships, attendance and gym payments belong to the operational plane. None of these future tables exist.

A local database holds a single bound tenant, its operational branches and the registered local installation. The singleton binding must be provisioned independently of the API. The local store receives only authorized data for this tenant. Never restore a full cloud backup to local, distribute registry credentials, or provision signing keys on an installation. Activation verification and transport remain deferred.

## Unit of work

Use one dependency injection scope per trusted tenant operation. Execute reads with GymContext.ExecuteAsync. Load parents through the mapped graph. Apply domain methods, add required audit and outbox rows explicitly, and await IUnitOfWork.SaveChangesAsync inside the callback. The outer method commits after successful completion. A standalone asynchronous save opens its own transaction. Failure rolls back and the context must be discarded. Never swallow save exceptions or share contexts across requests. Synchronous saves and tenant runtime hard deletes are prohibited.

Branch writes compare original Version and increment via domain methods. Registry changes require the separate role and must compare expected Version in their update predicates. Database triggers require increasing versions and reject updates to terminal entities. A stale tracked update maps to ConcurrencyConflictException. Checkpoint revisions and message state and attempt counts are concurrency tokens. Compare the locally observed version with the last accepted cloud revision separately. UTC timestamps are for audit and scheduling.

## Delivery boundary

Use one stable operation GUID per logical operation. Enqueue the matching metadata in the same transaction as the entity change. There is no automatic event capture. Reusing a tenant and operation key in a given queue is rejected. A later transport must verify a payload fingerprint before treating an existing key as a successful replay. Inbox reference checks require the referenced entity by commit time. Stage an incoming creation with its inbox entry in the same transaction. Checkpoints track an installation's last accepted cloud revision. No revision allocator, payload store, worker, delivery guarantee, replay protocol or network sync is implemented.

See [schema](DATABASE_SCHEMA.md), [security](POSTGRESQL_SECURITY.md) and [setup](../development/DATABASE_SETUP.md).
