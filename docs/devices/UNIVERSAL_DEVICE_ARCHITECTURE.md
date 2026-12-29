# Universal device core

The catalog in frontend/Catalog.json is embedded into Devices.Core and used in Gym Web. A profile describes evidence only. Runtime capabilities come from the selected port. IDevicePort implements request, health and state. Optional subscriber, user management, on-device enrollment and reader topology contracts are separate. No socket or native loader exists. Synthetic door counts are fixture choices. No simulated event may authorize entry.

Future licensed native integrations should run in separate least-privilege helper processes per incompatible SDK architecture. Host legacy COM in its required apartment. Use authenticated local IPC with bounded typed messages, reject unknown commands and scope requests to installations. Serialize initialization and shutdown, copy callback data before returning, release buffers through the correct SDK, drain callbacks before unloading and restart crashed helpers with bounded backoff. Never retry uncertain mutations automatically.

See [the local pump](../development/DEVICE_SIMULATOR.md), [delivery protocol](../architecture/ATTENDANCE_SYNCHRONIZATION.md) and [command restrictions](../architecture/DEVICE_COMMANDS.md). The development worker consumes the existing Sync project. No vendor SDK or new project was added.

## Roadmap
- 10A universal core, simulator, attendance and device management
- 10B ZKTeco Standalone Pull
- 10C ZKTeco ADMS and Push
- 10D ZKTeco C3 and inBio
- 10E Hikvision ISAPI and HCNetSDK
- 10F Dahua NetSDK and documented HTTP
- 10G enrollment, access control, interoperability and qualification

Phases 11 through 13 retain their existing scope. No additional projects introduced.
