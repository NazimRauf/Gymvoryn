# Authorization

ASP.NET Core fallback policy requires an authenticated session. Each permission is registered as a server policy using claims created by the handler from current database grants. See the [permission matrix](../security/PERMISSION_MATRIX.md). Endpoint checks and service checks are cumulative. The handler never reads a role, identity or assignment from a frontend authorization decision.

## Admin boundaries

SuperAdmin manages subordinate platform users. PlatformAdministrator and SupportOperator have narrower control-plane capabilities. None has a default gym scope. GymOwner manages staff in its own tenant only. The platform root is created through interactive bootstrap. The [onboarding transaction](TENANT_ONBOARDING.md) allows only SuperAdmin to create the founding GymOwner of a new gym. General user administration cannot create another root, promote to root, change its own authority or edit a root. No role mutation or deletion endpoint exists for protected roles.

Each user holds one role. A custom role has a stable tenant-local ID, immutable name and an explicit permission set. Create a new role and reassign to change that set. Changes rotate the target stamp. The custom role foreign key includes scope. Delegation excludes identity management, infrastructure and platform permissions. Unknown roles grant nothing.

## Scope and branch checks

- Transaction-local PostgreSQL settings limit each lookup to the candidate tenant. Session authentication checks the digest, active membership, live tenant, session lifetime and stamp before constructing the request principal. Platform scope is separate. A supplied gym GUID alone never creates an authorized request.
- Owners have all active branches. Staff need enabled BranchGrants. The composite branch key prevents references across tenants. Removing a grant invalidates sessions. A local grant also requires the bound installation branch.
- The branch projection checks branches.view, effective membership and active branch state, then loads the record through the regular RLS-scoped context. Unknown and unassigned branch IDs are rejected. Future modules must apply a resource-level check for every branch-owned record, export and bulk query.
- Denied authenticated operations generate security events. Anonymous challenges use a correlation-only log entry. There is no privileged operator impersonation route.

An authenticated request can race a later permission change. Revalidate before future high-value writes inside the business transaction. Database credential compromise remains outside the guarantees of a mutable PostgreSQL custom setting. Do not permit arbitrary SQL. Isolate the console login and restrict network access to database servers.
