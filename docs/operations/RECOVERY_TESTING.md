# Recovery testing

Current passed synthetic checks cover authenticated streaming file encryption/decryption, wrong key and tamper/truncation rejection, local publication/retention behavior, restore planning, and branch JSONL scope/identity inspection. They do not execute `pg_dump` or `pg_restore` and do not establish PostgreSQL durability, RLS behavior, crash recovery, or database restore correctness.

When an approved isolated PostgreSQL 17 environment is available, create synthetic source and fresh staging databases; exercise role restrictions, forced RLS, all expected objects and records, finance invariants, journal/checkpoint identity, interruption, and older snapshots. Measure backup/restore duration and verify recovery before recording a restore-tested state. Never point these tests at production.
