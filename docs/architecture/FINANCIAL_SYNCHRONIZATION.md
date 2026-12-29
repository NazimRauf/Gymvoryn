# Financial authority and recovery

Only the cloud posts payments, refunds, reversals and allocations. Disconnected human financial operations are disabled. Do not take cash through an offline screen. Do not delete existing queues or databases when a machine reconnects.

A permitted installation can queue a membership assignment intent in the established member outbox. Cloud acceptance atomically appends membership and invoice records. The operation UUID, actor, request digest and period constraint deduplicate retries. This is the only local-origin billing operation. There is no standalone offline payment upload or reservation protocol.

The append-only cloud ledger is also the financial feed. Posting uses a tenant transaction advisory lock before revision assignment so later committed revisions cannot overtake earlier ones. The installation members exchange requires an authenticated installation, current staff approval, membership feed and finance feature in signed lease, commercial agreement and policy. The gym owner must explicitly opt the installation into financeReplica on the existing enrollment endpoint. Leave it off otherwise.

The worker pulls at most eight events per exchange. It checks tenant, branch, revision and journal balance and waits for member and period dependencies. The replica row is the inbox receipt. Reimport must match the existing revision and event. New rows and FeePosition commit with replica state. Start at zero for an empty replica. Preserve pending member and membership commands. Investigate divergence before moving any checkpoint. No overwrite or last-write-wins repair is supported.

Pending online payments with stale allocations remain pending. An independent authorized reconciler can verify actual funds into an advance with an explicit reason, then allocate against current dues. This is an online correction path. Disconnected payment conflict recovery remains blocked.
