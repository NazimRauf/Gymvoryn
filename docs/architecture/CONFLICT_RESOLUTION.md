# Branch conflict review

A cloud row version is the compare-and-swap base. The feed revision orders changes across the tenant. The local entity version orders queued edits. These numbers are not interchangeable.

A stale update stops automatic delivery for that branch. Pull preserves local work and records the competing version. The authenticated gym owner can inspect the proposed local and cloud values. The command includes the review fingerprint. The installation checks the operation chain and competing version before applying the decision.

* Choose cloud to retain the reviewed server values and supersede the pending edits.
* Choose local to queue a new operation against the reviewed cloud version. A further cloud edit can conflict again.

Keep superseded rows for investigation. Never clear an inbox or force a base version forward to unblock a rejection. Refresh the review after any intervening changes. There is no automatic time-based merge or destructive delete resolution.
