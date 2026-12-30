# Phase 10C • local Push boundary

No ZKTeco wire adapter is enabled. The existing AttendancePushPort continues to return unsupported. See [protocol evidence](ZKTECO_PUSH_PROTOCOL.md). SyntheticReceiver is a versioned ASP.NET Core route in Devices.ZK.Push. It requires explicit development mapping. Neither API nor the installed worker maps it. TestServer exercises the HTTP pipeline without opening a socket or testing TLS negotiation.

## Trust and persistence

Register expected inventory under the authorized branch, installation and device allocation. TA Push metadata requires the expected serial, firmware, private endpoint and terminal family. Tenant fee locking serializes writes. Previously used serials on another registration are conservatively reserved within the tenant. A serial is never used to locate a tenant. The inbox is constructed from a single trusted exchange and local vault. Registration, branch, installation key, generation, lease, enabled state, credential purpose, firmware and configuration revision are checked before use.

A matching hello creates a pending local contact. The trusted test controller approves or rejects that exact snapshot. Editing the configuration or rotating its protected credential requires a new handshake. Health history is local. Last successful contact, batch and command acknowledgment are independent. Staleness uses a supplied threshold. Synthetic status never implies a physical connection.

A transaction covers all rows and contact history. Each scan has a stable device-scoped push-prefixed ID. Same ID with different contents rejects the batch. Different IDs at the same second remain distinct. Never infer identity from timestamps when firmware lacks IDs. Original wall time, verification, direction, mapped identity and unknown status use the existing simulated attendance path. Existing pending scan rows form the outbox. Local receipt needs no cloud call or browser. Reconnect sends pages of 20 via the signed exchange and retains unacknowledged operations. Simulation does not post business attendance, evaluate debt or issue access commands.

Only existing Health and Information probes are eligible. Poll records delivery, read-only probes can repeat, and ack atomically records a completed result and contact. The last delivered command must match. Cancellation prevents subsequent completion. Expiry is checked at poll and ack. No physical commands, write retries, vendor user operations or biometric export. No separately timed acknowledgment-to-completion transition.

See [security constraints](../security/ADMS_SECURITY.md) and [test guide](ADMS_SIMULATOR_GUIDE.md).
