# Local device credentials

The existing internal DeviceExchange.Rotate function requires a valid local service binding and enabled registered device. A data protection purpose separates installation scope, generation and device. Each append records protected bytes, generation, revision and time. Current reads use the latest revision. Secret rows do not participate in upload or configuration replication. The development Windows pump uses a DPAPI-protected key ring. Integration tests use ephemeral keys.

No browser secret submission, password defaults or cloud recovery. A password field would be unsafe until local operator authorization and a trusted worker delivery path are available. Do not put credentials in fixture configuration, URLs or command arguments. A lost key or generation change requires trusted local reprovisioning.

Production gates include dedicated OS and database accounts, protected persistent key ACLs, approved replacement authority and actor audit, revocation and retention policy, key rotation, restart and restoration tests. Append history is not tamper-proof against a database administrator. The installation role is still shared.

Phase 10C uses a random 32-byte synthetic credential in the existing local store. The [fixture inbox](ADMS_SECURITY.md) checks the latest revision inside the same scoped transaction as ingestion. Rotation invalidates earlier approvals. The ordinary browser has no credential endpoint. Production provisioning and operator replacement remain blocked.

Phase 10D. No controller secret belongs to a plan or event. Existing trusted local protected rotation remains internal and is exercised in the member/offline test. Operator replacement and dedicated Windows worker qualification remain outstanding. No physical controller needs a secret for these tests.
