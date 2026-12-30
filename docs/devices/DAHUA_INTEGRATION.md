# Dahua integration status

The production `DahuaPort` remains fail-closed. Persisted registration protocol `HTTP` maps internally to `HttpCgi`, whose state is documentation-pending. `NetSDK` remains a distinct unavailable state. The port advertises no physical capabilities and rejects operations.

Generic fixture scenarios are available through the shared simulator and `SyntheticDahuaFeed` for an attendance terminal, face access terminal, and multi-door controller. Their model and firmware identifiers are explicitly synthetic. They are not Dahua protocol fixtures and do not establish physical connection, attendance retrieval, subscriptions, permission deployment, or door operations.

The existing Hikvision `IsapiSession` demonstrates response-size limits, normal TLS certificate validation, redirect rejection, timeout/cancellation handling, and disposal for its documented read-only contract. It is not a vendor-neutral client and is not reused for Dahua. Shared controls are described below. Dahua requests remain disabled pending official endpoint and authentication contracts.

## Phase 10F software update

ASC1 through ASC4 registrations now use the shared access directory, plan validation, eligibility preview and DeviceExchange policy checks. The [controller guide](DAHUA_CONTROLLER_GUIDE.md) covers fixture limits. ASA and ASI remain outside this panel path. The 17 candidates retain their original evidence metadata. The authorized installation inventory counts ASC registrations and saved logical doors. It supplies no evidence of connectivity.

DeviceNetwork now provides a common private host check, scoped HTTPS origin validation, restricted handler settings and bounded response reads. Only the Hikvision harness uses those HTTPS primitives. No Dahua request builder, authentication handler, production session or worker exists.
