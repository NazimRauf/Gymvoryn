# Gymvoryn installation activation guide

## Before setup

Use separate approved cloud and local databases. Back up existing stores. Review the cloud and local SQL using the existing [migration guide](../development/DATABASE_MIGRATIONS.md). No automated database creation or destructive reset is part of activation.

```powershell
dotnet ef migrations script 20261229000100_Onboarding 20261229000200_Activation -c CloudDbContext --project Gymvoryn.Infrastructure
dotnet ef migrations script 20261228150222_IdentityLocal 20261229000201_LocalActivation -c LocalDbContext --project Gymvoryn.Infrastructure
```

The cloud migration grants the existing restricted console role access to the scoped installation registry and two forced RLS tables. The local migration grants narrowly scoped branch insertion and key metadata updates to gym_local_setup. Only the migration operator should apply these changes. Verify 4 cloud and 3 local history entries. The regular cloud and local runtime identities remain separate.

## Configure

- Cloud.API uses existing platform identity and cloud settings. Activation__Minutes defaults to 10 and is clamped to 1–30.
- Local.API on Windows must run under the dedicated user profile that will own the private key. Use HTTPS on loopback with an appropriately trusted certificate. Keep ConnectionStrings__LocalDatabase on gym_local. Configure ConnectionStrings__LocalSetup for gym_local_setup against that same local database through a protected secret source only during setup.
- Set Activation__CloudOrigin to the trusted cloud HTTPS origin. Generate Activation__OperatorCode as 32 cryptographically random bytes encoded in 64 hexadecimal characters and supply it separately through secure configuration. Never use the invitation or a human password as the operator secret. Do not provide cloud database credentials to the PC.
- Build Gymvoryn.Web with VITE_GYM_MODE=local and serve the assets with the local API on one trusted HTTPS origin. The API path is /api/v1/setup/activation. The cloud and platform frontend builds do not show the local wizard.

## Activate

1. Sign in with SuperAdmin MFA. Open Installations, find the gym and verify the active branch. Enter the PC name and confirm Create invitation.
2. Transfer the code privately to the verified operator. If the recipient is wrong, revoke the invitation immediately.
3. On the authorized computer choose Start activation. Enter the local operator code and cloud invitation. Verify installation registers the public key online. Keep the same Windows profile throughout setup.
4. Confirm the gym, branch and PC name before provisioning. If incorrect, stop and contact the administrator. The cloud credential may already have been registered.
5. Confirm and provision. Wait for Activation complete. Remove temporary setup secrets and restrict the setup endpoint. Offline sign-in is still disabled.

![Installation Center](../frontend/screenshots/platform-installations.png)

![Local activation](../frontend/screenshots/local-activation.png)

## Recovery

Retry interrupted activation on the original PC and Windows profile using the same handoff. A fresh cryptographic proof is required after consumption. If the key or handoff is lost, rotate on the same identity or authorize replacement on a fresh database. Rotation immediately invalidates the old credential. Expired pending invitations can be rotated. Suspension can be resumed. Revocation and replacement are terminal. Replaced installations retain their history and the new record identifies the predecessor. Never remove the old database automatically. Preserve it securely for separately approved recovery. Replacement does not restore business records.

If the site is suspended, resolve its status before trying again. A binding conflict requires operator review. Never change local_binding manually to force enrollment. Last successful contact records proof processing and does not guarantee current online availability.
