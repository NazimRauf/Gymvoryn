# Phase 10F continuation report

Phase 10E historical baseline: 274 tests, including 234 backend, 39 PostgreSQL, 25 Gym Web, and 15 SuperAdmin tests. These counts are not fresh verification.

Environment recovery was completed before this continuation. `global.json` selects .NET 10.0.405. SDK checkpoint `7f382be853825f576446a44a15465785571cfaf7`; initial Dahua adapter and three focused tests checkpoint `be354cae0bc8429e9e4516ced4abfea2aeeb1c95`.

The initial focused run passed 3 tests. Device Core and full Release solution builds each completed with zero warnings and errors. The adapter leaves capabilities empty and rejects physical operations. Dahua NetSDK reports SDK unavailable.

Registration persists Dahua `HTTP`. The compatibility fix maps that existing value internally to the adapter's `HttpCgi` classification. This does not establish a verified HTTP/CGI contract or enable network operations. NetSDK remains separate.

Manufacturer research remains incomplete. The 74-entry catalog includes 17 Dahua candidates. A dated model-by-model evidence review is in [DAHUA_HTTP_CGI_RESEARCH.md](devices/DAHUA_HTTP_CGI_RESEARCH.md). Official pages establish selected product and hardware facts, but do not establish HTTP/CGI endpoints or message contracts. Exact ASA1222E/ASA1222EL equivalence is unverified. NetSDK availability, version, license, and redistribution remain unverified. No physical device testing has occurred.

## Catalog evidence checkpoint

The catalog now has descriptive manufacturer evidence fields for documented hardware, Ethernet, USB attendance import/export, related variants, and evidence limitations. Catalog counts remain 36 ZKTeco, 21 Hikvision, and 17 Dahua, 74 total. Exact ASA1222E and related ASA1222EL applicability remains unverified. Dahua HTTP/CGI, event retrieval, remote door operations, and NetSDK model support remain unverified and unavailable.

The new classification test initially expected 25 Hikvision entries. Comparing the current catalog with the committed baseline showed the approved count is 21. The expectation was corrected. Focused command `dotnet test Gymvoryn.Tests -c Release --no-restore --filter "FullyQualifiedName~UniversalTests|FullyQualifiedName~DahuaTests" -v:q` passed 10/10, zero skipped. The isolated classification test passed 1/1. Device Core and full solution Release builds both succeeded with zero warnings and zero errors. These are focused results, not a full regression run.

Next Phase 10F work is the secure transport foundation and generic synthetic Dahua processing, followed by attendance/controller integration, PostgreSQL recovery, portal integration, and full regression verification. NetSDK portal package access, terms, and native qualification remain blocked. Physical interoperability and safety qualification have not occurred. Phase 10F is incomplete.

## Synthetic processing checkpoint

Added a distinct generic face-access terminal synthetic profile and `SyntheticDahuaFeed` for attendance, face-terminal, and multi-door controller categories. Synthetic identity and firmware are explicit. The feed validates events, retains bounded history, reports overflow, and commits journal pages as simulated before advancing the journal offset. Failed commits leave the offset unchanged. Existing `DeviceSimulator` continues to cover authentication failure, timeout, reachability loss, and reconnection. No production Dahua operation was enabled.

The Hikvision session was reviewed. Its ISAPI-specific implementation applies response bounds, ordinary certificate validation, timeout/cancellation, redirect rejection, and disposal. It is not generalized or reused for Dahua. A vendor-neutral authorized destination transport remains unimplemented, and Dahua network requests remain disabled.

Focused Dahua, universal simulator, and Hikvision transport test filter passed 15/15 with no skips. This is an overlapping focused filter, not the full suite. Release builds and local checkpoint for this synthetic milestone remain to be run. PostgreSQL durability, outbox, synchronization, portal integration, vendor protocol, native SDK, physical interoperability, and safety qualification remain outstanding.
