# Standalone terminal evidence • 2026-12-29

[ZKAccess 3.5 manual v3.1.1](https://zkteco.eu/sites/default/files/content/downloads/zkaccess3.5-security-system-user-manual-v3.1.1_0.pdf#page=24) distinguishes Standalone SDK machines from Pull controllers. Gymvoryn uses Pull here for scheduled terminal reads. It does not infer wire compatibility.

[F18](https://zkteco.com/en/FSeries/F18) lists optional standalone firmware alongside standard AC Push and optional TA Push. [F21](https://zkteco.com/en/FSeries/F21) and [F22](https://zkteco.com/en/FSeries/F22) also list Standalone SDK. None establishes a specific build, port, callback contract, enrollment method or user mutation semantics. Defer Push firmware and ADMS to separate approval. TCP/IP, card and biometric features alone cannot establish SDK access.

See [setup](ZKTECO_SDK_SETUP.md) and [matrix](DEVICE_COMPATIBILITY_MATRIX.md).

## Managed boundary

StandalonePort has no native implementation. Its status is always unavailable. Assess classifies diagnostic inputs only. PullSettings checks an externally authorized device, exact private IPv4 endpoint, zone, documented model listing, firmware presence and timing bounds. It does not supply authorization or open sockets. No default port. The catalog has 74 entries and 23 source links as of 2026-12-30. No exact evidence was found for K60, K70, uFace 302, MB10, MB20 or MB200. The [FAQ](https://www.zkteco.com/en/faq.html) references VL variants separately.

PullSession uses a separate port per session, single in-flight poll, four concurrent operations, cooperative cancellation and bounded backoff for offline and timeout responses. A busy session rejects overlapping polls. No persistent scheduler or native watchdog. The managed buffer signals overflow for historical replay. Measurements require actual inputs. No clock writes. An adapter must establish stable source identity and cursor semantics before trusting offsets.

## Synthetic development workflow

The existing Windows development pump can set AppendOnly on an individual Devices Fixtures entry for a stable synthetic history of up to 10,000 entries. Supply immutable ordered records with unique IDs, append only, never truncate or reorder. A poll reads up to 100. The local exchange verifies installation and device, rejects physical batches and stale positions, saves original events and a health row containing the next offset in one transaction. Default fixtures still replay from zero. Only scan and supported result payloads are eligible for upstream transmission. A delayed acknowledgment replays existing identities. No door decisions, log clearing or biometric payloads.

Gym Web shows up to 25 recent unresolved simulation events for authorized branch operators. Select a record, verify the account by member search and confirm mapping. Existing unique constraints reject collisions. A new map is audited through the existing activity path. Historical scans retain their original classification. Reassignment, overriding conflicts and changing old attendance are unavailable.
