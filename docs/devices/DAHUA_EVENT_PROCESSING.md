# Synthetic Dahua-category event processing

`SyntheticDahuaFeed` provides generic Gymvoryn software fixtures for attendance terminals, face access terminals, and four-door controller scenarios. Its identities and firmware marker are explicitly synthetic. It emits `Scan` values and does not implement Dahua callbacks, HTTP/CGI messages, or NetSDK behavior.

The feed validates event identifiers, user identifier length, unspecified wall-clock values, enum values, and door range. It has a bounded retained history and a shared wake signal. Buffer overflow is surfaced and requires catch-up. Notifications are hints only. Consumers must use journal-backed catch-up to recover the retained history.

`CatchUp` obtains the current journal offset, writes pages of at most 100 observations with `simulated: true`, and advances only after each `IPullJournal.Commit` completes. A failed or interrupted commit leaves the journal position unchanged. Database durability, tenant/branch isolation, duplicate handling across process restarts, and outbox delivery are not established by this in-memory fixture. Those require the next persistence milestone.

The existing `DeviceSimulator` remains the connection lifecycle fixture for authentication rejection, delays/timeouts, reachability loss, interruption, and reconnect by issuing another connect action. The separate `DahuaPort` remains production fail-closed with no capabilities and rejected operations.

## Replay and access observations

Each subscriber starts at offset zero with its own cursor, reads at most 100 scans per page and waits on a shared change notification. A new subscription can replay retained history. Identical event IDs with matching content are ignored within a feed. Conflicting content fails. RejectedCount survives catch-up and reports capacity losses. Catch-up cannot reconstruct rejected scans or free retained capacity. A position outside retained history fails. Equal-length replacement histories and missing upstream sequences cannot be detected from offsets alone.

Use a dedicated registered device per feed. The shared PostgreSQL offset belongs to the installation and device. The preserved MemberOfflineRoundtrip fixture currently reuses the Hikvision registration after its offset reaches one. A fresh one-row Dahua feed would see no remaining rows. Correct that fixture with a distinct Dahua registration and verify pending counts, replay, receipt and restart against PostgreSQL before claiming coverage.

Bound SyntheticPanel histories reject foreign controllers, conflicting replay, excessive page sizes and offsets beyond history. Pass explicit PanelEvent observations to DeviceExchange.CaptureSynthetic for shared mapping and normalization. No automatic scan-to-entry conversion exists. Review unmapped, unsupported, reader and time classifications. Only mapped, valid entry signals on attendance-enabled doors are candidates.
