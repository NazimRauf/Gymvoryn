# Disaster recovery

1. Restrict the affected installation and preserve available logs and original storage.
2. Confirm the tenant/branch owner and an authenticated, verified backup. Keep the existing recovery point unchanged.
3. Obtain the separately held recovery credential and arrange an isolated, empty, compatible staging target with sufficient space.
4. Restore only through an authorized isolated workflow. Validate data, ledger, synchronization identifiers, membership versions, and current permission revisions against authoritative state.
5. Require a separate authorized cutover after operational review. Current software has no cutover endpoint, so this runbook is a design boundary, not an executable recovery procedure.

The configured 1-hour local RPO, 24-hour off-site RPO, and 4-hour RTO are planning values. No duration has been measured and no zero-loss, off-site, immutable, or recovery-time guarantee is made.
