# Backup guide

The Backup and Recovery Center displays the configured branch storage catalog, job history, schedule policy, creation target status, and integrity verification. An authorized Gym Owner can request an encrypted branch export, configure its policy, verify a completed archive, or inspect a restore plan. The UI does not perform restore or cutover.

The service must be running and the host powered on for a local scheduled job. On restart the worker detects interrupted jobs and runs a missed due schedule. Only local/removable destinations exist. Off-site storage, network storage, external notifications and immutable retention are not configured. Configure a recovery custodian for the separate recovery key wrapping; never put a recovery secret in browser storage or logs.

Catalog entries and planning targets are not proof of an actual restore. Keep copies on separate media and off-site through an independently managed process until a qualified provider exists.
