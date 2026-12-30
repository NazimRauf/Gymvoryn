# Financial reporting

The branch report derives its financial values from the existing balanced append-only journal. It keeps cash received, refunds, net collections, invoice charges, other income and operating expenses separate. Internal asset transfers and opening-balance events do not contribute to period income or aggregate cash movement. Decimal values are not converted through floating point.

The current management operating result is an invoice-basis proxy: invoice charges plus `Income/` credit movements less `Expense/` debit movements. It is not statutory accounting and has not been reviewed by an accountant. Collections do not equal invoice charges; advance receipts and invoice allocations are separate in the underlying ledger. The current report does not yet show receivable aging, advance balances, account balances, payment-method breakdown, cash register reconciliation or opening/closing balances.

Only a bounded branch, currency and date range is queried by the report endpoint. Tenant isolation, forced RLS, report SQL and export authorization still require execution in an approved isolated PostgreSQL environment. The focused unit tests for financial journal aggregation have been added but must be rerun successfully before marking them verified.
