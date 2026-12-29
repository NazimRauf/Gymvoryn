# Synchronization protocol v1

Gymvoryn.Sync runs in the existing APIs. Local API hosts the optional Windows worker. Cloud API authenticates a new signed request for each POST to `/api/v1/installation/sync`. The JSON action selects one of five operations.

| Action | Input | Response |
| --- | --- | --- |
| bootstrap | No cursor | One snapshot with profile and assigned branch, head and cursor |
| push | One operation | accepted, duplicate with prior outcome, conflict or rejected |
| pull | Protected cursor | Up to 16 visible changes, more flag and next cursor, or bootstrap-required |
| ack | Durable cursor, queue counts, safe issue, optional review and command receipt | acknowledged or complete, latest head and pending command |
| status | No payload data | Current tenant head |

A branch update carries operation UUID, installation origin, entity UUID, kind, action, schema 1, base cloud entity version, local version, UTC time, optional predecessor UUID, name and address. A server change carries revision, operation UUID, nullable branch (null denotes the profile), entity version, UTC time and typed JSON payload. The response binding identifies tenant, installation, branch and credential generation. Transport failures are retryable locally. Do not interpret a successful HTTP exchange as an accepted edit.

## Ordering and recovery

CloudSync publishes tenant and branch updates through database triggers. Updating a single head row per tenant serializes revision allocation until transaction end, including writers for different branches. Rollback undoes both head and feed. A later revision cannot commit ahead of an uncommitted earlier allocation. This trades write throughput for deterministic cursors. Neither a sequence maximum nor a timestamp is a checkpoint.

Bootstrap locks the active branch and tenant while reading the head and both authorized rows. Initial creation is covered by this snapshot. Pull filters to that scope and reads one extra row to detect another page. It can advance over hidden branches. Data Protection seals the revision and binding for seven days. Share and protect the cloud key ring across replicas. Lost or expired cursors require a new snapshot.

LocalSync queues supported post-bootstrap branch edits in the business transaction. Imports suppress the trigger within their transaction. The receiving inbox, local projection and checkpoint commit together. Pending edits retain competing cloud values. A push transaction records the fingerprint, outcome, applied update, feed and audit. Resending an accepted operation after a crash recovers its result. Altered reuse is rejected. Only confirmed acceptance completes the local row.

A tick sends up to two due edits and imports one page before reporting. The worker uses an unpooled PostgreSQL advisory lease and fresh credentials per exchange. Backoff uses jitter up to 900 seconds for failed uploads. See [recovery](../deployment/SYNC_RECOVERY_GUIDE.md).
