# Backup storage security

`LocalStore` accepts fully qualified local paths only, rejects traversal and network roots, checks path ancestry for reparse points, constrains managed artifact names, checks drive availability and free-space thresholds, stages artifacts before publication, and uses an exclusive file lease for catalog/job operations. Removable storage requires a removable drive. The implementation does not enforce Windows ACL policy, make local storage ransomware-proof, or protect a connected disk from compromise. Network and off-site providers are not configured.

Retention operates only on catalogued, verified artifacts and preserves minimum/recovery points. Catalog tampering resistance, immutable storage and filesystem crash qualification remain open.
