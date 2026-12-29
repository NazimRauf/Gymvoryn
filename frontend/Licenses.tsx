import { useState, useEffect } from 'react'
import { useQuery } from '@tanstack/react-query'
import { motion } from 'motion/react'
import type { Session } from './client'
import { Card, Button, Status, Dialog, Skeleton } from './ui'
type Policy = {
  hours: number
  refreshMinutes: number
  graceHours: number
  allowTrials: boolean
  readExpired: boolean
  installationLimit: number
  features: string[]
}
type Lease = {
  id: string
  scope: { generation: number }
  keyId: string
  subscription: string
  plan: string
  planVersion: number
  end: string
  issued: string
  refresh: string
  expires: string
  graceUntil: string
  limits: Record<string, number>
  features: string[]
}
type Report = {
  revision: number
  policy?: Policy
  machines: { id: string; name: string; branchId: string; status: number; version: number }[]
  history: { serial: number; installation?: string; action: string; created: string; lease?: Lease }[]
}
const when = (s: string) => new Date(s).toLocaleString()
export function OfflineStatus({ session }: { session: Session }) {
  const q = useQuery({
    queryKey: ['lease-health'],
    queryFn: ({ signal }) => session.licenseHealth(signal),
    retry: false,
    refetchInterval: 30000,
  })
  return (
    <p role="status">
      Offline license · {q.data?.state ?? 'Status unavailable'}
      {q.data?.expires ? ' · Validity limit ' + when(q.data.expires) : ''}
      {q.data?.verified ? ' · Checked ' + when(q.data.verified) : ''}
    </p>
  )
}
export default function Licenses({
  session,
  tenant,
  back,
  write = false,
}: {
  session: Session
  tenant?: string
  back?: () => void
  write?: boolean
}) {
  const path = tenant ? 'licenses/' + tenant : 'gym/licenses'
  const query = useQuery({
    queryKey: ['organization', path],
    queryFn: ({ signal }) => session.organization<Report>(path, undefined, signal),
    retry: false,
    refetchInterval: 30000,
  })
  const key = useQuery({
    queryKey: ['organization', 'license-key'],
    queryFn: ({ signal }) => session.organization<{ id: string }>('licenses/key', undefined, signal),
    enabled: !!tenant,
    retry: false,
  })
  const contract = useQuery({
    queryKey: ['organization', 'owner-contract'],
    queryFn: ({ signal }) =>
      session.organization<{ status: string; current?: { end: string; plan: { name: string } } }>(
        'gym/subscription',
        undefined,
        signal,
      ),
    enabled: !tenant,
    retry: false,
  })
  const [action, ask] = useState<{
    expected: number
    action: string
    installation?: string
    policy?: Policy
  }>()
  const [busy, wait] = useState(false),
    [note, say] = useState(''),
    [filter, select] = useState('')
  async function save() {
    if (!action || busy) return
    wait(true)
    try {
      await session.organization(path, action)
      say('License decision recorded')
    } catch {
      say('Change declined. Refresh and check the policy or installation status.')
    } finally {
      await query.refetch()
      ask(undefined)
      wait(false)
    }
  }
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    const ticker = window.setInterval(() => setNow(Date.now()), 15000)
    return () => window.clearInterval(ticker)
  }, [])
  if (query.isLoading) return <Skeleton />
  const data = query.data
  if (!data) return <p role="alert">License information unavailable</p>
  const p = data.policy
  const expected = data.revision
  const subscription = contract.data?.current
  return (
    <div className="org commercial">
      {back && <Button onClick={back}>Choose another gym</Button>}
      <Card>
        <div className="eyebrow">Commercial access</div>
        <h2>{tenant ? 'License center' : 'Installation licenses'}</h2>
        {tenant ? (
          <p>{key.data ? 'Signing key · ' + key.data.id : 'Signing key unavailable'}</p>
        ) : (
          <>
            <strong>
              {subscription?.plan.name} · {contract.data?.status ?? 'Subscription unavailable'}
            </strong>
            {subscription && (
              <p>
                Subscription end · {subscription.end} UTC{' '}
                {Date.parse(subscription.end) - now < 7 * 86400000 ? '· Review renewal now' : ''}
              </p>
            )}
          </>
        )}
        <p>
          Cloud history shows the last issued lease. Confirm offline verification on the installed PC. Contact
          your administrator to renew.
        </p>
        {!tenant && (
          <Button
            onClick={async () => {
              try {
                const data = await session.organization('gym/licenses/export')
                const link = document.createElement('a')
                link.href = URL.createObjectURL(
                  new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' }),
                )
                link.download = 'gym-profile-and-branches.json'
                link.click()
                setTimeout(() => URL.revokeObjectURL(link.href), 1000)
              } catch {
                say('Export unavailable')
              }
            }}
          >
            Export profile and branches
          </Button>
        )}
        <label>
          License status
          <select value={filter} onChange={(e) => select(e.target.value)}>
            <option value="">All installations</option>
            {['Active', 'Expiring', 'Expired', 'Revoked', 'Pending', 'Restricted'].map((x) => (
              <option key={x}>{x}</option>
            ))}
          </select>
        </label>
        {write && (
          <details>
            <summary>Offline policy</summary>
            <form
              key={expected}
              onSubmit={(e) => {
                e.preventDefault()
                const v = new FormData(e.currentTarget)
                ask({
                  expected,
                  action: 'policy',
                  policy: {
                    hours: Number(v.get('hours')),
                    refreshMinutes: Number(v.get('refreshMinutes')),
                    graceHours: Number(v.get('graceHours')),
                    installationLimit: Number(v.get('installationLimit')),
                    features: String(v.get('features'))
                      .split(',')
                      .map((x) => x.trim())
                      .filter(Boolean),
                    allowTrials: v.has('allowTrials'),
                    readExpired: v.has('readExpired'),
                  },
                })
              }}
            >
              <div className="org-fields">
                {(['hours', 'refreshMinutes', 'graceHours', 'installationLimit'] as const).map((k, i) => (
                  <label key={k}>
                    {['Lease hours', 'Refresh minutes', 'Signed grace hours', 'Installation limit'][i]}
                    <input
                      name={k}
                      type="number"
                      min={[1, 5, 0, 1][i]}
                      max={[168, 10079, 24, 2147483647][i]}
                      required
                      defaultValue={p?.[k]}
                    />
                  </label>
                ))}
                <label>
                  Allowed features
                  <input
                    name="features"
                    defaultValue={p?.features.join(', ')}
                    placeholder="Comma separated"
                  />
                </label>
                <label>
                  <input name="allowTrials" type="checkbox" defaultChecked={p?.allowTrials} /> Allow trial
                  leases
                </label>
                <label>
                  <input name="readExpired" type="checkbox" defaultChecked={p?.readExpired} /> Allow
                  restricted reads after expiry
                </label>
              </div>
              <p>
                Refresh before expiry. Only features included in the plan can be granted. Omitting settings,
                branches, installations or staff restricts expansion.
              </p>
              <Button type="submit">Review policy</Button>
            </form>
          </details>
        )}
        {tenant && !p && <p role="status">Policy required before issuance</p>}
        {note && <p role="status">{note}</p>}
      </Card>
      {!data.machines.length && <Card>No installations registered</Card>}
      {data.machines.map((m) => {
        const history = data.history.filter((x) => x.installation === m.id)
        const current = history[0]
        const lease = current?.lease
        const remaining = lease ? Date.parse(lease.graceUntil) - now : 0
        const status =
          m.status === 3 || m.status === 5 || current?.action === 'revoke'
            ? 'Revoked'
            : m.status !== 1
              ? 'Restricted'
              : !lease
                ? 'Pending'
                : lease.scope.generation !== m.version
                  ? 'Restricted'
                  : remaining <= 0
                    ? 'Expired'
                    : remaining < 86400000
                      ? 'Expiring'
                      : 'Active'
        if (filter && filter !== status) return null
        return (
          <motion.div layout key={m.id}>
            <Card>
              <div className="row">
                <h3>{m.name}</h3>
                <Status good={status === 'Active'}>{status}</Status>
              </div>
              <p>
                Installation · {m.id}
                <br />
                Branch · {m.branchId}
              </p>
              {['Restricted', 'Expired', 'Revoked'].includes(status) && (
                <p role="status">
                  Restricted mode · Contact the administrator and reconnect this installation.
                </p>
              )}
              {lease && (
                <>
                  <strong>
                    {lease.plan} · v{lease.planVersion}
                  </strong>
                  <p>Subscription · {lease.subscription}</p>
                  <div className="org-fields">
                    <div>
                      Contract end
                      <br />
                      {when(lease.end)}
                    </div>
                    <div>
                      Last issuance
                      <br />
                      {when(lease.issued)}
                    </div>
                    <div>
                      Offline lease expiry
                      <br />
                      {when(lease.expires)}
                    </div>
                  </div>
                  {status === 'Expiring' && <p role="status">Offline lease expiring · Reconnect soon</p>}
                  {now >= Date.parse(lease.refresh) && remaining > 0 && (
                    <p role="status">License refresh pending</p>
                  )}
                  <p>
                    Signed limit including grace · {when(lease.graceUntil)} ·{' '}
                    {['Active', 'Expiring'].includes(status) ? Math.ceil(remaining / 60000) : 0} minutes
                    remaining
                  </p>
                  <p>Features · {lease.features.join(', ') || 'None'}</p>
                  <div className="org-stats">
                    {Object.entries(lease.limits).map(([k, v]) => (
                      <div key={k}>
                        {k}
                        <strong>{v}</strong>
                      </div>
                    ))}
                  </div>
                </>
              )}
              {write && (
                <div className="row">
                  <Button
                    disabled={!p || m.status !== 1 || !key.data}
                    onClick={() => ask({ expected, action: 'approve', installation: m.id })}
                  >
                    Approve issuance
                  </Button>
                  {current && current.action !== 'revoke' && (
                    <Button onClick={() => ask({ expected, action: 'revoke', installation: m.id })}>
                      Revoke license
                    </Button>
                  )}
                </div>
              )}
              <details>
                <summary>License history</summary>
                {history.map((x) => (
                  <p key={x.serial}>
                    {when(x.created)} · {x.action} {x.lease?.id}
                  </p>
                ))}
              </details>
            </Card>
          </motion.div>
        )
      })}
      {action && (
        <Dialog title={'Confirm ' + action.action} close={() => ask(undefined)}>
          <p>
            {action.installation ??
              'Applies to this gym. Existing disconnected leases may continue until their signed deadline.'}
          </p>
          <Button busy={busy} onClick={() => void save()}>
            Confirm decision
          </Button>
        </Dialog>
      )}
    </div>
  )
}
