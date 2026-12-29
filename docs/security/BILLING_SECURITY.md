# Billing controls

Cloud endpoints use existing authenticated realms, MFA and permission policies. billing.view reads the platform catalog and statements. billing.configure permits plan publication and agreement and payment commands. Verification, rejection and financial corrections additionally require billing.approve. The same authorized administrator may record and verify. Independent dual control is a remaining policy decision. No financial export endpoint exists.

GymOwner with settings.view reads only its authenticated tenant statement. Actor UUIDs are redacted on that route. Treat references and customer information as confidential and never enter account credentials, card data or gateway tokens. Keep audit and backup access restricted.

The migration gives gym_console read and insert rights to the catalog and ledger. Its cross-tenant reporting path is privileged. Inserts check the transaction tenant. gym_cloud receives only scoped SELECT on the forced-RLS ledger. Neither application role can update or delete posted entries. Session variables rely on trusted API code. Keep direct SQL, migration identities and database ownership separate. The platform console login is not a tenant runtime credential.

Do not bypass failed payment verification or resolve discrepancies by editing SQL. Reconcile the external receipt, reference, invoice and posted entries first. Retain evidence separately. The application records manual assertions and cannot validate a bank transfer independently.
