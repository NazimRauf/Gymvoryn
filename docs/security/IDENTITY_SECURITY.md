# Identity security controls

## Credentials

ASP.NET Core Identity PasswordHasher uses its versioned salted format with 220,000 PBKDF2-HMAC-SHA512 iterations. Successful verification upgrades older supported formats when requested by the hasher. New secrets must contain 15–128 characters, at least five distinct characters and no matching login of five or more characters. The login is a normalized ASCII account identifier. Invalid credentials receive a generic 401. Unknown accounts perform dummy password verification. Input shape errors may return 400.

All cloud accounts require a second factor. Otp.NET generates and verifies six-digit TOTP using a 20-byte seed, 30-second steps and a one-step window either side. The last accepted step is stored and older steps are rejected. Login locks the account row to serialize failure counters, TOTP verification and one-time recovery. Enrollment uses ASP.NET Core Data Protection with realm application names and per-scope, per-user purposes. Protect, persist, back up and rotate the production key ring outside the database and repository. The tests use ephemeral keys. Key continuity across production hosts remains unverified.

Eight independent random 256-bit recovery codes are returned once after activation or rotation. Only their digests persist. Using one removes it and invalidates previous sessions. Rotation needs current password and a fresh TOTP. Treat an invitation like a credential. Anyone holding a valid invitation can start enrollment. Deliver only after identity verification. Administrator reset terminates existing access and requires fresh enrollment. No self-service email delivery, default credential or unauthenticated platform registration exists.

## Abuse and privacy

Five failed attempts lock an account for 15 minutes and invalidate prior sessions. Explicit administrative locking is separate from temporary throttling. The application enforces an in-process global rate of 180 requests per minute per remote IP and 25 per minute per IP for credential endpoints. Limiters are per instance. Configure trusted proxy forwarding, shared throttling and abuse detection before scale-out. No permissive CORS origins or credentialed cross-origin policy are enabled. Only health checks allow plain HTTP through the identity middleware. Require HTTPS end-to-end. Browser clients send the Authorization header explicitly, never an ambient auth cookie. Protect against XSS and deploy an appropriate CSP before shipping a browser UI.

SecurityEvents records UTC, correlation, action and optional actor and subject IDs. It stores login attempts, lockout, session lifecycle, profile, password, factor, status, assignment, permission and authorization changes. Scope-bound events use append and read grants. No runtime update or delete is granted. Anonymous requests without a usable scope receive correlation-only warnings. Never enable request body, Authorization, seed, invite or password logging. The bootstrap invitation is displayed only on an interactive terminal. Keep tracing, screenshots and transcripts disabled. API failures return generic Problem Details. No stack, password hash or database diagnostics are returned.

## Limits and preparation

Protect runtime credentials independently. Mutable PostgreSQL tenant settings require trusted application code. Runtime credential compromise, malicious database owners, host compromise and permission races are separate threats. Audit storage needs retention and tamper-resistant export. Plan cleanup of expired sessions and invitation metadata, breached password screening, independent administrator recovery, backup drills, key management, real authenticator interoperability, browser security and external review. Recovery codes are a fallback factor and require a valid password. This design does not claim phishing resistance.

References used for implementation review include the [OWASP password storage guidance](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html) and [RFC 6238 verification rules](https://datatracker.ietf.org/doc/html/rfc6238#section-5.2).
