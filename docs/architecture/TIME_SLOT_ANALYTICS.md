# Time-slot analytics

The universal access architecture has logical schedules, but the Phase 12 report currently has no slot-attribution service or slot analytics endpoint. It therefore does not report hourly/weekday heatmaps, assigned or eligible members, unique visitors by slot, utilization, overnight sessions or peak periods.

Before implementation, define deterministic attribution for overlapping member slots (one observation/visit must not be counted twice overall), overnight business dates, and distinction among assigned members, eligible members, unique visitors, confirmed visits and current occupancy. Do not infer occupancy from daily visits.
