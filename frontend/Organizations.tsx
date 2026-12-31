import { DahuaMonitoring } from './Dahua'
import { BackupMonitoring } from './BackupCenter'
import Licenses from './Licenses'
import SyncCenter from './SyncCenter'
import { useEffect, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Dumbbell, Mountain } from 'lucide-react'
import { motion } from 'motion/react'
import { ApiError, type Session, type User } from './client'
import { Button, Card, Dialog, Field, Select, Skeleton } from './ui'
import './organizations.css'

type Props = { session: Session; user: User; branches: boolean }
type Values = Record<string, string>
type Row = {
  id: string
  name: string
  code: string
  status: number
  version: number
  ownerActive: boolean | null
}
type Site = Row & { address: string; phone: string | null }
type Profile = {
  gym: Row & {
    email: string
    currency: string
    zone: string
    settings: string | null
    defaultBranch: string | null
  }
  history: { action: string; atUtc: string }[]
}
type Result = { tenantId: string; invitation: { userId: string; token: string } }
const states = ['All statuses', 'Active', 'Suspended', 'Closed', 'Pending enrollment']
const initial: Values = {
  logo: 'monogram',
  country: 'Pakistan',
  currency: 'PKR',
  zone: 'Asia/Karachi',
  language: 'en',
  dateFormat: 'dd/MM/yyyy',
}
const labels: Values = {
  logo: 'Gym logo',
  name: 'Gym name',
  code: 'Gym code',
  legalName: 'Legal name',
  contactPerson: 'Contact person',
  email: 'Email',
  phone: 'Phone',
  address: 'Street address',
  city: 'City',
  country: 'Country',
  currency: 'Currency',
  zone: 'Time zone',
  language: 'Language',
  dateFormat: 'Date format',
  receiptFooter: 'Receipt footer',
  branchCode: 'Branch code',
  branchName: 'Branch name',
  branchAddress: 'Branch address',
  branchPhone: 'Branch phone',
  ownerName: 'Owner name',
  ownerLogin: 'Owner username',
}
const groups = [
  ['name', 'code', 'legalName', 'logo'],
  [
    'contactPerson',
    'email',
    'phone',
    'address',
    'city',
    'country',
    'currency',
    'zone',
    'language',
    'dateFormat',
    'receiptFooter',
  ],
  ['branchName', 'branchCode', 'branchAddress', 'branchPhone'],
  ['ownerName', 'ownerLogin'],
]
const steps = ['Gym information', 'Contact & region', 'Primary branch', 'Gym owner', 'Review & confirm']
const options: Record<string, string[]> = {
  logo: ['monogram', 'mountain', 'strength'],
  language: ['en', 'ur'],
  dateFormat: ['dd/MM/yyyy', 'MM/dd/yyyy', 'yyyy-MM-dd'],
}
function fields(keys: string[], v: Values, set: (v: Values) => void, locked = false) {
  return (
    <div className="org-fields">
      {keys.map((k) => {
        const change = (value: string) => set({ ...v, [k]: value })
        const optional = ['legalName', 'receiptFooter', 'branchPhone'].includes(k)
        return options[k] ? (
          <div className="field" key={k}>
            <span>{labels[k]}</span>
            <Select label={labels[k]} value={v[k]} onChange={(e) => change(e.target.value)}>
              {options[k].map((x) => (
                <option key={x}>{x}</option>
              ))}
            </Select>
          </div>
        ) : (
          <Field
            key={k}
            id={'org-' + k}
            label={labels[k] + (optional ? ' (optional)' : '')}
            required={!optional}
            readOnly={locked && k === 'branchCode'}
            type={k === 'email' ? 'email' : 'text'}
            value={v[k] ?? ''}
            onChange={(e) => change(e.target.value)}
          />
        )
      })}
    </div>
  )
}
function gym(v: Values) {
  const { name, email, currency, zone, contactPerson, phone, address, city, country, language, dateFormat } =
    v
  return {
    name,
    email,
    currency,
    zone,
    defaultBranch: v.defaultBranch || null,
    preferences: {
      logo: v.logo,
      contactPerson,
      phone,
      address,
      city,
      country,
      language,
      dateFormat,
      legalName: v.legalName || null,
      receiptFooter: v.receiptFooter || null,
    },
  }
}
const site = (v: Values) => ({
  name: v.branchName,
  code: v.branchCode,
  address: v.branchAddress,
  phone: v.branchPhone || null,
})
function useData<T>(session: Session, path: string, enabled = true) {
  return useQuery({
    queryKey: ['organization', path],
    queryFn: ({ signal }) => session.organization<T>(path, undefined, signal),
    enabled,
    retry: false,
  })
}
function useSave(session: Session) {
  const cache = useQueryClient()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  async function save<T>(path: string, body: unknown, done: (result: T) => void) {
    if (busy) return
    setBusy(true)
    setError('')
    try {
      const result = await session.organization<T>(path, body)
      done(result)
      await cache.invalidateQueries({ queryKey: ['organization'] })
      await cache.invalidateQueries({ queryKey: ['branch'] })
    } catch (e) {
      setError(
        e instanceof ApiError && e.status === 409
          ? 'Duplicate code or outdated version. Reload the record before retrying.'
          : e instanceof ApiError && e.status === 400
            ? 'Check required fields, phone, codes and regional settings.'
            : 'Could not confirm this change. Check the current record before retrying.',
      )
    } finally {
      setBusy(false)
    }
  }
  return { save, busy, error: error && <p role="alert">{error}</p> }
}
export function Totals({ session }: { session: Session }) {
  const { data: d, isLoading } = useData<{
    total: number
    active: number
    pending: number
    suspended: number
    branches: number
    growth: { month: string; tenants: number }[]
    recent: Row[]
  }>(session, 'tenants/statistics')
  if (!d) return isLoading ? <Skeleton /> : <p>Registry statistics unavailable</p>
  return (
    <Card className="org">
      <div className="org-stats">
        {Object.entries({
          Registered: d.total,
          Active: d.active,
          'Awaiting owner': d.pending,
          Suspended: d.suspended,
          Branches: d.branches,
        }).map(([k, n]) => (
          <div key={k}>
            {k}
            <strong>{n}</strong>
          </div>
        ))}
      </div>
      <p>Recent registrations · {d.recent.map((r) => r.name).join(' · ') || 'None'}</p>
      <div className="table-scroll"><table><caption>Tenant registrations by month</caption>
        <thead><tr><th scope="col">Month</th><th scope="col">New tenants</th></tr></thead>
        <tbody>{d.growth.map((row) => <tr key={row.month}><th scope="row">
          {new Intl.DateTimeFormat(undefined, { month: 'short', year: 'numeric', timeZone: 'UTC' }).format(new Date(row.month + 'T12:00:00Z'))}
        </th><td>{row.tenants.toLocaleString()}</td></tr>)}</tbody>
      </table></div>
      <OperationalAnalytics session={session} />
    </Card>
  )
}

type OperationsData = {
  available: boolean
  reason?: string
  refreshedAt?: string
  scope?: { tenantCount: number; from: string; to: string; page: number; devicePage?: number; pageSize: number }
  installations?: { totalRegistered: number; active: number; inactive: number; revoked: number; replaced: number;
    quota: { used: number; limit: number; utilizationPercent: number | null } | null;
    growth: { month: string; count: number }[] }
  devices?: { registered: number; enabled: number; disabled: number; stateUnknown: number;
    byModel: { vendor: string; model: string; family: string; evidence: string; registered: number;
      enabled: number; disabled: number; stateUnknown: number }[]; totalModels: number;
    growth: { month: string; count: number }[];
    byManufacturer: { vendor: string; registered: number; enabled: number; disabled: number; stateUnknown: number }[];
    quota: { used: number; limit: number; utilizationPercent: number | null } | null;
    synthetic: { available: boolean; reason: string }; configuredPhysical: { available: boolean; reason: string };
    physicallyVerified: { available: boolean; reason: string }; connectivity: { available: boolean; reason: string } }
  licensing?: { active: number; expired: number; revoked: number; expiringWithin7Days: number;
    expiringWithin15Days: number; expiringWithin30Days: number; expiringWithin90Days: number;
    growth: { month: string; count: number }[] }
  synchronization?: { checkpoints: number; pending: number; failed: number; staleInstallations: number;
    lastReportedSuccessfulSync: string | null; readiness: string }
  backup?: { branchCount: number; configured: number; reported: number; failed: number; overdue: number;
    policyCoveragePercent: number | null; lastSuccessfulBackup: string | null }
  tenants?: { tenant: string; status: number; registeredDevices: number; totalInstallations: number;
    activeInstallations: number; revokedInstallations: number; activeLicenses: number; expiredLicenses: number;
    pendingSync: number; failedSync: number; staleSync: number; configuredBackups: number;
    failedBackups: number; overdueBackups: number }[]
  totalTenantRows?: number
}

function OperationalAnalytics({ session }: { session: Session }) {
  const [status, setStatus] = useState('')
  const [manufacturer, setManufacturer] = useState('')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [page, setPage] = useState(1)
  const [devicePage, setDevicePage] = useState(1)
  const params = new URLSearchParams({ page: String(page), devicePage: String(devicePage) })
  if (status) params.set('tenantStatus', status)
  if (manufacturer) params.set('manufacturer', manufacturer)
  if (from) params.set('from', from)
  if (to) params.set('to', to)
  const report = useData<OperationsData>(session, 'analytics/operations?' + params.toString())
  const data = report.data
  return <section className="platform-operations" aria-labelledby="platform-operations-title">
    <h2 id="platform-operations-title">Operational analytics</h2>
    {data?.refreshedAt && <p>Data refreshed {new Date(data.refreshedAt).toLocaleString()}</p>}
    {report.isError && data && <p role="alert">Refresh failed. The values shown are from the last successful refresh.</p>}
    <div className="platform-operations-filters">
      <Select label="Operational tenant status" value={status} onChange={(e) => { setStatus(e.target.value); setPage(1) }}>
        <option value="">All tenant statuses</option><option value="1">Active</option><option value="2">Suspended</option><option value="3">Closed</option><option value="4">Pending</option>
      </Select>
      <Select label="Device manufacturer" value={manufacturer} onChange={(e) => { setManufacturer(e.target.value); setDevicePage(1) }}>
        <option value="">All manufacturers</option><option>ZKTeco</option><option>Hikvision</option><option>Dahua</option>
      </Select>
      <Field id="operations-from" label="Trend from" type="date" value={from} onChange={(e) => { setFrom(e.target.value); setPage(1) }} />
      <Field id="operations-to" label="Trend through" type="date" value={to} onChange={(e) => { setTo(e.target.value); setPage(1) }} />
    </div>
    {!data ? (report.isLoading ? <Skeleton /> : <p role="alert">Operational analytics are unavailable. Check connection and access.</p>) : !data.available ?
      <p role="status">Platform aggregation unavailable: {data.reason}. No partial counts are presented.</p> : <>
      <p>Aggregated across {data.scope?.tenantCount.toLocaleString()} tenant records · {data.scope?.from} through {data.scope?.to}.</p>
      <div className="org-stats">
        <div>Registered installations<strong>{data.installations?.totalRegistered.toLocaleString()}</strong></div>
        <div>Active installations<strong>{data.installations?.active.toLocaleString()}</strong></div>
        <div>Inactive installations<strong>{data.installations?.inactive.toLocaleString()}</strong></div>
        <div>Revoked installations<strong>{data.installations?.revoked.toLocaleString()}</strong></div>
        <div>Installation quota<strong>{data.installations?.quota ? `${data.installations.quota.used} / ${data.installations.quota.limit}` : 'Unavailable'}</strong></div>
        <div>Registered devices<strong>{data.devices?.registered.toLocaleString()}</strong></div>
        <div>Enabled / disabled devices<strong>{data.devices?.enabled.toLocaleString()} / {data.devices?.disabled.toLocaleString()}</strong></div>
        <div>Device quota<strong>{data.devices?.quota ? `${data.devices.quota.used} / ${data.devices.quota.limit}` : 'Unavailable'}</strong></div>
        <div>Active licenses<strong>{data.licensing?.active.toLocaleString()}</strong></div>
        <div>Expired / revoked licenses<strong>{data.licensing?.expired.toLocaleString()} / {data.licensing?.revoked.toLocaleString()}</strong></div>
        <div>Sync pending / failed<strong>{data.synchronization?.pending.toLocaleString()} / {data.synchronization?.failed.toLocaleString()}</strong></div>
        <div>Backup coverage<strong>{data.backup?.policyCoveragePercent == null ? 'Unavailable' : `${data.backup.policyCoveragePercent}%`}</strong></div>
        <div>Backups overdue / failed<strong>{data.backup?.overdue.toLocaleString()} / {data.backup?.failed.toLocaleString()}</strong></div>
      </div>
      <p>Licenses expiring within 7 / 15 / 30 / 90 days: {data.licensing?.expiringWithin7Days} / {data.licensing?.expiringWithin15Days} / {data.licensing?.expiringWithin30Days} / {data.licensing?.expiringWithin90Days}.</p>
      <p>Sync readiness: {data.synchronization?.readiness}; last reported completion: {data.synchronization?.lastReportedSuccessfulSync ? new Date(data.synchronization.lastReportedSuccessfulSync).toLocaleString() : 'Unavailable'}; stale installations: {data.synchronization?.staleInstallations}.</p>
      <p>Backup reports received {data.backup?.reported} of {data.backup?.configured} configured. Last successful backup: {data.backup?.lastSuccessfulBackup ? new Date(data.backup.lastSuccessfulBackup).toLocaleString() : 'Unavailable'}. Restore qualification remains unverified.</p>
      <p>Device rows represent persisted configuration records. Synthetic provenance, physical installation, physical verification and device connectivity are unavailable where records do not establish them. Catalog candidates are not counted as verified devices.</p>
      <p>Evidence states: synthetic devices {data.devices?.synthetic.available ? 'available' : 'unavailable'}; configured physical devices {data.devices?.configuredPhysical.available ? 'available' : 'unavailable'}; physically verified devices {data.devices?.physicallyVerified.available ? 'available' : 'unavailable'}; connectivity {data.devices?.connectivity.available ? 'available' : 'unavailable'}.</p>
      <div className="platform-operations-trends">
        <TrendTable title="Installation registrations by month" rows={data.installations?.growth ?? []} />
        <TrendTable title="Device registration records by month" rows={data.devices?.growth ?? []} />
        <TrendTable title="License events by month" rows={data.licensing?.growth ?? []} />
      </div>
      <div className="table-scroll"><table><caption>Device records by manufacturer</caption><thead><tr>
        <th scope="col">Manufacturer</th><th scope="col">Registered</th><th scope="col">Enabled</th><th scope="col">Disabled</th><th scope="col">Unknown state</th>
      </tr></thead><tbody>{data.devices?.byManufacturer.length ? data.devices.byManufacturer.map((x) => <tr key={x.vendor}>
        <th scope="row">{x.vendor}</th><td>{x.registered}</td><td>{x.enabled}</td><td>{x.disabled}</td><td>{x.stateUnknown}</td>
      </tr>) : <tr><td colSpan={5}>No persisted device records are available for this filter.</td></tr>}</tbody></table></div>
      <div className="table-scroll"><table><caption>Registered device records by manufacturer and model</caption><thead><tr>
        <th scope="col">Manufacturer</th><th scope="col">Model</th><th scope="col">Family</th><th scope="col">Catalog evidence</th>
        <th scope="col">Registered</th><th scope="col">Enabled</th><th scope="col">Disabled</th><th scope="col">Unknown state</th>
      </tr></thead><tbody>{data.devices?.byModel.length ? data.devices.byModel.map((x) => <tr key={`${x.vendor}-${x.model}`}>
        <td>{x.vendor}</td><td>{x.model}</td><td>{x.family}</td><td>{x.evidence}</td><td>{x.registered}</td><td>{x.enabled}</td><td>{x.disabled}</td><td>{x.stateUnknown}</td>
      </tr>) : <tr><td colSpan={8}>No matching registered device records.</td></tr>}</tbody></table></div>
      <div className="row"><Button disabled={devicePage <= 1} onClick={() => setDevicePage(devicePage - 1)}>Previous device page</Button>
        <span>Device page {devicePage} · {data.devices?.totalModels?.toLocaleString()} manufacturer/model groups</span>
        <Button disabled={devicePage * 25 >= (data.devices?.totalModels ?? 0)} onClick={() => setDevicePage(devicePage + 1)}>Next device page</Button></div>
      <div className="row"><Button disabled={page <= 1} onClick={() => setPage(page - 1)}>Previous tenant page</Button>
        <span>Tenant page {page} · {data.totalTenantRows?.toLocaleString()} records</span>
        <Button disabled={page * 25 >= (data.totalTenantRows ?? 0)} onClick={() => setPage(page + 1)}>Next tenant page</Button></div>
    </>}
  </section>
}
function TrendTable({ title, rows }: { title: string; rows: { month: string; count: number }[] }) {
  const maximum = Math.max(1, ...rows.map((x) => x.count))
  return <section className="platform-trend">
    <h3>{title}</h3>
    {rows.length ? <div className="platform-trend-chart" role="img" aria-label={`${title} bar chart; exact monthly values are in the table below`}>
      <ol className="platform-trend-bars" style={{ gridTemplateColumns: `repeat(${rows.length}, minmax(0, 1fr))` }} aria-hidden="true">
        {rows.map((x) => <li key={x.month} title={`${x.month}: ${x.count.toLocaleString()}`}>
          <span style={{ height: `${x.count === 0 ? 0 : Math.max(3, (x.count / maximum) * 100)}%` }} />
          <small>{x.month.slice(5, 7)}</small>
        </li>)}
      </ol>
    </div> : <p>No events were recorded in this period.</p>}
    <div className="table-scroll"><table><caption>{title} exact values</caption><thead><tr><th scope="col">Month</th><th scope="col">Recorded count</th></tr></thead>
      <tbody>{rows.length ? rows.map((x) => <tr key={x.month}><th scope="row">{x.month}</th><td>{x.count.toLocaleString()}</td></tr>) :
        <tr><td colSpan={2}>No events were recorded in this period.</td></tr>}</tbody></table></div>
  </section>
}
function Wizard({ session, close }: { session: Session; close: (id?: string) => void }) {
  const [step, next] = useState(0)
  const [v, set] = useState(initial)
  const [operationId] = useState(() => crypto.randomUUID())
  const [result, finish] = useState<Result>()
  const { save, busy, error } = useSave(session)
  if (result)
    return (
      <Card className="org">
        <h2>Gym registered</h2>
        <p>
          Verify the owner before transferring these details through a secure channel. No email was sent. The
          invitation expires in 30 minutes.
        </p>
        <p>Tenant ID</p>
        <code>{result.tenantId}</code>
        <p>User ID</p>
        <code>{result.invitation.userId}</code>
        <p>Single-use invitation</p>
        <code>{result.invitation.token}</code>
        <Button className="primary" onClick={() => close(result.tenantId)}>
          I have secured the invitation
        </Button>
      </Card>
    )
  return (
    <Card className="org">
      <div className="row">
        <span className="eyebrow">New gym · Step {step + 1} of 5</span>
        <Button disabled={busy} onClick={() => close()}>
          Cancel
        </Button>
      </div>
      <div className="org-track">
        {steps.map((x, i) => (
          <span
            key={x}
            className={i <= step ? 'complete' : ''}
            aria-current={i === step ? 'step' : undefined}
          >
            {i + 1} · {x}
          </span>
        ))}
      </div>
      <form
        onSubmit={(e) => {
          e.preventDefault()
          if (step < 4) {
            next(step + 1)
            return
          }
          void save<Result>(
            'tenants',
            {
              operationId,
              code: v.code,
              gym: gym(v),
              branch: site(v),
              ownerLogin: v.ownerLogin,
              ownerName: v.ownerName,
            },
            finish,
          )
        }}
      >
        <motion.div key={step} initial={{ opacity: 0, y: 6 }} animate={{ opacity: 1, y: 0 }}>
          <h2>{steps[step]}</h2>
          {step < 4 ? (
            fields(groups[step], v, set)
          ) : (
            <div className="org-fields">
              {groups
                .flat()
                .filter((k) => v[k])
                .map((k) => (
                  <div key={k}>
                    {labels[k]}
                    <strong>{v[k]}</strong>
                  </div>
                ))}
            </div>
          )}
        </motion.div>
        {error}
        <div className="row">
          <Button disabled={!step || busy} onClick={() => next(step - 1)}>
            Back
          </Button>
          <Button className="primary" type="submit" busy={busy}>
            {step === 4 ? 'Register gym' : 'Continue'}
          </Button>
        </div>
      </form>
    </Card>
  )
}
export function Organizations(
  props: Props & { backup?: boolean; installations?: boolean; monitoring?: boolean; licensing?: boolean },
) {
  const { session, user } = props
  const [search, find] = useState('')
  const [status, filter] = useState(0)
  const [page, go] = useState(1)
  const [id, choose] = useState('')
  const list = useData<{ total: number; items: Row[] }>(
    session,
    'tenants?' + new URLSearchParams({ search, status: String(status), page: String(page) }),
    session.platform && !id,
  )
  if (props.licensing && id)
    return (
      <Licenses
        session={session}
        tenant={id}
        back={() => choose('')}
        write={user.permissions.includes('licensing.configure')}
      />
    )
  if (props.backup && id) return <BackupMonitoring session={session} tenant={id} back={()=>choose('')} />
  if (props.monitoring && id) return <SyncCenter session={session} tenant={id} back={() => choose('')} />
  if (props.installations && id) return <InstallationCenter {...props} tenant={id} back={() => choose('')} />
  if (id === 'new') return <Wizard session={session} close={(id) => choose(id || '')} />
  if (id || !session.platform)
    return <Details {...props} path={id ? 'tenants/' + id : 'gym'} back={() => choose('')} />
  return (
    <Card className="org">
      <div className="row">
        <h2>
          {props.backup ? 'Backup monitoring - Choose a gym' : props.licensing
            ? 'License center · Choose a gym'
            : props.monitoring
              ? 'Sync monitoring · Choose a gym'
              : props.installations
                ? 'Installation center · Choose a gym'
                : props.branches
                  ? 'Choose a gym'
                  : 'Tenant directory'}
        </h2>
        {!props.backup && !props.licensing &&
          !props.monitoring &&
          !props.installations &&
          user.permissions.includes('tenants.create') && (
            <Button className="primary" onClick={() => choose('new')}>
              Register gym
            </Button>
          )}
      </div>
      <div className="org-fields">
        <Field
          id="gym-search"
          label="Search gyms"
          value={search}
          onChange={(e) => {
            find(e.target.value)
            go(1)
          }}
        />
        <Select
          label="Tenant status"
          value={status}
          onChange={(e) => {
            filter(+e.target.value)
            go(1)
          }}
        >
          {states.map((x, i) => (
            <option key={x} value={i}>
              {x}
            </option>
          ))}
        </Select>
      </div>
      {list.isLoading ? (
        <Skeleton />
      ) : !list.data ? (
        <p role="alert">Directory unavailable</p>
      ) : (
        <>
          {list.data.items.map((r) => (
            <button className="org-row" key={r.id} onClick={() => choose(r.id)}>
              <b>{r.name}</b>
              <span>{r.code}</span>
              <span>
                {states[r.status]}
                {r.status === 1 && r.ownerActive === false ? ' · Awaiting owner' : ''} ›
              </span>
            </button>
          ))}
          {!list.data.items.length && <p>No gyms match this selection.</p>}
          <div className="row">
            <Button disabled={page === 1} onClick={() => go(page - 1)}>
              Previous
            </Button>
            Page {page} · {list.data.total} {list.data.total === 1 ? 'gym' : 'gyms'}
            <Button disabled={page * 15 >= list.data.total} onClick={() => go(page + 1)}>
              Next
            </Button>
          </div>
        </>
      )}
    </Card>
  )
}
function Details({ session, user, branches, path, back }: Props & { path: string; back: () => void }) {
  const platform = session.platform
  const { data, isLoading } = useData<Profile>(session, path, platform || !branches)
  const sites = useData<Site[]>(
    session,
    path + '/branches',
    platform || user.permissions.includes('branches.view'),
  )
  const [editing, edit] = useState<Values>()
  const [branch, pick] = useState<Site | null>()
  const [v, set] = useState<Values>({})
  const [search, find] = useState('')
  const [status, filter] = useState(0)
  const [confirm, ask] = useState<{ path: string; action: string; row: Row }>()
  const { save, busy, error } = useSave(session)
  const g = data?.gym
  const prefs: Values = JSON.parse(g?.settings || '{}')
  const manage = platform ? user.permissions.includes('tenants.configure') : user.role === 'GymOwner'
  const actions = (r: Row, url: string) =>
    manage &&
    r.status !== 3 && (
      <div className="row org-actions">
        {[r.status === 1 ? 'suspend' : 'activate', 'close'].map((action) => (
          <Button className={action} key={action} onClick={() => ask({ path: url, action, row: r })}>
            {action}
          </Button>
        ))}
      </div>
    )
  const base = path + '/branches'
  const visible = sites.data?.filter(
    (s) =>
      (!status || s.status === status) &&
      (s.code + ' ' + s.name).toLowerCase().includes(search.toLowerCase()),
  )
  return (
    <div className="org">
      {platform && <Button onClick={back}>← All gyms</Button>}
      {error}
      {(platform || !branches) &&
        (isLoading ? (
          <Skeleton />
        ) : !g ? (
          <p>Profile unavailable</p>
        ) : (
          <Card className="org-profile">
            <span className="eyebrow">
              {g.code} · {states[g.status]}
            </span>
            <div className="org-title">
              <span className="org-logo" aria-hidden>
                {prefs.logo === 'mountain' ? (
                  <Mountain />
                ) : prefs.logo === 'strength' ? (
                  <Dumbbell />
                ) : (
                  g.code.slice(0, 2)
                )}
              </span>
              <h2>{g.name}</h2>
            </div>
            <p>
              {[prefs.legalName, prefs.contactPerson, prefs.phone, prefs.address, prefs.city, prefs.country]
                .filter(Boolean)
                .join(' · ')}
            </p>
            <p>
              {g.email} · {g.currency} · {g.zone}
            </p>
            {platform && (
              <p>
                Owner ·{' '}
                {g.ownerActive === null
                  ? 'Legacy registration'
                  : g.ownerActive
                    ? 'Active'
                    : 'Inactive or awaiting enrollment'}
              </p>
            )}
            {platform && actions(g, path)}
            {g.status === 1 &&
              (platform
                ? user.permissions.includes('tenants.update')
                : user.permissions.includes('settings.configure')) &&
              (!editing ? (
                <Button
                  className="org-edit"
                  disabled={!sites.data}
                  onClick={() =>
                    edit({
                      ...initial,
                      version: String(g.version),
                      ...prefs,
                      defaultBranch: sites.data?.some((s) => s.status === 1 && s.id === g.defaultBranch)
                        ? g.defaultBranch || ''
                        : '',
                      name: g.name,
                      email: g.email,
                      currency: g.currency,
                      zone: g.zone,
                    })
                  }
                >
                  Edit profile
                </Button>
              ) : (
                <form
                  onSubmit={(e) => {
                    e.preventDefault()
                    void save(
                      path + '/profile',
                      { version: Number(editing.version), gym: gym(editing) },
                      () => edit(undefined),
                    )
                  }}
                >
                  {fields(['name', 'legalName', 'logo', ...groups[1]], editing, edit)}
                  <div className="field">
                    <span>Default branch</span>
                    <Select
                      label="Default branch"
                      value={editing.defaultBranch}
                      onChange={(e) => edit({ ...editing, defaultBranch: e.target.value })}
                    >
                      <option value="">First authorized branch</option>
                      {sites.data
                        ?.filter((s) => s.status === 1)
                        .map((s) => (
                          <option key={s.id} value={s.id}>
                            {s.name}
                          </option>
                        ))}
                    </Select>
                  </div>
                  <Button onClick={() => edit(undefined)}>Cancel</Button>
                  <Button type="submit" className="primary" busy={busy}>
                    Save profile
                  </Button>
                </form>
              ))}
            {platform && (
              <details>
                <summary>Status history</summary>
                {data.history.map((x, i) => (
                  <p key={i}>
                    {x.action} · {new Date(x.atUtc).toLocaleString()}
                  </p>
                ))}
              </details>
            )}
          </Card>
        ))}
      {(platform || branches) && (
        <Card>
          <div className="row">
            <h2>Branch directory</h2>
            {manage && (!platform || g?.status === 1) && (
              <Button
                className="primary"
                onClick={() => {
                  set({})
                  pick(null)
                }}
              >
                Add branch
              </Button>
            )}
          </div>
          <div className="org-fields">
            <Field
              id="site-search"
              label="Search branches"
              value={search}
              onChange={(e) => find(e.target.value)}
            />
            <Select label="Branch status" value={status} onChange={(e) => filter(+e.target.value)}>
              {states.slice(0, 4).map((x, i) => (
                <option value={i} key={x}>
                  {x}
                </option>
              ))}
            </Select>
          </div>
          {branch !== undefined && (
            <form
              onSubmit={(e) => {
                e.preventDefault()
                void save(
                  base + (branch ? '/' + branch.id : ''),
                  { version: branch?.version ?? 0, branch: site(v) },
                  () => pick(undefined),
                )
              }}
            >
              {fields(groups[2], v, set, !!branch)}
              <Button onClick={() => pick(undefined)}>Cancel</Button>
              <Button className="primary" type="submit" busy={busy}>
                Save branch
              </Button>
            </form>
          )}
          {sites.isLoading ? (
            <Skeleton />
          ) : !visible ? (
            <p>Branches unavailable</p>
          ) : !visible.length ? (
            <p>No matching branches</p>
          ) : (
            visible.map((b) => (
              <div className="org-row" key={b.id}>
                <div>
                  <b>{b.name}</b>
                  <p>
                    {b.code} · {states[b.status]}
                  </p>
                </div>
                <span>
                  {b.address} {b.phone}
                </span>
                {manage && (!platform || g?.status === 1) && (
                  <div>
                    {b.status === 1 && (
                      <Button
                        onClick={() => {
                          pick(b)
                          set({
                            branchCode: b.code,
                            branchName: b.name,
                            branchAddress: b.address,
                            branchPhone: b.phone || '',
                          })
                        }}
                      >
                        Edit branch
                      </Button>
                    )}
                    {actions(b, base + '/' + b.id)}
                  </div>
                )}
              </div>
            ))
          )}
        </Card>
      )}
      {confirm && (
        <Dialog title={confirm.action + ' ' + confirm.row.name + '?'} close={() => ask(undefined)}>
          <p>
            {confirm.action === 'close'
              ? 'Closure is permanent. Historical records will be retained.'
              : 'This changes operational access.'}
          </p>
          <Button onClick={() => ask(undefined)}>Cancel</Button>
          <Button
            busy={busy}
            onClick={() => {
              void save(
                confirm.path + '/status',
                { action: confirm.action, version: confirm.row.version },
                () => {},
              )
              ask(undefined)
            }}
          >
            Confirm {confirm.action}
          </Button>
        </Dialog>
      )}
    </div>
  )
}
type Machine = Row & {
  branchId: string
  createdAtUtc: string
  deadline: string | null
  activated: string | null
  lastSeen: string | null
  validUntil: string | null
  appVersion: string | null
  predecessor: string | null
  publicKey: string | null
}
type Handoff = { id: string; code: string | null; expires: string | null }
const machineStates = ['All statuses', 'Activated', 'Suspended', 'Revoked', 'Pending', 'Replaced']
const when = (date: string | null) => (date ? new Date(date).toLocaleString() : '—')
const lifecycle: Values = {
  rotate: 'Immediately invalidate the old credential and issue a new invitation for this installation.',
  replace:
    'Permanently disable this PC and issue a new identity for the same branch. This does not restore data.',
  suspend: 'Stop online access until resumed.',
  resume: 'Allow authentication again if the credential is still valid.',
  revoke: 'Permanently revoke this installation and any open invitation.',
}
function InstallationCenter({ session, user, tenant, back }: Props & { tenant: string; back: () => void }) {
  const root = 'tenants/' + tenant
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 10000)
    return () => window.clearInterval(timer)
  }, [])
  const path = root + '/installations'
  const inventory = useData<{ installation:string; vendor:string; model:string; count:number; reported:string; push:number; controllers:number; doors:number; pendingPlans:number; revocations:number; pendingEnrollments:number }[]>(session, path + '/inventory')
  const list = useData<Machine[]>(session, path)
  const profile = useData<Profile>(session, root)
  const branches = useData<Site[]>(session, root + '/branches')
  const [name, setName] = useState('')
  const [branch, select] = useState('')
  const [search, find] = useState('')
  const [status, filter] = useState(0)
  const [id, focus] = useState('')
  const [pending, confirm] = useState<{ action: string; version?: number }>()
  const [issued, show] = useState<Handoff>()
  const { save, busy, error } = useSave(session)
  const detail = useData<{ machine: Machine; history: Profile['history'] }>(session, path + '/' + id, !!id)
  const m = detail.data?.machine
  const can = user.permissions.includes('installations.configure')
  const live = profile.data?.gym.status === 1
  const site = (id: string) => branches.data?.find((b) => b.id === id)
  const items = list.data?.filter(
    (r) =>
      (!status || r.status === status) &&
      [r.name, r.id, site(r.branchId)?.name].join(' ').toLowerCase().includes(search.toLowerCase()),
  )
  function submit() {
    if (!pending) return
    const create = pending.action === 'create'
    void save<Handoff>(
      create ? path : path + '/' + id,
      create ? { name, branchId: branch } : pending,
      (result) => {
        if (result.code) show(result)
        focus(result.id)
        setName('')
      },
    )
    confirm(undefined)
  }
  return (
    <div className="org">
      <Button onClick={back}>← Choose another gym</Button>
      <Card>
        <span className="eyebrow">Installation center</span>
        <h3>Device inventory</h3>
        <h4>Enrollment and offline readiness</h4>
        {inventory.data && <>
          <div className="org-stats">{['ZKTeco','Hikvision','Dahua'].map(vendor=>
            <div key={vendor}>{vendor}<strong>{inventory.data.filter(r=>r.vendor===vendor).reduce((n,r)=>n+r.count,0)}</strong></div>)}</div>
          <p>Plans awaiting physical verification {inventory.data.reduce((n,r)=>n+r.pendingPlans,0)}</p>
          <p>Pending synthetic enrollments {inventory.data.reduce((n,r)=>n+r.pendingEnrollments,0)} / pending revocations {inventory.data.reduce((n,r)=>n+r.revocations,0)}</p>
        </>}
        <p>Enrollment is synthetic only. Standalone operation, expiry and visit enforcement await hardware qualification. Permission readback and stale device counts are unavailable.</p>
        <DahuaMonitoring rows={inventory.data} />
        <h4>Hikvision monitoring</h4>
        {inventory.data && <p>{inventory.data.filter(r=>r.vendor==='Hikvision').reduce((n,r)=>n+r.count,0)} registrations · {inventory.data.filter(r=>r.vendor==='Hikvision').reduce((n,r)=>n+r.controllers,0)} controllers · {inventory.data.filter(r=>r.vendor==='Hikvision').reduce((n,r)=>n+r.doors,0)} logical doors</p>}
        <p>Planning only · HCNetSDK is unavailable · No verified device health, errors or sync reports</p>
        <h4>Controller monitoring</h4>
        {inventory.data && <p>{inventory.data.reduce((n,r)=>n+r.controllers,0)} controller registrations · {inventory.data.reduce((n,r)=>n+r.doors,0)} logical doors</p>}
        <p>Physical verification pending · No current health or permission report</p>
        <h4>ADMS Push monitoring</h4>
        <p>Cloud receiver disabled · Contact, rejection and ingestion metrics unavailable</p>
        {inventory.data && <p>{inventory.data.reduce((n,r) => n+r.push,0)} TA Push registrations · Hardware unverified</p>}
        <p>ZKTeco Pull · SDK unavailable in this release · Last contact unknown</p>
        <p>Configuration reports may be stale. No live hardware telemetry.</p>
        {inventory.data ? <>
          <p>{inventory.data.reduce((sum, row) => sum + row.count, 0)} registered · Physical health and sync freshness unavailable</p>
          {inventory.data.map(row => <p key={row.installation + row.vendor + row.model}>
            {list.data?.find(x => x.id === row.installation)?.name ?? row.installation} · {row.vendor} {row.model} × {row.count} · TA Push {row.push} · Controllers {row.controllers} · Doors {row.doors} · Configuration {when(row.reported)} · Hardware unverified
          </p>)}
        </> : <p>Inventory unavailable</p>}
        <h2>{profile.data?.gym.name}</h2>
        {can && live && (
          <form
            onSubmit={(e) => {
              e.preventDefault()
              confirm({ action: 'create' })
            }}
          >
            <div className="org-fields">
              <Field
                label="Installation name"
                id="pc-name"
                required
                maxLength={100}
                value={name}
                onChange={(e) => setName(e.target.value)}
              />
              <div className="field">
                <span>Authorized branch</span>
                <Select
                  label="Authorized branch"
                  required
                  value={branch}
                  onChange={(e) => select(e.target.value)}
                >
                  <option value="">Select a branch</option>
                  {branches.data
                    ?.filter((b) => b.status === 1)
                    .map((b) => (
                      <option key={b.id} value={b.id}>
                        {b.name}
                      </option>
                    ))}
                </Select>
              </div>
            </div>
            <Button className="primary" type="submit" disabled={!branch || !name.trim()} busy={busy}>
              Create invitation
            </Button>
          </form>
        )}
      </Card>
      {error}
      {issued?.code && (
        <Dialog title="Activation invitation" close={() => show(undefined)}>
          <p>Send once to the verified operator through a private channel. Expires {when(issued.expires)}.</p>
          <code style={{ overflowWrap: 'anywhere', userSelect: 'all' }}>{issued.code}</code>
          <Button onClick={() => show(undefined)}>Handoff complete</Button>
        </Dialog>
      )}
      {pending && (
        <Dialog title={'Confirm ' + pending.action} close={() => confirm(undefined)}>
          <p>{lifecycle[pending.action] || 'Register ' + name + ' for ' + site(branch)?.name + '?'}</p>
          <Button onClick={() => confirm(undefined)}>Cancel</Button>
          <Button className="primary" onClick={submit}>
            Confirm {pending.action}
          </Button>
        </Dialog>
      )}
      {id &&
        (!m ? (
          <p>{detail.isError ? 'Installation unavailable' : 'Loading installation…'}</p>
        ) : (
          <Card>
            <div className="row">
              <h2>{m.name}</h2>
              <Button onClick={() => focus('')}>Dismiss details</Button>
            </div>
            <span className="eyebrow">
              {site(m.branchId)?.name} · {machineStates[m.status]}
            </span>
            <div className="org-fields">
              {Object.entries({
                'Installation ID': m.id,
                Registered: when(m.createdAtUtc),
                Activated: when(m.activated),
                'Last contact': when(m.lastSeen),
                'App version': m.appVersion || '—',
                'Invitation expiry': when(m.deadline),
                'Credential expiry': when(m.validUntil),
                Predecessor: m.predecessor || '—',
              }).map(([k, v]) => (
                <div key={k}>
                  <b>{k}</b>
                  <p>{v}</p>
                </div>
              ))}
            </div>
            {m.publicKey && (
              <details>
                <summary>Public key</summary>
                <code>{m.publicKey}</code>
              </details>
            )}
            {can && ![3, 5].includes(m.status) && (
              <div className="org-actions row">
                {Object.keys(lifecycle)
                  .filter(
                    (a) =>
                      a === 'revoke' ||
                      (live && (a === 'suspend' ? m.status === 1 : a === 'resume' ? m.status === 2 : true)),
                  )
                  .map((a) => (
                    <Button
                      key={a}
                      disabled={busy}
                      onClick={() => confirm({ action: a, version: m.version })}
                    >
                      {a === 'revoke' && m.status === 4 ? 'Revoke invitation' : a}
                    </Button>
                  ))}
              </div>
            )}
            <details>
              <summary>Audit history</summary>
              {detail.data?.history.map((e, i) => (
                <p key={i}>
                  {when(e.atUtc)} · {e.action}
                </p>
              ))}
            </details>
          </Card>
        ))}
      <Card>
        <h2>Installation directory</h2>
        <div className="org-fields">
          <Field
            id="pc-search"
            label="Search installations"
            value={search}
            onChange={(e) => find(e.target.value)}
          />
          <Select label="Installation status" value={status} onChange={(e) => filter(+e.target.value)}>
            {machineStates.map((s, i) => (
              <option value={i} key={s}>
                {s}
              </option>
            ))}
          </Select>
        </div>
        {list.isLoading ? (
          <Skeleton />
        ) : !items ? (
          <p>Directory unavailable</p>
        ) : !items.length ? (
          <p>No matching installations</p>
        ) : (
          items.map((r) => (
            <button key={r.id} className="org-row" onClick={() => focus(r.id)}>
              <b>{r.name}</b>
              <span>{site(r.branchId)?.name}</span>
              <span>
                {r.deadline && Date.parse(r.deadline) <= now ? 'Invitation expired' : machineStates[r.status]}{' '}
                ›
              </span>
            </button>
          ))
        )}
      </Card>
    </div>
  )
}
