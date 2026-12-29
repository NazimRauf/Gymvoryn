# License configuration

Back up each database separately. Apply 20261230010001_CloudLicenses with CloudDbContext and 20261230010002_LocalLicenses with LocalDbContext following the existing migration guide. Use the migration role. No destructive downgrade is provided.

Cloud API uses the service account CurrentUser/My certificate store. Set Licensing__SigningKeyId to the uppercase SHA-256 digest of the approved P-256 public SPKI. The certificate must be valid with a usable private key. A missing signer returns unavailable metadata and denies issuance. Do not install any cloud signing certificate with its private key on gym hardware.

On Local API configure Licensing__PublicKeys__0 and subsequent indexed values with base64 DER public SPKI strings from a trusted administrator. Protect the configuration and persistent Data Protection key ring with OS permissions. Run under the account holding the existing Phase 5B machine identity. Set Sync__Enabled=true, Activation__CloudOrigin to the trusted HTTPS origin and configure the restricted LocalDatabase connection. Polling runs on the sync schedule. Allow for worker downtime and network retries when choosing refresh margins.

After the operator approves issuance, check the license history and local health. On interruption retain the existing protected row. Check clocks, network, key pins, account permissions, registration version and subscription before retrying. Never hand-edit timestamps or claims. If protected state cannot be recovered, preserve the data, isolate the host and use controlled online re-provisioning after review.
