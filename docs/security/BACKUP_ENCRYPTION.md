# Backup encryption

The version 1 envelope encrypts bounded streaming frames with AES-256-GCM. A random 256-bit data key is wrapped with RSA-OAEP-SHA256; the envelope uses an HKDF-SHA256 derived key, a random salt, and monotonically increasing frame nonces. The final manifest is encrypted and authenticated with the data and carries format, owner, purpose, timestamps, file/plain sizes and plaintext SHA-256. Verification checks authenticated frames, final manifest, length, hash, owner and request identity.

Do not interpret a verified envelope as a database restore test. Key custody, rotation, process memory handling and large-scale filesystem behavior need operational qualification.
