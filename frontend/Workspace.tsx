import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { useQuery, useQueries } from '@tanstack/react-query'
import { AnimatePresence, motion } from 'motion/react'
import {
  Activity,
  ArrowUpRight,
  BadgeCheck,
  Banknote,
  Bell,
  Building2,
  ChartColumn,
  Check,
  ChevronRight,
  CircleUserRound,
  ClipboardList,
  Cloud,
  CloudCog,
  CreditCard,
  Database,
  Dumbbell,
  Fingerprint,
  HardDrive,
  History,
  KeyRound,
  LayoutDashboard,
  Lock,
  LogOut,
  Menu as MenuIcon,
  PanelLeft,
  Palette,
  Receipt,
  RefreshCw,
  Settings,
  ShieldCheck,
  UserRoundCog,
  Users,
  Wallet,
  X,
} from 'lucide-react'
import type { LucideIcon } from 'lucide-react'
import { formatDate, regions, defaults, type Locale } from './region'
import {
  ApiError,
  safeError,
  type Session,
  type User,
  type Branch,
  type Staff,
  type EventItem,
} from './client'
import {
  Brand,
  Button,
  Card,
  Confirm,
  Dialog,
  Empty,
  Field,
  Menu,
  Notice,
  Select,
  Skeleton,
  Status,
  Table,
  Tabs,
  Theme,
  Toast,
  Tooltip,
} from './ui'

import Billing, { Commercial } from './Billing'
import { lazy, Suspense } from 'react'
const DeviceActivity = lazy(() => import('./Activity'))
const DeviceCenter = lazy(() => import('./DeviceCenter'))
const DevicePolicies = lazy(() => import('./DevicePolicies'))
const AccessCenter = lazy(() => import('./AccessCenter'))
const Operations = lazy(() => import('./Operations'))
import Finance from './Finance'
import Memberships from './Memberships'
import Members, { MemberStats } from './Members'
import Licenses from './Licenses'
import SyncCenter from './SyncCenter'
import { BackupCenter } from './BackupCenter'
import BusinessReports from './BusinessReports'
import { Organizations, Totals } from './Organizations'
type Link = [string, string, string, LucideIcon]
const gym: Link[] = [
  ['dashboard', 'Dashboard', 'dashboard.view', LayoutDashboard],
  ['branches', 'Branches', 'branches.view', Building2],
  ['members', 'Members', 'members.view', Users],
  ['memberships', 'Memberships', 'memberships.view', CreditCard],
  ['attendance', 'Attendance', 'attendance.view', ClipboardList],
  ['devices', 'Biometric devices', 'devices.view', Fingerprint],
  ['trainers', 'Trainers', 'users.view', Dumbbell],
  ['finance', 'Finance', 'finance.view', Wallet],
  ['expenses', 'Expenses', 'expenses.view', Receipt],
  ['reports', 'Reports', 'reports.view', ChartColumn],
  ['users', 'Staff & permissions', 'users.view', UserRoundCog],
  ['licenses', 'Licenses', 'settings.view', KeyRound],
  ['subscription', 'Subscription', 'settings.view', CreditCard],
  ['sync', 'Synchronization', 'sync.view', RefreshCw],
  ['backup', 'Backup & restore', 'backup.view', HardDrive],
  ['settings', 'Settings', 'settings.view', Settings],
  ['appearance', 'Appearance', 'settings.view', Palette],
]
const platform: Link[] = [
  ['dashboard', 'Platform dashboard', 'dashboard.view', LayoutDashboard],
  ['tenants', 'Gyms & tenants', 'tenants.view', Building2],
  ['branches', 'Branches', 'tenants.view', Activity],
  ['plans', 'Subscription plans', 'billing.view', ClipboardList],
  ['subscriptions', 'Monthly & yearly plans', 'billing.view', CreditCard],
  ['licenses', 'Licenses', 'licensing.view', KeyRound],
  ['installations', 'Installations', 'installations.view', HardDrive],
  ['payments', 'Platform payments', 'billing.view', Banknote],
  ['sync', 'Sync monitoring', 'installations.view', CloudCog],
  ['backup', 'Backup monitoring', 'tenants.configure', Database],
  ['users', 'User administration', 'users.view', UserRoundCog],
  ['audit', 'Audit logs', 'audit.view', History],
  ['settings', 'Platform settings', 'settings.view', Settings],
  ['appearance', 'Appearance', 'settings.view', Palette],
]
const readable = (text: string) => text.replace(/([a-z])([A-Z])/g, '$1 $2').replaceAll('.', ' ')
const currentPage = () => location.hash.slice(2) || 'dashboard'
function PasswordDialog({ session, close }: { session: Session; close: () => void }) {
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const data = new FormData(e.currentTarget)
    const replacement = String(data.get('new'))
    if (replacement !== data.get('confirm')) return setError('Passwords do not match.')
    if (replacement.length < 15 || new Set(replacement).size < 5)
      return setError('Use at least 15 characters and five distinct characters.')
    setBusy(true)
    try {
      await session.change(String(data.get('current')), replacement)
    } catch (err) {
      setError(safeError(err))
    } finally {
      setBusy(false)
    }
  }
  return (
    <Dialog title="Change password" close={close}>
      <form onSubmit={submit}>
        <p>Changing your password signs you out on every device.</p>
        <Field
          id="current"
          name="current"
          type="password"
          required
          label="Current password"
          autoComplete="current-password"
        />
        <Field
          id="new"
          name="new"
          type="password"
          required
          label="New password"
          autoComplete="new-password"
          maxLength={128}
        />
        <Field
          id="confirm"
          name="confirm"
          type="password"
          required
          label="Confirm password"
          autoComplete="new-password"
        />
        <Notice text={error} />
        <Button className="wide primary" type="submit" busy={busy}>
          Change password & sign out
        </Button>
      </form>
    </Dialog>
  )
}
function LoadError({ error }: { error: unknown }) {
  return (
    <Empty
      title={error instanceof ApiError && error.status === 403 ? 'Access denied' : 'Unable to load data'}
    >
      <p>{safeError(error)}</p>
    </Empty>
  )
}
function Directory({ session, locale }: { session: Session; locale: Locale }) {
  const users = useQuery({
    queryKey: ['directory'],
    queryFn: ({ signal }) => session.read<Staff[]>('users', signal),
  })
  if (users.error) return <LoadError error={users.error} />
  return users.data ? (
    <Table
      headers={['Name', 'Login', 'Role', 'Status']}
      rows={users.data.map((u) => [
        u.name,
        u.login,
        readable(u.role),
        !u.active
          ? 'Inactive'
          : u.lockedUntil && new Date(u.lockedUntil) > new Date()
            ? 'Locked until ' + formatDate(u.lockedUntil, locale)
            : 'Active',
      ])}
    />
  ) : (
    <Skeleton />
  )
}
function Metric({ icon: Icon, label, value }: { icon: LucideIcon; label: string; value: string | number }) {
  return (
    <Card className="metric">
      <div className="badge">
        <Icon size={21} />
      </div>
      <div>
        <small>{label}</small>
        <strong>{value}</strong>
      </div>
    </Card>
  )
}
function ActivityList({ items, locale }: { items: EventItem[]; locale: Locale }) {
  if (!items.length) return <Empty title="No sign-in activity yet" />
  return (
    <ul className="activity">
      {items.slice(0, 5).map((item, index) => {
        const failed = /failed|locked/.test(item.action)
        return (
          <li key={index}>
            <div className={'event ' + (failed ? 'failed' : '')}>
              {failed ? <Lock size={17} /> : <Check size={17} />}
            </div>
            <div>
              <strong>
                {item.action === 'login.success' ? 'Successful sign-in' : readable(item.action)}
              </strong>
              <small>{formatDate(item.atUtc, locale)}</small>
            </div>
          </li>
        )
      })}
    </ul>
  )
}

export default function Workspace({
  session,
  user,
  expires,
  live,
}: {
  session: Session
  user: User
  expires: string
  live?: boolean
}) {
  const [page, go] = useState(currentPage)
  const [compact, collapse] = useState(false)
  const [drawer, open] = useState(false)
  const [branchId, setBranch] = useState('')
  const [modal, show] = useState('')
  const [toast, notify] = useState('')
  const [tab, setTab] = useState('Profile')
  const [locale, setLocale] = useState<Locale>('en-PK')
  const [isMobile, mobile] = useState(() => matchMedia('(max-width: 900px)').matches)
  const focus = useRef<HTMLElement>(null)
  const sidebar = useRef<HTMLElement>(null)
  const trigger = useRef<HTMLButtonElement>(null)
  const links = session.platform ? platform : gym
  const active = links.find(([path]) => path === page)
  const authorized = ([path, , key]: Link) =>
    user.permissions.includes(key) &&
    ((path !== 'subscription' && (path !== 'licenses' || session.platform)) ||
      (!session.local && user.role === 'GymOwner'))
  const account = page === 'account'
  const title = account
    ? 'My account'
    : !active
      ? 'Page not found'
      : !authorized(active)
        ? 'Access denied'
        : active[1]
  const available = links.filter(authorized)
  const start = available.find(([path]) => path === 'dashboard') ? 'dashboard' : 'account'
  const status = useQuery({
    queryKey: ['ready'],
    queryFn: ({ signal }) => session.health('ready', signal),
    refetchInterval: 30000,
  })
  const history = useQuery({
    queryKey: ['history'],
    queryFn: ({ signal }) => session.read<EventItem[]>('auth/history', signal),
  })
  const owner = !session.local && !session.platform && user.role === 'GymOwner'
  const catalog = useQuery({
    queryKey: ['organization', 'gym/branches'],
    queryFn: ({ signal }) =>
      session.organization<(Branch & { status: number })[]>('gym/branches', undefined, signal),
    enabled: owner && user.permissions.includes('branches.view'),
  })
  const preferences = useQuery({
    queryKey: ['organization', 'gym'],
    queryFn: ({ signal }) =>
      session.organization<{ gym: { defaultBranch: string | null } }>('gym', undefined, signal),
    enabled: owner && user.permissions.includes('settings.view'),
  })
  const branchIds = catalog.data?.filter((b) => b.status === 1).map((b) => b.id) ?? user.branches
  const branches = useQueries({
    queries: branchIds.map((id) => ({
      queryKey: ['branch', id],
      queryFn: ({ signal }: { signal: AbortSignal }) => session.read<Branch>(`branches/${id}`, signal),
      enabled: user.permissions.includes('branches.view'),
    })),
  })
  const preferred = preferences.data?.gym.defaultBranch
  const selected = branchIds.includes(branchId)
    ? branchId
    : preferred && branchIds.includes(preferred)
      ? preferred
      : branchIds[0]
  const activeBranch = branches[branchIds.indexOf(selected)]?.data
  const role = readable(user.role)
  const notifications = [
    live === false ? 'API unavailable' : '',
    status.data === false ? 'Database not ready' : '',
    history.data?.some((e) => e.action === 'login.failed') ? 'Failed sign-in in recent activity' : '',
  ].filter(Boolean)
  useEffect(() => {
    const media = matchMedia('(max-width: 900px)')
    const resize = () => {
      mobile(media.matches)
      open(false)
    }
    const change = () => {
      go(currentPage())
      open(false)
    }
    media.addEventListener('change', resize)
    window.addEventListener('hashchange', change)
    return () => {
      media.removeEventListener('change', resize)
      window.removeEventListener('hashchange', change)
    }
  }, [])
  useEffect(() => {
    focus.current?.focus({ preventScroll: true })
    window.scrollTo(0, 0)
  }, [page])
  useEffect(() => {
    if (!drawer) return
    sidebar.current?.querySelector('button')?.focus()
    const button = trigger.current
    function escape(e: KeyboardEvent) {
      if (e.key === 'Escape') open(false)
    }
    window.addEventListener('keydown', escape)
    return () => {
      window.removeEventListener('keydown', escape)
      button?.focus()
    }
  }, [drawer])
  useEffect(() => {
    if (!toast) return
    const id = setTimeout(() => notify(''), 3500)
    return () => clearTimeout(id)
  }, [toast])
  const memberBranches = branchIds.map((id, k) => ({ id, name: branches[k]?.data?.name ?? id.slice(0, 8) }))
  const overview = (
    <>
      <section className="banner">
        <div className="eyebrow">
          {session.platform ? 'Platform console' : activeBranch?.name || 'Gym workspace'}
        </div>
        <h2>Welcome, {user.name.split(' ')[0]}</h2>
        <span>
          {role} <b>·</b> {formatDate(new Date().toISOString(), locale)} PKT
        </span>
      </section>
      {session.platform && user.permissions.includes('tenants.view') && <Totals session={session} />}
      <div className="metrics">
        <Metric icon={BadgeCheck} label="Account role" value={role} />
        <Metric icon={ShieldCheck} label="Permissions" value={user.permissions.length} />
        {session.platform ? (
          <Metric icon={History} label="Recent login events" value={history.data?.length ?? '—'} />
        ) : (
          <Metric icon={Building2} label="Authorized branches" value={branchIds.length} />
        )}
      </div>
      <div className="columns">
        <Card className="sessions">
          <div className="row">
            <h2>Sign-in activity</h2>
            <a href="#/account" onClick={() => setTab('Activity')}>
              View all <ArrowUpRight size={15} />
            </a>
          </div>
          {history.error ? (
            <LoadError error={history.error} />
          ) : history.data ? (
            <ActivityList items={history.data} locale={locale} />
          ) : (
            <Skeleton />
          )}
          <Button className="security" onClick={() => show('password')}>
            <Lock size={17} />
            Change password
            <ChevronRight size={16} />
          </Button>
        </Card>
        <Card>
          <div className="row">
            <h2>System status</h2>
            <Activity size={20} />
          </div>
          <dl>
            <div>
              <dt>
                <Cloud />
                {session.local ? 'Local' : 'Cloud'} API
              </dt>
              <dd>
                <Status good={live}>
                  {live === undefined ? 'Checking' : live ? 'Online' : 'Unavailable'}
                </Status>
              </dd>
            </div>
            <div>
              <dt>
                <Database />
                Database
              </dt>
              <dd>
                <Status good={status.data}>
                  {status.data === undefined ? 'Checking' : status.data ? 'Ready' : 'Not ready'}
                </Status>
              </dd>
            </div>
            <div>
              <dt>
                <ShieldCheck />
                Session
              </dt>
              <dd>
                <Status good>Active</Status>
              </dd>
            </div>
            <div>
              <dt>
                <RefreshCw />
                Sync
              </dt>
              <dd>
                {available.some(([path]) => path === 'sync') && !session.local ? (
                  <a href="#/sync">View status</a>
                ) : (
                  <Status>Unavailable</Status>
                )}
              </dd>
            </div>
            {!session.platform && (
              <>
                <div>
                  <dt>
                    <HardDrive />
                    Installation
                  </dt>
                  <dd>
                    <Status>Unverified</Status>
                  </dd>
                </div>
                <div>
                  <dt>
                    <Lock />
                    Offline login
                  </dt>
                  <dd>
                    <Status>Disabled</Status>
                  </dd>
                </div>
              </>
            )}
          </dl>
        </Card>
      </div>
      <Card className="coming">
        <ChartColumn />
        <div>
          <strong>{session.platform ? 'Platform analytics' : 'Gym business reports'}</strong>
          <p>{session.platform ? 'Platform analytics require platform reporting access.' : 'Review membership, attendance and authorized financial activity.'}</p>
          {!session.platform && user.permissions.includes('reports.view') && <a href="#/reports">Open branch reports</a>}
        </div>
      </Card>
    </>
  )
  const profile = (
    <>
      <Tabs items={['Profile', 'Permissions', 'Activity']} value={tab} onSelect={setTab} />
      {tab === 'Profile' ? (
        <Card>
          <h2>{user.name}</h2>
          <p>
            {role} · Session expires {formatDate(expires, locale)} PKT
          </p>
          <Button className="primary" onClick={() => show('password')}>
            Change password
          </Button>
          <h3 lang={locale} dir={regions[locale].direction}>
            {regions[locale].heading}
          </h3>
          <Select
            label="Regional format"
            value={locale}
            onChange={(e) => setLocale(e.target.value as Locale)}
          >
            {Object.entries(regions).map(([key, r]) => (
              <option key={key} value={key}>
                {r.language}
              </option>
            ))}
          </Select>
          <p>
            {formatDate(expires, locale)} · Asia/Karachi · {defaults.currency}
          </p>
        </Card>
      ) : tab === 'Permissions' ? (
        <Table headers={['Permission']} rows={user.permissions.map((p) => [p])} />
      ) : history.error ? (
        <LoadError error={history.error} />
      ) : history.data ? (
        <Table
          headers={['Event', 'Time (PKT)']}
          rows={history.data.map((e) => [readable(e.action), formatDate(e.atUtc, locale)])}
        />
      ) : (
        <Skeleton />
      )}
    </>
  )
  const content = account ? (
    profile
  ) : !active || !authorized(active) ? (
    <Empty title={title}>
      <a href={'#/' + start}>Return to workspace</a>
    </Empty>
  ) : page === 'dashboard' ? (
    <>
      {session.platform && user.permissions.includes('billing.view') && <Commercial session={session} />}
      {!session.platform && !session.local && user.permissions.includes('members.view') && (
        <MemberStats session={session} branches={memberBranches} />
      )}
      {overview}
    </>
  ) : page === 'appearance' ? (
    <Theme session={session} branch={selected} page />
  ) : (page === 'devices' || page === 'attendance') && !session.platform ? (
    <Suspense fallback={<p>Loading catalog…</p>}>
      {page === 'devices' && <DeviceCenter />}
      {page === 'devices' && !session.local && user.permissions.includes('devices.configure') &&
        <><DevicePolicies key={'policies'+selected} session={session} branch={selected ?? ''} owner={user.role==='GymOwner'} />
        <AccessCenter key={selected} session={session} branch={selected ?? ''} owner={user.role==='GymOwner'} /></>}
      {!session.local && <DeviceActivity key={page + selected} session={session} branch={selected ?? ''} devices={page === 'devices'} permissions={user.permissions} />}
    </Suspense>
  ) : page === 'expenses' && !session.platform && !session.local ? (
    <Suspense fallback={<p>Loading operations…</p>}>
      <Operations
        key={selected}
        session={session}
        actor={user.userId}
        expenses
        branch={selected ?? ''}
        name={activeBranch?.name ?? selected ?? ''}
        permissions={user.permissions}
      />
    </Suspense>
  ) : page === 'finance' && !session.platform && !session.local ? (
    <>
      <Finance
        key={selected}
        session={session}
        branch={selected ?? ''}
        branchName={activeBranch?.name ?? selected ?? ''}
        permissions={user.permissions}
      />
      {user.permissions.some((x) => ['finance.open', 'finance.accounts', 'finance.reports'].includes(x)) && (
        <Suspense fallback={<p>Loading operations…</p>}>
          <Operations
            key={selected}
            session={session}
            actor={user.userId}
            branch={selected ?? ''}
            name={activeBranch?.name ?? selected ?? ''}
            permissions={user.permissions}
          />
        </Suspense>
      )}
    </>
  ) : page === 'memberships' && !session.platform && !session.local ? (
    <Memberships
      key={selected}
      session={session}
      branch={selected ?? ''}
      permissions={user.permissions}
      owner={user.role === 'GymOwner'}
    />
  ) : page === 'members' && !session.platform && !session.local ? (
    <Members
      session={session}
      permissions={user.permissions}
      selected={selected ?? ''}
      branches={memberBranches}
    />
  ) : page === 'reports' && !session.platform && !session.local && user.permissions.includes('reports.view') ? (
    <BusinessReports key={selected} session={session} branch={selected??''} branches={memberBranches} permissions={user.permissions} locale={locale}/>
  ) : page === 'licenses' ? (
    session.platform ? (
      <Organizations key={page} session={session} user={user} branches={false} licensing />
    ) : (
      <Licenses session={session} />
    )
  ) : ['plans', 'subscriptions', 'payments', 'subscription'].includes(page) ? (
    <Billing key={page} session={session} page={page} permissions={user.permissions} />
  ) : !session.local && page === 'sync' ? (
    session.platform ? (
      <Organizations key={page} session={session} user={user} branches={false} monitoring />
    ) : (
      <SyncCenter session={session} />
    )
  ) : page === 'backup' && session.platform && user.permissions.includes('tenants.configure') ? (
    <Organizations key={page} session={session} user={user} branches={false} backup />
  ) : page === 'backup' && !session.platform && user.permissions.includes('backup.view') ? (
    <BackupCenter key={selected} session={session} branch={selected??''} permissions={user.permissions}/>
  ) : session.platform && page === 'installations' ? (
    <Organizations key={page} session={session} user={user} branches={false} installations />
  ) : !session.local && (page === 'branches' || page === (session.platform ? 'tenants' : 'settings')) ? (
    <Organizations key={page} session={session} user={user} branches={page === 'branches'} />
  ) : page === 'users' && !session.local ? (
    <Directory session={session} locale={locale} />
  ) : (
    <Empty title={title + ' is coming soon'}>
      <p>This module is not available yet.</p>
      <a href={'#/' + start}>Return to workspace</a>
    </Empty>
  )
  return (
    <div className={'workspace ' + (!isMobile && compact ? 'compact ' : '') + (drawer ? 'opened' : '')}>
      {drawer && (
        <button className="scrim" aria-label="Close navigation" onClick={() => open(false)} tabIndex={-1} />
      )}
      <aside ref={sidebar} inert={isMobile && !drawer}>
        <div className="row">
          <Brand />
          {isMobile && (
            <Button aria-label="Close sidebar" onClick={() => open(false)}>
              <X />
            </Button>
          )}
        </div>
        <small>{session.platform ? 'PLATFORM' : 'WORKSPACE'}</small>
        <nav aria-label="Primary">
          {available.map(([path, label, , Icon]) => (
            <a
              key={path}
              aria-label={!isMobile && compact ? label : undefined}
              title={label}
              href={'#/' + path}
              aria-current={page === path ? 'page' : undefined}
              onClick={() => open(false)}
            >
              <Icon size={18} />
              <span>{label}</span>
              {![
                'dashboard',
                'users',
                'tenants',
                'branches',
                'plans',
                'subscriptions',
                'payments',
                'subscription',
                'devices',
                'attendance',
                'expenses',
                'finance',
                'memberships',
                'members',
                'licenses',
                ...(!session.local ? ['sync'] : []),
                ...(session.platform ? ['installations'] : ['settings']),
              ].includes(path) && <span className="soon">Soon</span>}
            </a>
          ))}
        </nav>
        <Button
          className="logout"
          aria-label="Sign out"
          onClick={() => {
            open(false)
            show('logout')
          }}
        >
          <LogOut size={18} />
          <span>Sign out</span>
        </Button>
      </aside>
      <div className="surface" inert={drawer}>
        <a
          className="skip"
          href="#content"
          onClick={(e) => {
            e.preventDefault()
            focus.current?.focus()
          }}
        >
          Skip to content
        </a>
        <header className="top">
          <button
            className="icon"
            ref={trigger}
            aria-expanded={isMobile ? drawer : !compact}
            aria-label="Toggle navigation"
            onClick={() => (isMobile ? open(!drawer) : collapse(!compact))}
          >
            {isMobile ? <MenuIcon /> : <PanelLeft />}
          </button>
          <div className="crumb">
            {session.platform ? 'Platform' : 'Workspace'} <ChevronRight size={15} />
          </div>
          <h1>{title}</h1>
          {!session.platform && selected && (
            <Select
              label="Branch"
              value={selected}
              onChange={(e) => {
                setBranch(e.target.value)
                notify('Branch selection updated')
              }}
            >
              {branchIds.map((id, k) => (
                <option key={id} value={id}>
                  {branches[k]?.data?.name || 'Branch ' + id.slice(0, 8)}
                </option>
              ))}
            </Select>
          )}
          {page !== 'appearance' && <Theme session={session} branch={selected} />}
          <Menu
            label="Notifications"
            trigger={
              <>
                <Bell size={19} />
                {notifications.length > 0 && <i />}
              </>
            }
          >
            <small>Notifications</small>
            {notifications.length ? notifications.map((n) => <p key={n}>{n}</p>) : <p>No current alerts</p>}
          </Menu>
          <Menu
            label="Profile menu"
            trigger={<span className="avatar">{user.name.slice(0, 1).toUpperCase()}</span>}
          >
            <small>{user.name}</small>
            <a href="#/account" onClick={() => setTab('Profile')}>
              <CircleUserRound size={16} />
              My account
            </a>
            <Button onClick={() => show('password')}>
              <Lock size={16} />
              Change password
            </Button>
            <Button onClick={() => show('logout')}>
              <LogOut size={16} />
              Sign out
            </Button>
          </Menu>
        </header>
        <motion.main
          key={page}
          ref={focus}
          tabIndex={-1}
          id="content"
          initial={{ opacity: 0, y: 8 }}
          animate={{ opacity: 1, y: 0 }}
        >
          {content}
        </motion.main>
        <footer>
          <Tooltip text="The API revalidates each request">
            <Status good>Authenticated</Status>
          </Tooltip>
          <span>Gymvoryn</span>
        </footer>
      </div>
      <AnimatePresence>
        {modal === 'logout' && (
          <Confirm
            text="Your private workspace will be cleared from this browser."
            close={() => show('')}
            accept={() => {
              location.hash = ''
              show('')
              void session.logout()
            }}
          />
        )}
        {modal === 'password' && <PasswordDialog session={session} close={() => show('')} />}
      </AnimatePresence>
      <Toast message={toast} close={() => notify('')} />
    </div>
  )
}
