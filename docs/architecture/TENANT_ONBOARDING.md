# Cloud tenant onboarding

The Cloud API owns customer registration. Local API has no onboarding routes. Existing gym and platform bearer realms, MFA, session checks, authentication throttles and no-store responses still apply.

## HTTP contract

All platform paths below are relative to /api/v1/platform. Read permission is tenants.view. The platform target is a registry identifier after platform authorization. Gym callers have no target identifier in their route and cannot choose a different membership.

| Method and path | Permission | Request and result |
| --- | --- | --- |
| GET /tenants | tenants.view | Optional search, status and page. Returns total and items, newest first, 15 per page starting at 1. Search matches a substring of name or code. |
| GET /tenants/statistics | tenants.view | total, active, suspended, pending, branches and five most recent registrations |
| POST /tenants | tenants.create and SuperAdmin | operationId, code, gym, branch, ownerLogin, ownerName. Returns tenantId, branchId and invitation containing userId and token. |
| GET /tenants/{id} | tenants.view | gym including version, defaultBranch, ownerActive and serialized settings, plus up to 50 recent tenant events from the platform scope |
| POST /tenants/{id}/profile | tenants.update | version and gym. Returns id. |
| POST /tenants/{id}/status | tenants.configure | version and action. Returns id. |

Gym GET /api/v1/gym requires settings.view. POST /api/v1/gym/profile requires settings.configure and GymOwner. The same profile contract applies. Gym history only includes that identity scope. A stale profile update or duplicate code returns 409. Invalid values return 400, denied operations 401 or 403 and missing targets 404 where appropriate. Unavailable database errors expose no SQL details.

The gym object contains name, email, currency, zone, optional defaultBranch and preferences. Preferences include contactPerson, phone, address, city, country, language (en or ur), dateFormat (dd/MM/yyyy, MM/dd/yyyy or yyyy-MM-dd), logo (monogram, mountain or strength), optional legalName and receiptFooter. The built-in marks avoid file uploads. The primary branch becomes the initial default. Profile edits can select another active branch owned by this gym. The selector falls back to an authorized active branch when the preference is unavailable. The preference fields prepare future receipt and localization work.

Status 1 is active, 2 suspended and 3 closed. Directory filter 0 means all. Filter 4 means active with an inactive founding owner. Pending is a subset of active. Legacy records have unknown owner state. The account activation trigger updates owner state and advances tenant version. Suspension blocks gym identity checks. Only suspended gyms can reactivate. Closure is permanent and retains data.

## Transaction and trust

IdentityService rechecks the session and role inside the existing IdentityStore transaction. It validates Tenant, GymDetails, GymPreferences and Branch, creates the owner via existing enrollment primitives, inserts the registry, branch and inactive account and appends SecurityEvents. No invitation is returned before commit. A globally unique operation UUID and canonical tenant code prevent duplicate writes. Repeating a committed request returns conflict without replaying the secret. After an ambiguous connection failure, search the directory before recovery. See [owner provisioning](../security/OWNER_PROVISIONING.md).

gym_console has registry access across tenants. It has scoped column grants for branches and an INSERT policy restricted to the inactive founding owner matching the new registry reference. It cannot read tenant account secrets. The separate gym_platform adapter remains available for its existing administrative workflow. gym_cloud can change allowed profile columns under tenant RLS. The API enforces human permissions. Database credentials and trusted application SQL remain inside the security boundary. PostgreSQL custom settings are not authentication proofs. No platform access to attendance, biometrics or financial data is introduced.

## Migration

The cloud-only SQL migration 20261229000100_Onboarding adds preferences JSONB, operation_id, founding_owner, owner_active, default_branch, branch phone, grants, policies, an owner trigger and an invoker-rights branch count function. Composite owner and branch references are deferred until commit. Existing records allow null metadata. The count function uses transaction-local scope per registered gym and restores it. This scales linearly with gym count and needs measurement before large deployments.

Use the approved [migration procedure](../development/DATABASE_MIGRATIONS.md) with an isolated database and migration login. Generate an upgrade script with the matching EF 10 tool.

```powershell
dotnet ef migrations script 20261228150220_IdentityCloud 20261229000100_Onboarding -c CloudDbContext --project Gymvoryn.Infrastructure
```

Review and back up first. Expect three cloud history entries, two local entries and twelve forced RLS tables per database. Registry extensions are raw SQL and require manual review with future EF migrations. Automatic downgrade is intentionally unsupported. Recover from a verified consistent backup or a reviewed forward fix. No local schema or installation provisioning changes. No sync messages are fabricated because platform registration has no originating installation.
