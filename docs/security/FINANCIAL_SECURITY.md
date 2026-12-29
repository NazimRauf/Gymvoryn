# Financial controls

All finance routes require a gym principal with finance.view and an authorized branch. Cloud writes use the active tenant, commercial entitlement and finance feature policy. The existing expired-read policy governs read access. No platform role receives these routes by default. Branch filtering in the service complements forced database tenant RLS. The application remains responsible for verifying each allocation. Restrict direct database credentials to the runtime service.

Owners administer finance. Receptionists can view and submit collections. Accountants can review, verify, reconcile and export. Trainer and manager have no default finance permission. Custom delegation must follow existing role rules. Additional actions use finance.create, collect, verify, discount, approve, refund, reverse, statement, export and reconcile under the finance namespace.

GymFinance:CashPosting defaults off. When enabled, a collector also holding approval permission can post cash immediately. Otherwise require a separate verifier. Noncash methods always require independent verification. Only record actual manually confirmed transactions. Corrections require a reason and refund or reversal permission held by someone other than the original collector. There is no separate queued refund-request approval screen.

Do not enter card numbers, security codes, banking credentials or personal details in references, reasons or descriptions. References permit limited alphanumeric text, hyphen and underscore with fewer than twelve digits. This filter cannot identify every possible secret. Protect exports, printouts, logs, local replicas and backups. No payment gateway is connected. Changes to default grants require affected offline authorizations to be renewed before use.
