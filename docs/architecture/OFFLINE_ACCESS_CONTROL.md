# Standalone access and expiry

A powered device needs independent enrollment, verified local permissions, free storage and a trustworthy clock. Internet, browser, local service, computer and device network loss must each be tested separately. Recognition, recording, authorization, schedules, expiry, visit enforcement, buffering and retrieval are independent capabilities.

PermissionPlan computes the earlier of a membership expiry instant and a bounded horizon. Access preview uses a one-hour planning horizon. For a membership valid through 31 December, the exclusive end is local midnight on 1 January. A computer shutdown on 30 December cannot guarantee denial on 1 January without device-side validity dates, deployment and readback. Shorter permission validity can require earlier refresh. Later revocations cannot travel across total disconnection.

The planner rejects unknown contracts, incompatible schedules and insufficient fixture capacity without truncation. No production compiler or transfer is enabled. ClockSample rejects ambiguous and nonexistent local times, measures UTC drift, detects rollback and supports configurable age and tolerance checks. A delayed attendance event is not a clock check. No real clock reads or writes are issued.
