# Restore and synchronization reconciliation

`Reconciliation.Compare` compares restored and authoritative journal identities/fingerprints. Accepted events are identified, authoritative-only operations are pulled, restored-only operations are held, and conflicting payloads are rejected. It does not send a restored outbox to a live server. Device recovery compares desired permission and attendance/access offsets and flags review, including revocation.

`CheckLedger` checks branch ownership, operation uniqueness, balanced journals, refund/reversal references, cash-session pairing, and expected account balances. These are software-level checks; no database restore test has exercised them.

No production restore cutover or automatic synchronization replay exists. Until authoritative reconciliation is implemented and qualified, recovered installations must remain restricted, stale offline leases must not be reused, pending finance must not be reposted, and permission revisions/revocations need review.
