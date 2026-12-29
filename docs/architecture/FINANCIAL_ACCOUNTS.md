# Financial accounts

The cloud and local BranchFinance migrations extend public.member_finance. Branch events have a null member and a constrained entry action. Member entries retain member ownership. Both share tenant context, forced RLS, append-only protection, balanced journals and operation IDs. The branch version is unique per tenant and branch. Keep backups before migration. Down refuses to destroy history.

Balances are debit less credit for assets. Opening entries establish balances explicitly. Receivables, advances and invoiced amounts retain the Phase 9A posting rules. Other income credits Income/category against the receiving asset. Transfers debit the destination and credit the source within one branch and currency. No banking operation is performed. Cross-branch transfers need a separate clearing and authorization design.

GET /api/v1/gym/finance/operations accepts branch, currency, page (25 rows), section, from, to, category, search and export. POST accepts BranchCommand with operation UUID, branch, expected branch version, currency, action and action-specific fields. Retain operation and identical payload for transport retries. Reload on version conflict. The gym route checks branch, entitlement and permission per action. Platform billing is separate.
