# Phase 10F continuation report

Phase 10E historical baseline: 274 tests, including 234 backend, 39 PostgreSQL, 25 Gym Web, and 15 SuperAdmin tests. These counts are not fresh verification.

Environment recovery was completed before this continuation. `global.json` selects .NET 10.0.405. SDK checkpoint `7f382be853825f576446a44a15465785571cfaf7`; initial Dahua adapter and three focused tests checkpoint `be354cae0bc8429e9e4516ced4abfea2aeeb1c95`.

The initial focused run passed 3 tests. Device Core and full Release solution builds each completed with zero warnings and errors. The adapter leaves capabilities empty and rejects physical operations. Dahua NetSDK reports SDK unavailable.

Registration persists Dahua `HTTP`. The compatibility fix maps that existing value internally to the adapter's `HttpCgi` classification. This does not establish a verified HTTP/CGI contract or enable network operations. NetSDK remains separate.

Manufacturer research remains incomplete. The 74-entry catalog includes 17 Dahua candidates. A dated model-by-model evidence review is in [DAHUA_HTTP_CGI_RESEARCH.md](devices/DAHUA_HTTP_CGI_RESEARCH.md). Official pages establish selected product and hardware facts, but do not establish HTTP/CGI endpoints or message contracts. Exact ASA1222E/ASA1222EL equivalence is unverified. NetSDK availability, version, license, and redistribution remain unverified. No physical device testing has occurred.

Remaining Phase 10F work includes compatibility verification, model evidence, documented secure transport contracts, synthetic event processing, attendance/controller integration, PostgreSQL recovery tests, portal integration, and full regression verification. Phase 10F is incomplete.
