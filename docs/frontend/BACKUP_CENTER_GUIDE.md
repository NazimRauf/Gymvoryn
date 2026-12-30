# Backup Center guide

The cloud branch Backup and Recovery Center reads actual branch backup catalog state. It shows configured/unconfigured storage, job history, latest completed export, integrity check time, due schedule, storage bytes, policy controls and explicit restore-planning results. Owners can request export, verification and non-destructive planning subject to backend permissions. A local session is told to select a cloud branch; SuperAdmin sees only aggregate branch reports.

The screen labels integrity verification separately from restore testing and says no live cutover is available. Off-site storage and actual restore results are not presented as successful. Recovery keys are guidance only and are never rendered. If backend configuration or authorization is unavailable, the page reports unavailable state rather than a success count.
