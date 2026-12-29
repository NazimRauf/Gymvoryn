import { useState, useEffect } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Cloud, Monitor, RefreshCw } from 'lucide-react'
import type { Session } from './client'
import { Card, Button, Dialog, Status, Skeleton } from './ui'

type Report = {
  id: string
  name: string
  branch: string
  status: number
  revision: number | null
  contact: string | null
  completed: string | null
  heartbeat: string | null
  pending: number | null
  downloads: number | null
  failures: number | null
  conflicts: number | null
  issue: string | null
  errors: string | null
  requested: string | null
  validUntil?: string
  appVersion?: string
  details?: string
  fingerprint?: string
}
type Site = { name: string; address: string }
const when = (s?: string | null) => (s ? new Date(s).toLocaleString() : 'Not reported')
const labels: Record<string, string> = {
  run: 'Sync now',
  retry: 'Retry delayed uploads',
  bootstrap: 'Refresh snapshot',
  local: 'Keep local edits',
  cloud: 'Use cloud version',
}
export default function SyncCenter({
  session,
  tenant,
  back,
}: {
  session: Session
  tenant?: string
  back?: () => void
}) {
  const path = tenant ? 'tenants/' + tenant + '/sync' : 'gym/sync'
  const [now, time] = useState(() => Date.now())
  useEffect(() => {
    const timer = setInterval(() => time(Date.now()), 10000)
    return () => clearInterval(timer)
  }, [])
  const query = useQuery({
    queryKey: ['organization', path],
    queryFn: ({ signal }) => session.organization<Report[]>(path, undefined, signal),
    retry: false,
    refetchInterval: 30000,
  })
  const [confirm, select] = useState<{ row: Report; action: string }>()
  const [message, say] = useState('')
  const [saving, save] = useState(false)
  async function request() {
    if (!confirm || saving) return
    save(true)
    try {
      await session.organization(path + '/' + confirm.row.id, {
        action: confirm.action,
        fingerprint: confirm.row.fingerprint,
      })
      say('Request queued for the next worker connection.')
      await query.refetch()
    } catch {
      say('Request unavailable. Refresh and verify the current status.')
    } finally {
      save(false)
      select(undefined)
    }
  }
  return (
    <div className="org sync-center">
      {back && <Button onClick={back}>← Choose another gym</Button>}
      <Card>
        <div className="row">
          <div>
            <div className="eyebrow">
              <Cloud size={18} /> Installation reports
            </div>
            <h2>{tenant ? 'Sync monitoring' : 'Sync center'}</h2>
          </div>
          <Button busy={query.isFetching} onClick={() => void query.refetch()}>
            <RefreshCw size={16} /> Refresh status
          </Button>
        </div>
        <p>Online means verified contact within two minutes. Older counts reflect the last report.</p>
        {message && <p role="status">{message}</p>}
      </Card>
      {query.isLoading ? (
        <Skeleton />
      ) : query.isError ? (
        <p role="alert">Cloud status unavailable</p>
      ) : !query.data?.length ? (
        <Card>No registered installations</Card>
      ) : (
        query.data.map((r) => {
          const recent = r.status === 1 && !!r.heartbeat && Math.abs(now - Date.parse(r.heartbeat)) < 120000
          const review: { local: Site; cloud: Site } | null = r.details ? JSON.parse(r.details) : null
          const errors: { at: string; code: string }[] = JSON.parse(r.errors || '[]')
          const action = (name: string) => (
            <Button
              className={name === 'run' ? 'primary' : ''}
              disabled={!!r.requested || saving}
              onClick={() => select({ row: r, action: name })}
            >
              {labels[name]}
            </Button>
          )
          return (
            <Card key={r.id}>
              <div className="row">
                <div className="org-title">
                  <div className="org-logo">
                    <Monitor />
                  </div>
                  <div>
                    <h2>{r.name}</h2>
                    <span>{r.branch}</span>
                  </div>
                </div>
                <Status good={recent}>
                  {r.status !== 1
                    ? ['', 'Active', 'Suspended', 'Revoked', 'Pending', 'Replaced'][r.status]
                    : recent
                      ? 'Online'
                      : r.heartbeat
                        ? 'Offline or stale'
                        : 'No contact reported'}
                </Status>
              </div>
              <div className="org-stats">
                {Object.entries({
                  'Pending uploads': r.pending,
                  'Pending downloads': r.downloads,
                  Failed: r.failures,
                  Conflicts: r.conflicts,
                  Checkpoint: r.revision,
                }).map(([key, value]) => (
                  <div key={key}>
                    {key}
                    <strong>{value ?? '—'}</strong>
                  </div>
                ))}
              </div>
              <div className="org-fields">
                <div>
                  Last successful sync<b>{when(r.completed)}</b>
                </div>
                <div>
                  Last contact<b>{when(r.heartbeat)}</b>
                </div>
                {tenant && (
                  <>
                    <div>
                      Application version<b>{r.appVersion || 'Unknown'}</b>
                    </div>
                    <div>
                      Credential expiry<b>{when(r.validUntil)}</b>
                      {r.validUntil && Date.parse(r.validUntil) - now < 7 * 86400000 && (
                        <span>Review rotation</span>
                      )}
                    </div>
                  </>
                )}
              </div>
              <p>
                {r.requested
                  ? 'Worker request pending'
                  : r.issue
                    ? 'Last issue · ' + r.issue
                    : r.pending
                      ? 'Uploads outstanding'
                      : r.contact
                        ? 'Last report · ' + when(r.contact)
                        : 'Waiting for the first sync report'}
              </p>
              {errors.length > 0 && (
                <details>
                  <summary>Error history</summary>
                  {errors.map((e, i) => (
                    <p key={i}>
                      {when(e.at)} · {e.code}
                    </p>
                  ))}
                </details>
              )}
              {!tenant && r.status === 1 && (
                <>
                  <div className="row">
                    {action('run')}
                    {r.issue === 'retry' && action('retry')}
                    {action('bootstrap')}
                  </div>
                  {review && (
                    <section>
                      <h3>Branch conflict</h3>
                      <p>Review the entire queued branch edit before choosing a version.</p>
                      <div className="org-fields">
                        {(['local', 'cloud'] as const).map((k) => (
                          <div key={k}>
                            <b>{review[k].name}</b>
                            <p>{review[k].address}</p>
                            {action(k)}
                          </div>
                        ))}
                      </div>
                    </section>
                  )}
                </>
              )}
            </Card>
          )
        })
      )}
      {confirm && (
        <Dialog title={labels[confirm.action] + '?'} close={() => select(undefined)}>
          <p>
            {confirm.row.name} · The worker processes this request on its next connection. Conflict decisions
            supersede the reviewed queue and retain its history.
          </p>
          <Button disabled={saving} onClick={() => select(undefined)}>
            Cancel
          </Button>
          <Button className="primary" busy={saving} onClick={request}>
            Confirm request
          </Button>
        </Dialog>
      )}
    </div>
  )
}
