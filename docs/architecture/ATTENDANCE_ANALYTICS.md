# Attendance analytics

The branch report includes `in` observations whose status is neither Denied nor Reentry and whose operation was not targeted by a correction. Unique visitors are distinct mapped member IDs among those observations. These facts come from authorized branch rows and do not establish a confirmed physical visit.

The report also aggregates eligible observations by local hour and ISO weekday, using the configured tenant timezone for hour and weekday. It reports unique member count within each hour/day bucket and a deterministic peak hour (earliest hour wins a tie). The weekday/hour cells are included in the authorized JSON response, accessible 7×24 table and XLSX heatmap sheet. These are still observations, not visits or occupancy. It does not report exit observations, unknown identities, denied-reason counts, manual/device splits, synthetic provenance filters, visit confirmation, or recovery gaps. A scan is not automatically counted as a separate visit.

Logical slot attribution is documented separately in `TIME_SLOT_ANALYTICS.md`; package-level and incomplete policy histories are explicitly unavailable.
# Attendance time heatmap

The branch report derives local-hour, ISO-weekday and weekday-by-hour cells from eligible entry observations using the tenant timezone. The heatmap table has one row per weekday and one column per hour; absent cells are displayed as zero. It reports recorded observations, not confirmed physical visits or occupancy. The aggregation regression body ran via a direct .NET harness; VSTest execution remains unavailable in the current sandbox.
