# Portal authentication integration

Use the [Phase 3 endpoint contract](../architecture/AUTHENTICATION.md) and [permission catalogue](../security/PERMISSION_MATRIX.md). Each portal builds independently. Both call root-relative URLs over the same origin. The Axios client accepts no arbitrary request destination from forms or navigation.

| Portal | API root | Identity selector |
| --- | --- | --- |
| Gym Web, cloud mode | /api/v1 | Gym GUID supplied as the login selector |
| Gym Web, local mode | /api/v1 | Local API only. Production login disabled pending provisioning |
| SuperAdmin | /api/v1/platform | tenantId is null |

### Flows

The first step validates login fields locally. No credentials are sent until the user supplies a six-digit authenticator code or a one-use 64-character recovery code. POST auth/login submits loginName, password, tenantId and code together. GET auth/me and auth/permissions establish the session and effective permission intersection. The server is authoritative.

Activation uses userId, token and tenantId for POST auth/enroll. The returned Base32 secret is displayed for authenticator setup. POST auth/activate submits the invitation with a new password and TOTP. Show the returned one-use recovery codes once, then clear them. Never capture screenshots of those steps. Cloud password change submits current and replacement to auth/change-password and ends the session. Administrator resets require a new invitation.

The client retains only an in-memory bearer. Renewal calls auth/refresh once for concurrent callers, replacing the ticket before expiry. A short final lease expires without continuous rotation. Server deadlines remain authoritative. Focus, visibility and periodic checks detect expiry, changed permissions and revocation. A failed renewal ends access. A protected 401 clears state, a 403 shows access denial. No automatic credential retries. Losing connectivity cannot extend a lease.

POST auth/logout revokes the ticket. Local state is cleared even when the server cannot confirm revocation. A failed sign-out can leave a server session alive until expiry. A reload requires login again. Session boundaries abort pending private requests and clear TanStack Query. No bearer, password or private response is persisted in browser storage or a service worker.

### Security and hosting

Serve the selected dist directory on an HTTPS origin with matching /api and /health routes. Configure the static host to apply public/_headers or equivalent CSP, anti-framing, MIME, referrer and feature headers. Static files alone cannot set frame-ancestors. The built document includes a self-only script and connection policy. Inline styles are needed for animation. Do not cache authenticated API responses. Never proxy local gym users to the platform.

For Vite development, set GYM_API_ORIGIN or PLATFORM_API_ORIGIN in the launching process to the trusted HTTPS backend origin. The proxy verifies TLS and forwards only API and health calls. Keep credentials and secrets out of VITE variables. Supply a trusted development certificate before using the normal proxy. This workspace's ASP.NET development certificate is untrusted. No client-side trust bypass was added.

Gym Web defaults to the cloud gym realm. Set VITE_GYM_MODE=local at build time for locally hosted assets and same-origin Local.API status. Local mode never submits human credentials until an approved provisioning flow is available. SuperAdmin always uses the platform prefix. No cross-realm fallback exists.
