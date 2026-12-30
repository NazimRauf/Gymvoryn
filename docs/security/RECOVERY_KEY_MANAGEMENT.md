# Recovery key management

The key ring keeps versioned wrapped data keys and uses separate worker/recovery RSA public-key wrappings. Current API configuration resolves the active private key from the current user's Windows certificate store and checks the configured certificate SHA-256 pin. Private keys are not serialized in backup archives.

The recovery wrapper must be held separately by an authorized custodian, protected with MFA and tested through a documented custody ceremony. The active worker path currently needs a usable local wrapper; independent recovery-custodian access and rotation/recovery after complete PC loss are not qualified. Never place recovery material in application logs, browser storage or alongside an archive in plaintext. Losing all private wrappers makes affected encrypted backups unrecoverable.
