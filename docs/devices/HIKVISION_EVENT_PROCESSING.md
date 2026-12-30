# Event processing

SyntheticFeed accepts synthetic terminal and controller scans only. A bounded signal wakes the reader. Reconnect using CatchUp against the same history and durable journal. Each page contains at most 100 records. The source holds at most 10,000 scans in memory. Restart tests replay supplied history, so loss of volatile source data is outside this guarantee.

The local journal commits observations and progress together. Stable identities protect retries. Existing mapping, unknown-user handling, business eligibility and outbox processing remain authoritative. Access observations follow the separate access exchange. A grant or denial cannot prove entry. No physical records or images enter either path.

The documented event count lacks identifiers and timestamps. Never use that count as a cursor or infer attendance. Before enabling a live source verify pagination stability, device resets, timestamp offsets, minor event codes, stream framing, cancellation and overlap recovery on exact firmware.
