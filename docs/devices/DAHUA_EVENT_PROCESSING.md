# Synthetic Dahua-category event processing

`SyntheticDahuaFeed` provides generic Gymvoryn software fixtures for attendance terminals, face access terminals, and four-door controller scenarios. Its identities and firmware marker are explicitly synthetic. It emits `Scan` values and does not implement Dahua callbacks, HTTP/CGI messages, or NetSDK behavior.

The feed validates event identifiers, user identifier length, unspecified wall-clock values, enum values, and door range. It has a bounded retained history and one-slot coalescing wake channel. Buffer overflow is surfaced and requires catch-up. Notifications are hints only. Consumers must use journal-backed catch-up to recover the retained history.

`CatchUp` obtains the current journal offset, writes pages of at most 100 observations with `simulated: true`, and advances only after each `IPullJournal.Commit` completes. A failed or interrupted commit leaves the journal position unchanged. Database durability, tenant/branch isolation, duplicate handling across process restarts, and outbox delivery are not established by this in-memory fixture. Those require the next persistence milestone.

The existing `DeviceSimulator` remains the connection lifecycle fixture for authentication rejection, delays/timeouts, reachability loss, interruption, and reconnect by issuing another connect action. The separate `DahuaPort` remains production fail-closed with no capabilities and rejected operations.
