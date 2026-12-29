# Key rotation

1. Generate a dedicated P-256 signing identity under approved cloud key custody. Keep its private key non-exportable and grant access only to the cloud process. Record the public SPKI and SHA-256 key ID separately.
2. Verify the public fingerprint through an authenticated independent deployment channel. Add the new public SPKI alongside the existing pins on each PC before enabling new issuance. Do not automatically trust a key delivered with a token.
3. Select the new signing ID in the cloud service configuration. Verify the public metadata endpoint and a fresh lease on an isolated installation. Retain old verification pins through the last accepted deadline.
4. Remove retired pins through controlled configuration. For a compromise revoke approvals, remove compromised pins as quickly as possible and require online verification. Disconnected installations remain a risk.

Changing a machine key is a separate Phase 5B procedure. Reapprove its new credential generation. Never copy old CNG keys to a replacement PC. Signing key change control remains an operator responsibility outside the browser.
