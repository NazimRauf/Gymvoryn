# Dahua integration status

The production `DahuaPort` remains fail-closed. Persisted registration protocol `HTTP` maps internally to `HttpCgi`, whose state is documentation-pending. `NetSDK` remains a distinct unavailable state. The port advertises no physical capabilities and rejects operations.

Generic fixture scenarios are available through the shared simulator and `SyntheticDahuaFeed` for an attendance terminal, face access terminal, and multi-door controller. Their model and firmware identifiers are explicitly synthetic. They are not Dahua protocol fixtures and do not establish physical connection, attendance retrieval, subscriptions, permission deployment, or door operations.

The existing Hikvision `IsapiSession` demonstrates response-size limits, normal TLS certificate validation, redirect rejection, timeout/cancellation handling, and disposal for its documented read-only contract. It is not a vendor-neutral client and is not reused for Dahua. A shared restricted transport remains future work once a generic authorized-destination policy is specified and tested. Dahua requests remain disabled pending official endpoint and authentication contracts.
