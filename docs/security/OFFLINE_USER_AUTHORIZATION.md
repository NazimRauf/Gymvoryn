# Offline staff authorization

Production offline sign-in remains disabled. A GymOwner with the applicable user permission can POST /api/v1/gym/members/offline with installation and user UUIDs, minutes (1–480), reserve and revoke flags. Approval covers one manager or receptionist per installation. A reservation allocates one member ID. Repeated reserve requests consume additional capacity.

A successful authenticated exchange issues a purpose-separated P-256 staff grant under the trusted commercial key. Verification covers the lease ID, tenant, installation key binding and generation, branch, account ID, stamp, role, permission set and validity. The lease must still authorize members. Grant expiration is capped by the lease and eight hours. Reconnection rechecks approval and staff state. An authorization denial clears the replica grant and retains pending records.

The internal provisioning adapter verifies the grant against a verified lease and installation proof before the local password hasher creates an account. It has no runtime endpoint. No cloud password or session is replicated. Queue tests exercise a supplied synthetic principal and do not demonstrate a local human login.

Before enabling production access, establish a trusted enrollment host and password handoff, bind every local session to current grants and protected time, reconcile local account changes, locks and session revocations after reconnect, test credential rotation and outages end to end, and approve offline policy. A disconnected installation cannot immediately learn remote revocation.
