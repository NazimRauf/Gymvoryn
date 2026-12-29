# Member accounts

The Cloud API resolves tenant and allowed branches from the signed-in gym principal. The local host exposes no human member route. The account lifecycle is independent of contracts and payments. Registration starts pending, active or inactive. Suspension and archival preserve the record. Archive is terminal. Minor registration requires guardian evidence. Without a birth date, staff must explicitly confirm adulthood.

Apply CloudMembers and LocalMembers with their respective migration identities before enabling exchange. Both create members (tenant, stable UUID, branch, number, registration date, profile JSON, normalized phone, account status and version), member_events (operation receipt and revision history), member_files (immutable content and digest), member_slots (reserved IDs) and member_devices (per-installation state). Tenant-scoped keys and forced row security protect the tables. Application queries additionally restrict branches. Search includes substring matching which can require a scan.

## Cloud HTTP contract

Under /api/v1/gym/members use GET with page (one-based, 20 rows), search, branch, registered (ISO date), status (1 pending through 5 archived) and optional export=true. GET /summary returns branch aggregates and recent registrations. GET /{id} includes authorized detail, history and file references.

POST accepts operation and member UUIDs, branch, expected version and action. Create uses expected zero, registered, status and profile. Edit replaces validated profile fields. Status requires a reason. Erasure-review records a request for an archived account. Use reviewed only after a human checks duplicate warnings. Reuse identical operation data for retries. A conflict requires reloading and checking the latest version. POST /{id}/files accepts id, category and base64 data. GET /{id}/files/{fileId} verifies the stored digest before returning content.

Commercial writes require the members feature in the current plan and licensing policy. Capacity counts archived accounts and unspent reservations. A downgrade blocks excess creation without deleting records. Existing permission policies govern read, create, update, archive and page export. No gym member payments or entry controls are implemented.
