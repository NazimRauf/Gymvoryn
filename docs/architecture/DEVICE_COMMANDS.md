# Device commands

Only the development simulator can process probes. Schedule accepts Health and Information for an enabled, replicated device. Creation must precede expiry by at most one hour. The authorized actor is the installation, scoped by the tenant, branch, installation and local generation. The cloud diagnose action for a physical device remains unsupported.

The local simulation_log records the command once. Absence of a result or cancellation means pending. Processing holds the installation transaction lock. An interruption before commit rolls back the outcome and permits another attempt only for these read-only probes. A terminal result stores the safe code, measured duration and timestamp. Completed, failed and expired results replicate separately from manual attendance. Reusing the same identifier cannot change the original body. A disabled device fails authorization.

Processing is transient. Cancellation and unknown outcomes are reserved for future command families. There is no destructive command executor or non-idempotent retry path. The diagnostic feed is limited to the most recent 25 results for a branch. No physical execution, enrollment or door action is available.
