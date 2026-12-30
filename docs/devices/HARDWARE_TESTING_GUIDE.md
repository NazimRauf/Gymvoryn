# Hardware qualification

For 10B require separate approval, exact ZKTeco SKU and revision, firmware, authorized isolated test terminal, private endpoint allowlist, protected credentials, official Standalone SDK with matching process architecture, provenance, license and API guide. Use synthetic IDs and read-only retrieval first. Check repeat reads, local times, disconnects, reboot, missing records and resource cleanup against independent evidence. Record the tested combination only. Keep all physical safety circuits independent. Simulator health, recorded browser inventory and manufacturer documentation count as separate evidence. None substitutes for a dated physical test report.

Phase 10B, 2026-12-29. Review [Standalone firmware evidence](ZKTECO_PULL_INTEGRATION.md) and [package acceptance criteria](ZKTECO_SDK_SETUP.md). Commercial use and redistribution remain unconfirmed. Do not ship binaries. Check each exact SKU, architecture and firmware independently.

## Phase 10C gate

Follow [expected registration](ADMS_DEVICE_SETUP.md). On separately approved hardware compare initialization, option negotiation, clock and zone, attendance types, record IDs and retry semantics with authorized documentation. Verify server trust, device authentication, firmware mode and rejected devices. Exercise simultaneous clients, restart during commit, lost acknowledgments, duplicate and delayed uploads, command expiry, cancellation and local-to-cloud replay. Use synthetic identities and read-only commands. Record exact hardware, firmware, protocol and test evidence per row. No door, biometric, destructive or firmware operations.

## Controller qualification gate

Require exact manufacturer SKU, hardware revision, firmware, reader and module topology, documented host protocol, verified SDK and license, matching Windows architecture, dedicated service identity, private isolated endpoint and protected credentials. Begin with an approved bench panel disconnected from physical locks. Independently compare inventory, event IDs, clock and time zone, reader direction, reconnect and reboot behavior, communication loss, replay and failure states. Record results per tested combination. Permission write and physical safety qualification require separate scopes. Follow [physical boundaries](../security/PHYSICAL_ACCESS_SAFETY.md).

## Phase 10E

For Hikvision record model suffix, region, firmware, topology, supported APIs and consent. Require isolated approved addresses, least privilege test identity, trusted certificate chain, time zone and synthetic users. Verify identity mismatch, clock drift, stream loss, replay, power failure and offline sync against device logs. Separately qualify native packages and independent life safety. No actuation or biometric export.
