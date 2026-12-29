# Reconciliation and recovery

Use finance.period to lock a business day or month and finance.reopen for controlled reopening. Check both before posting. Preserve rejected late operations and investigate before reopening. Never change the original transaction date to evade a lock.

With finance.reconcile review missing assignment and renewal invoices against the member statement, original price, joining fee and discount. Exclude cancelled terms. Verify external evidence before confirming each proposed obligation. Recovery bills the original period once using its identifier. It creates no historical payment. After a timeout reload and check that period before retrying.

Cloud posting remains authoritative. The existing opt-in branch finance replica accepts immutable branch events without a member dependency, using the installation feed and durable checkpoints. Local writes remain denied. Do not replay a disconnected allocation as a new collection. Preserve the pending operation and supporting records for authorized review. Automated quarantine, reserved balances and production outage recovery are release blockers.
