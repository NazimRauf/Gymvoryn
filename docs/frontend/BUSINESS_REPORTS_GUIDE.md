# Business Reports guide

The Gym Web Reports page shows branch account totals, current membership states and plan counts, recorded attendance observations, and authorized financial aggregates for an inclusive date range of up to 366 days. The daily activity table has a keyboard-readable caption and headers. Its entry chart is decorative and the table carries the detailed date values.

Financial numbers are shown only when the API response includes finance data, which requires `finance.reports`. CSV export is shown only with `reports.export`; its response contains aggregate daily values. Report views and CSV requests use the signed session API. The page states that recorded entries do not verify physical entry. When the API is unavailable it shows an unavailable state, not sample counts.

The page does not yet provide cross-branch comparisons, scheduled reports, PDF output, configurable dimensions, or trend interpretation. It uses the existing regional number/currency formatter; date-only values are rendered without changing their business date across browser timezones.
