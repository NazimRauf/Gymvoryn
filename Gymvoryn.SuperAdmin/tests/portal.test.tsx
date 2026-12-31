import { portalTests } from '@gymvoryn/portal/checks'
import { performanceChecks } from '@gymvoryn/portal/performanceChecks'
import { authPath } from '../src/api/identity'
portalTests(authPath)
performanceChecks()
