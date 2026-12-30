# Restore architecture

Restore contracts evaluate ownership, application/schema/PostgreSQL compatibility, extensions, coverage, isolation, disk estimate and pre-restore safety points. `RestoreEngine` imports once into a new empty isolated target, verifies the result, and leaves cutover disabled. `PostgresStage` only accepts an isolated, pre-migrated target with a constrained generated database name and restricted role contract.

The current Gym Web workflow only verifies an encrypted branch export and inspects its records. There is no branch importer, restore execution endpoint, production cutover, or real PostgreSQL restore qualification. The API cannot overwrite a live database. A future restore workflow must keep the original intact, require step-up authorization, and reconcile synchronization before allowing operations.

Uploaded archives must be treated as untrusted. Envelope authentication and the JSONL inspector cap archive size, line size, nesting and record count and reject malformed, duplicate, cross-scope and unresolved records. The limited JSONL inspector does not provide a general archive extraction facility. PostgreSQL restore accepts only trusted internal streams to an isolated target; `pg_restore` can execute database objects, so provenance, constrained roles and isolation remain mandatory.
