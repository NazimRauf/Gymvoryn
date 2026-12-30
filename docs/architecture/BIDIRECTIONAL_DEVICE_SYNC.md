# Bidirectional device synchronization — release requirement

This is a mandatory future commercial-release behavior, preserved as Phase 12 scope. It is not implemented by reporting work and no device writes are enabled here.

After an authorized member change, the product is expected to reconcile supported identity fields (member ID/name, RFID identifier, protected PIN configuration, membership validity, weekly schedules, and branch/door permissions) to registered, authorized, qualified devices. Renewal, expiry, freeze, suspension, payment eligibility, schedule and revocation changes must become idempotent desired-state updates. Offline devices need a durable queue, safe retry after reconnection, and trustworthy readback before a change can be called verified.

Fingerprint and face enrollment must remain on-device where supported. Biometric templates are not assumed compatible across brands and must not be synchronized raw to cloud storage. No undocumented commands, protocols or endpoints may be used. Physical writes remain disabled until exact vendor contracts, licensing, hardware and safety qualification are complete.
