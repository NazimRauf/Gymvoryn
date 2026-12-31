# Report export formats

The authorized branch report endpoint supports aggregate CSV and a genuine `.xlsx` workbook (`format=xlsx`). Both require existing report-view and report-export permissions, stay branch scoped, and record the export audit event.

The XLSX exporter uses ClosedXML 0.105.1; cached package metadata declares the MIT license. The workbook contains Summary, Daily activity, Attendance heatmap and Time-slot usage sheets, plus account movement and payment-method sheets when those facts exist. Dates are typed dates, amounts are decimal numeric cells, headings are frozen, and tabular sheets use filters. Exported data is aggregate-only. Strings, including ones beginning with `=`, are written as text. A direct harness reopened the workbook and checked worksheets, types, representative values and formula safety. The updated heatmap and time-slot sheets were directly exercised; this does not verify database endpoint authorization.

The Attendance heatmap worksheet contains all 168 ISO-weekday/local-hour cells and their observation and unique-member counts. Time-slot usage includes an explicit available/unavailable reason plus aggregated slot counts; package-based or incomplete policy histories are not partially exported.

CSV remains the daily aggregate export. Its file content, formula-injection behavior and large-export limits still lack dedicated verification. PDF export remains unavailable because no reviewed, supported, commercially compatible implementation is available in the verified package cache. NuGet advisory status for ClosedXML remains unverified because the environment cannot connect to `api.nuget.org:443`.
