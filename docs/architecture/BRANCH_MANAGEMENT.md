# Branch management

Cloud routes use one of two prefixes. Platform requests address /api/v1/platform/tenants/{tenant}. Gym requests use /api/v1/gym and the authenticated session supplies the tenant.

| Relative route | Platform | Gym |
| --- | --- | --- |
| GET /branches | tenants.view | branches.view |
| POST /branches | tenants.configure | branches.create |
| POST /branches/{site} | tenants.configure | branches.update |
| POST /branches/{site}/status | tenants.configure | branches.configure |

Gym writes additionally require GymOwner. Gym owners manage all branches in their gym. Other gym readers receive only active assigned branches from the verified principal. Branches are returned in code order and filtered locally by name, code and status. The existing single-branch operational endpoint remains protected.

Create and edit accept version and a branch object with code, name, address and optional phone. Use zero on create. Site IDs are generated on the server. The code is canonical and unique per tenant, and immutable on edit. The API returns the affected id. Status actions accept version and action (suspend, activate or close). Suspended branches can reactivate or close. Closed records cannot reopen. No cascade deletion occurs.

The authenticated transaction binds PostgreSQL scope before reading branch rows. Explicit tenant predicates also protect updates. Creation locks the active parent FOR SHARE and loads only that ID under the established identity transaction. This particular EF query skips the ordinary business filter because the identity store uses a separate context. It checks both parent ID and status. The tenant-aware default branch FK prevents foreign references. Tenant and branch writes require the expected version, increment it and use UTC-compatible PostgreSQL timestamps. SecurityEvents record the actor, subject and correlation in the same transaction.

The console cannot select all branch columns. It can access the directory fields only in the selected transaction scope. The full database role boundary still depends on a trusted service choosing that scope. No operating hours, calendar processing, installation credentials or replication are implemented.
