# Hikvision trust boundary

Registration is planning only. The internal test session constrains requests to a scoped private IPv4 endpoint, fixed paths and HTTPS. No proxy, redirects, cookies, insecure fallback or custom certificate acceptance. Require a trusted chain, matching IP SAN and reachable revocation infrastructure before qualification. Digest is a restricted client choice pending device verification. Never retry with alternate credentials. Mock handlers cannot verify TLS or an actual challenge exchange.

Bounded XML and JSON readers reject malformed input. No image, template, card export, free-form URL, writable device operation or native load is exposed. Treat serial and model comparison as additional checks after endpoint authentication. The local development worker owns secret replacement. See [credential controls](DEVICE_CREDENTIALS.md).

Production requires operator authorization and recovery review, process identity isolation, live certificate and challenge tests, denial tests and approved retention limits. No production device listener or physical controller dispatch is enabled.
