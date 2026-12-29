# Membership replication

The existing installation members exchange carries a separate term position, optional pending command and at most 16 ordered membership events per response. Use Sync:MembersEnabled only with a bound installation, both members and memberships features and authorized staff. Installation proof, current commercial policy, active account, branch assignment, stamp and granted permissions are checked at the cloud.

The cloud owns package publication, approvals, terms and decisions. A transaction-scoped tenant advisory lock serializes revision allocation through commit. Starting at zero reconstructs the branch from immutable events. Local import validates scope, signed grant and sequence, waits for referenced members and advances the term position in the same transaction as insertion. No platform credentials, media or payments are included.

One durable pending membership request per installation is held in the existing member_devices replica state. The request is an intent and has no local access effect before approval. Assignment requires create. Renewal, freeze and resume require update. Current signed manager grants allow assignment but lack update. Owner changes arrive through the cloud feed. Receptionist grants do not include membership access.

Keep pending intent through timeouts. Replaying the same operation and actor with the original digest returns the recorded outcome. A stale request stays marked for review. A verified manager can explicitly accept authoritative history for that operation through the internal service. Retry a revised agreement only as a new command. No automatic overwrite. Human offline routes and an operator conflict UI remain disabled. See the release register before enabling this for a site.
