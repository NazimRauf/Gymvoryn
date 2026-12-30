# Backup architecture

`Gymvoryn.Backup` contains owner-scoped backup contracts, policy validation, job transitions, a local encrypted store, and controlled PostgreSQL utility wrappers. The current HTTP integration is a cloud branch export worker. It does not expose platform disaster-recovery dumps to gym operators.

## Coverage

The branch export includes selected rows from members, member events, membership events, member finance, device activity, access journal, access settings, and synthetic scan/result observations. It excludes member files/media, credentials, installation private keys, device secrets, biometric templates, and unrelated workspace files. Cloud/local synchronization journals and platform configuration are not in this branch export. The `LogicalDump` source names a limited platform table set but is not wired to the worker/API and has not run against PostgreSQL.

`branch-jsonl-v1` is a bounded JSONL stream. Its authenticated envelope is verified before an owner-scoped archive can be inspected. Each row is checked for exact tenant and branch, category, identity, duplicate primary identity, size/depth, and supported references. Export uses one database statement after ownership, branch, license, server and migration checks. This is still an application-level export, not a general tenant-safe `pg_dump`.

## Lifecycle and storage

Jobs and policy are in a local JSON catalog with a single-process file lease. The worker polls configured branches, limits concurrency, and catches up a due scheduled run after restart. An interrupted `publishing` job is accepted only if its final artifact re-verifies. Artifacts stage as `.partial`, are authenticated before publication, and move into place without replacing an existing identifier. Local and removable storage are implemented; network and off-site destinations are unavailable. Root paths reject traversal and reparse points.

Retention verifies every candidate before pruning, preserves configured minimum and daily/weekly/monthly representatives, and never prunes protected or restore-tested jobs. This catalog is not a transactional database job queue, and power-loss/antivirus/filesystem behavior has not been qualified.

Planning defaults (1h local RPO, 24h off-site RPO, 4h RTO) are editable targets only. There is no off-site implementation, WAL archiving, incremental backup, or measured recovery objective.
