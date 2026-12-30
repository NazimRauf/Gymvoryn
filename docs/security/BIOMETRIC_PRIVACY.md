# Biometric privacy

The internal device secret store uses ASP.NET Data Protection with tenant, branch, installation generation and device-specific purposes. The development Windows host protects key material using current-user DPAPI. Replacement appends a protected version with UTC rotation metadata. Only the newest value is opened. A changed generation or lost profile requires authorized reprovisioning. No cloud credential API exists. Keep actual device credentials out of fixtures. Operator-facing credential replacement and production service-account qualification are still pending.

Prefer on-device matching. Prohibit raw templates, face recognition, credential logging and biometric export. Keep simulator data outside production. Before live capture require documented purpose, consent or authorized basis, retention and erasure rules, branch-scoped access, audit controls and review of unresolved identifiers. No automatic member creation or access from historical events. No emergency egress dependency.

## Phase 10G enrollment boundary

Only a mapping ID, factor flags, revision, request metadata and random synthetic card reference are accepted. Do not enter PINs, card numbers, photos or templates into identifiers or labels. The PIN option is a requested method only. Synthetic registration does not provision a real credential. SuperAdmin receives aggregate counts only. Existing local Windows administrator and DPAPI controls for development Hikvision replacement remain in place. Generalized operator rotation and production service account qualification remain outstanding.
