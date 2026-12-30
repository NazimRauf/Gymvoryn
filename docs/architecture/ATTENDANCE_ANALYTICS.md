# Attendance analytics

The branch report includes `in` observations whose status is neither Denied nor Reentry and whose operation was not targeted by a correction. Unique visitors are distinct mapped member IDs among those observations. These facts come from authorized branch rows and do not establish a confirmed physical visit.

The report also aggregates eligible observations by local hour and ISO weekday, using the configured tenant timezone for the hour. It reports unique member count within each hour/day bucket and a deterministic peak hour (earliest hour wins a tie). These are still observations, not visits or occupancy. It does not report exit observations, unknown identities, denied-reason counts, duplicate scans, manual/device splits, synthetic provenance filters, visit confirmation, or recovery gaps. A scan is not automatically counted as a separate visit.
