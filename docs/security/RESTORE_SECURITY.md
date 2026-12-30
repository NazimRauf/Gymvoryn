# Restore security

Restore authorization checks actor, owner, backup and isolated target twice. A target must be empty and isolated; existing systems require a verified safety point. Data is imported once, then verified. Cutover is hard-disabled. The current HTTP surface does not execute restore.

Never import an untrusted SQL/archive directly into production. PostgreSQL utility restore can execute database objects; use trusted provenance, bounded utility paths and hashes, restricted non-superuser roles, isolated staging and explicit review. The JSONL branch inspector does not extract paths or run SQL. It rejects invalid owner scopes, unsupported format, duplicate identities, malformed required fields, excessive records/lines/nesting and unresolved member, membership, finance, device or mapping references. No raw biometric templates, member media, passwords or installation private keys are included in the branch export.
