# Standalone terminal evidence • 2026-12-29

[ZKAccess 3.5 manual v3.1.1](https://zkteco.eu/sites/default/files/content/downloads/zkaccess3.5-security-system-user-manual-v3.1.1_0.pdf#page=24) distinguishes Standalone SDK machines from Pull controllers. Gymvoryn uses Pull here for scheduled terminal reads. It does not infer wire compatibility.

[F18](https://zkteco.com/en/FSeries/F18) lists optional standalone firmware alongside standard AC Push and optional TA Push. [F21](https://zkteco.com/en/FSeries/F21) and [F22](https://zkteco.com/en/FSeries/F22) also list Standalone SDK. None establishes a specific build, port, callback contract, enrollment method or user mutation semantics. Defer Push firmware and ADMS to separate approval. TCP/IP, card and biometric features alone cannot establish SDK access.

See [setup](ZKTECO_SDK_SETUP.md) and [matrix](DEVICE_COMPATIBILITY_MATRIX.md).
