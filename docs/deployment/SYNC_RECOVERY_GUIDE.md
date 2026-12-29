# Operator recovery

1. Back up both databases separately. Apply CloudSync to CloudDbContext and LocalSync to LocalDbContext with the existing migration procedure and separate migration identities. Start Cloud API first.
2. Complete Phase 5B activation. Run Local API as the Windows user holding the bound key. Configure ConnectionStrings__LocalDatabase for gym_local, Activation__CloudOrigin as an HTTPS origin, Sync__Enabled=true and optionally Sync__IntervalSeconds (30–3600, default 60). Requests time out after 15 seconds.
3. Confirm the initial two-record snapshot and completed acknowledgment before enabling local edits. The browser can close. Local API must remain running.
4. If contact stops, check process, network, certificate trust, binding, key access, registration and tenant status. Fix the cause and allow automatic retry. Manual run, retry and bootstrap requests reach the worker on its next successful poll. A command queued while disconnected cannot wake the PC.
5. For an expired cursor allow automatic bootstrap. An interrupted import rolls back. Preserve the database and all unacknowledged work. Review conflicts as gym owner. A rejected operation needs investigation before retry.
6. For changed credential generations use the authorized Phase 5B procedure. Never edit binding rows or copy private keys. If recovery fails, stop the worker, preserve the queue and escalate. Do not drop tables or downgrade migrations with outstanding operations.

A recent heartbeat is evidence of contact only. Check completion and pending counts separately. No full disaster recovery or automatic license renewal is provided.
