# Controlled identity provisioning

## Database prerequisites

Follow [database setup](DATABASE_SETUP.md). Before applying the new cloud migration have a trusted DBA provision a dedicated gym_console LOGIN with no memberships, ownership, superuser, role creation, database creation, replication or BYPASSRLS privileges. Grant only CONNECT to the cloud database. The identity migration grants schema usage and scoped identity privileges. Phase 5A adds [reviewed registry and scoped branch grants](../architecture/TENANT_ONBOARDING.md) via migration. Do not grant additional access manually. Keep gym_platform for the separate registry process. The local database does not require gym_console.

Provide ConnectionStrings__CloudDatabase for gym_cloud, ConnectionStrings__PlatformIdentity for gym_console and ConnectionStrings__LocalDatabase for gym_local in the relevant host only. Use a secure configuration provider. Never supply platform secrets to Local.API. Configure the Data Protection key ring securely before enrolling users. Apply migrations only to approved isolated targets. Do not dual-use the runtime credentials for migrations.

For an existing Phase 2 development database generate upgrade scripts with the matching dotnet-ef 10.0.16 tool. Supply GYM_CLOUD_MIGRATION or GYM_LOCAL_MIGRATION separately for the migration operator.

```powershell
dotnet ef migrations script 20261228144043_InitialCloud 20261228150220_IdentityCloud -c CloudDbContext --project Gymvoryn.Infrastructure -o "$env:TEMP\identity-cloud.sql"
dotnet ef migrations script 20261228144044_InitialLocal 20261228150222_IdentityLocal -c LocalDbContext --project Gymvoryn.Infrastructure -o "$env:TEMP\identity-local.sql"
```

Review SQL, backups and database ownership before using the approved [migration procedure](DATABASE_MIGRATIONS.md). Verify two history entries per target after Phase 3, and three cloud entries after Phase 5A. Both targets retain twelve forced RLS tables. Never downgrade a populated identity database without a reviewed recovery plan.

## First account

1. On an authorized secure terminal, disable session transcripts, screen sharing and recording. Use an operator environment with only the required configuration. Run the cloud project with the dedicated command below. It exits before the HTTP host starts. Redirected input or output is refused.
2. Enter platform for the first SuperAdmin or the existing active tenant GUID for its first GymOwner. Enter a unique login and display name when prompted. No default username or password exists.
3. An advisory transaction lock serializes the empty-scope check. The command prints a user ID and a random 30-minute invitation once. Transfer them through an approved private channel after verifying the recipient. Clear terminal scrollback and remove operator secrets. Never put invitation material in shell arguments, logs, tickets or URLs.
4. An expired first invitation can be reissued only for the same sole, still-unactivated root login. The command cannot take over an active account. Loss of all authenticators and recovery codes for an active root requires an independently controlled recovery procedure outside this tool.

```powershell
dotnet run --project Gymvoryn.Cloud.API -c Release --no-launch-profile -- provision-first
```

## Activate and delegate

Use a trusted HTTPS client without body logging. Choose /api/v1/platform for platform staff or /api/v1 for gym users. Send tenantId as null for platform and the tenant GUID for gym.

- POST /auth/enroll with tenantId, userId and token in JSON. Register the returned Base32 key in the user's authenticator and avoid caching or logging it.
- POST /auth/activate with invitation containing the same fields, a new password and the current six-character code. Securely store all eight returned recovery codes offline. The invitation is consumed.
- Use a new authenticator time step to POST /auth/login with tenantId, loginName, password and code. Use the returned short-lived bearer in memory.
- POST /users with loginName, name, role and optional customId. Securely hand off the invitation. Assign branches explicitly through the authorized branch operation. No root creation through HTTP.
- For reset verify the operator and recipient independently, then POST /users/{id}/reset and repeat activation. All previous sessions and factors are invalidated.

Offline provisioning is intentionally disabled pending an approved installation credential verifier and distribution process.
