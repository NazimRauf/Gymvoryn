# Report security

`ReportsApi` requires the authorized branch and report permission at the backend boundary. The reports entitlement is checked by the existing identity workflow. The finance, attendance, membership and member aggregates are independently omitted unless the operator has their established section permission. CSV export requires `reports.export`, records a `reports.export` audit event and contains aggregate daily fields rather than member identifiers.

The browser date and branch controls do not grant access. Database RLS, cross-tenant/cross-branch denial, SQL execution and authenticated export-download behavior have not been qualified against PostgreSQL in this workspace. Do not add raw biometric data, protected device credentials, recovery keys, installation private keys or unnecessary member details to reports.
