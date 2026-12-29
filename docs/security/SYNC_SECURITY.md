# Sync security boundary

A new Phase 5B sync challenge binds the ECDSA proof to the body SHA-256 digest, deployment identity and generation. The service checks active registration, validity, tenant and assigned branch. Revocation and sync coordinate through an installation transaction lock. HTTPS certificate validation remains enabled. The Windows worker opens the bound non-exportable user CNG key and checks its public key. There is no browser-held machine credential.

Cloud and Local migrations retain forced RLS and scoped transactions. The registry role can publish tenant profile changes. Console access is limited to monitoring columns for authorized tenants. The runtime has no migration privileges. PostgreSQL session settings assume trusted API code and restricted database access. A compromised host is outside this guarantee.

GymOwner needs sync.view for GET /api/v1/gym/sync and sync.configure for POST /api/v1/gym/sync/{id}. Platform GET /api/v1/platform/tenants/{tenant}/sync requires installations.view and excludes conflict contents. Treat counts as stale when reports stop. Keep payloads, proofs and cursors out of logs.

Offline revocation cannot reach a disconnected PC. On reconnect each request requires fresh proof. Production offline human login remains disabled. Rotation uses Phase 5B approval and re-binding. No unattended key issuance. Protect the local account, backups and cloud Data Protection key ring.
