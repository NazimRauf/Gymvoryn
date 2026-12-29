# Verifying sync

Start from the restricted test roles in the database setup guide. Use a fresh throwaway cluster on 127.0.0.1 with random SCRAM credentials. Never point these tests at customer databases. Create isolated gymvoryn_cloud_test and gymvoryn_local_test plus gymvoryn_setup_test, gymvoryn_wizard_test, gymvoryn_sync_test and gymvoryn_report_test owned by the test migrator. PostgresFixture validates role and database names. Set its GYM_TEST_CLOUD_* and GYM_TEST_LOCAL_* connection variables in the test process only.

Build Gymvoryn.slnx in Release and both portals with npm run build. For the Windows browser tests also build Web in local mode with VITE_GYM_MODE=local and set GYM_WIZARD_DIST to its separate output directory. Use the existing Chrome and HTTPS test harness. Set GYM_TEST_POSTGRES=1 and GYM_BROWSER=1. Run dotnet test Gymvoryn.Tests -c Release --no-build. Check skipped counts. In both portals run npm run lint, npm test -- --run and npm audit. Lint the shared frontend too.

## Evidence and scope

* SyncRoundTrip activates a synthetic installation, rejects a foreign scope and incomplete snapshot, imports a fresh snapshot, rolls back a business transaction, restarts the queue reader and submits simultaneous signed requests. It withholds the local acknowledgment after cloud commit and replays the operation. It checks tampered reuse, pulls cloud changes and checks for echoes.
* The same scenario throws transport failures on three upload attempts and makes retries due without sleeping. It preserves a concurrent edit, authorizes an owner review, applies the cloud choice and expires the cursor with a restored test clock. This simulates an outage, without measuring real elapsed offline time.
* SyncFeedSerializesDifferentBranchesAndRollsBackHead uses separate restricted connections. The first transaction holds the tenant head. A different branch update must hit lock timeout. A rolled-back allocation must leave no gap.
* The activation browser test holds a competing worker lease and exercises real CNG synchronization. BrowserTests uses a signed test installation and checks the owner request path and platform monitoring. Vitest uses mocked UI responses.
* After the run stop the cluster, verify shutdown and remove only the temporary test directory. Retain synthetic screenshots and aggregate results only.

Production load, arbitrary OS power loss, sustained WAN partitions, multi-host key-ring rollover and physical disk failure require separate qualification.
