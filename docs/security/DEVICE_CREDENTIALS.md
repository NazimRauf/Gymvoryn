# Local device credentials

The existing internal DeviceExchange.Rotate function requires a valid local service binding and enabled registered device. A data protection purpose separates installation scope, generation and device. Each append records protected bytes, generation, revision and time. Current reads use the latest revision. Secret rows do not participate in upload or configuration replication. The development Windows pump uses a DPAPI-protected key ring. Integration tests use ephemeral keys.

No browser secret submission, password defaults or cloud recovery. A password field would be unsafe until local operator authorization and a trusted worker delivery path are available. Do not put credentials in fixture configuration, URLs or command arguments. A lost key or generation change requires trusted local reprovisioning.

Production gates include dedicated OS and database accounts, protected persistent key ACLs, approved replacement authority and actor audit, revocation and retention policy, key rotation, restart and restoration tests. Append history is not tamper-proof against a database administrator. The installation role is still shared.

Phase 10C uses a random 32-byte synthetic credential in the existing local store. The [fixture inbox](ADMS_SECURITY.md) checks the latest revision inside the same scoped transaction as ingestion. Rotation invalidates earlier approvals. The ordinary browser has no credential endpoint. Production provisioning and operator replacement remain blocked.

Phase 10D. No controller secret belongs to a plan or event. Existing trusted local protected rotation remains internal and is exercised in the member/offline test. Operator replacement and dedicated Windows worker qualification remain outstanding. No physical controller needs a secret for these tests.

## Phase 10E

Development Windows administrator console only. Configure persistent simulator worker and installation binding. Run Gymvoryn.Devices.Worker --replace-hikvision-secret <device-guid> interactively with hidden input. Never pass the secret as an argument. Verify tenant, registration and worker identity before rotating. Local protected store and SID audit stay outside synchronization. Interactive qualification, production service identity, operator delegation and browser rotation remain pending.

## Dahua planning

No Dahua credential is required for registration, fixture processing, access previews or inventory. Do not use the Hikvision secret replacement path for Dahua. Keep secrets, biometric material and member histories out of aggregate monitoring. A production secret lifecycle requires a qualified isolated worker and a documented authentication contract.
