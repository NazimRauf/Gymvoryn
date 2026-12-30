# Reporting guide

Operators with `reports.view` can open the branch business report and choose an inclusive custom business-date range of up to 366 days. The API applies the authorized branch and each data section's existing permission. Finance data appears only with `finance.reports`; aggregate CSV export additionally requires `reports.export`.

The dashboard displays software-observed entries, not proven physical attendance. Financial values are journal-derived management summaries and are not statutory statements. Receivable aging uses actual invoice due dates and verified ledger allocations; aging is shown unavailable if its bounded source-history cap is exceeded. No PDF/XLSX, saved report, automated delivery, multi-branch comparison, or current cloud-versus-stale-local reporting mode is available. Report failures and missing sections should be treated as unavailable data rather than zero results.
