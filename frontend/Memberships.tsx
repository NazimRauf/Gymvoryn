import { useState, type FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { motion } from 'motion/react'
import { Button, Card, Dialog, Skeleton, Status } from './ui'
import type { Session } from './client'
type Plan = {
  code: string
  name: string
  terms: string
  unit: string
  duration: number
  price: number
  joining: number
  currency: string
  active: boolean
  future: boolean
  renewable: boolean
  freezeDays: number
  extend: boolean
  opens: number
  closes: number
  reminderDays: number
  visits?: number
  settlement?: { minimumPaid: number; creditAllowance: number; graceDays: number; dueDays: number }
  requireSettlement: boolean
  version: number
}
type Log = {
  operation: string
  version: number
  plan: Plan
  action: string
  at: string
  reason?: string
  actor: string
}
type Data = {
  hasAgreement: boolean
  today: string
  plans: Log[]
  history: Log[]
  version: number
  total: number
  counts: Record<string, number>
  packages: Record<string, number>
  renewals: number
  lastDay: number
  week: number
  month: number
  periods: {
    member: string
    term: { id: string; plan: Plan; start: string; end: string; joining: number; discount: number }
    days: number
    status: string
    remind: boolean
    eligibility?: { reason: string }
  }[]
}
const root = 'gym/memberships'
function endDate(start: string, p: Plan) {
  const date = new Date(start + 'T00:00Z')
  if (p.unit === 'month' || p.unit === 'year') {
    const day = date.getUTCDate()
    date.setUTCDate(1)
    date.setUTCMonth(date.getUTCMonth() + p.duration * (p.unit === 'year' ? 12 : 1))
    const last = new Date(date)
    last.setUTCMonth(last.getUTCMonth() + 1, 0)
    date.setUTCDate(Math.min(day, last.getUTCDate()))
  } else date.setUTCDate(date.getUTCDate() + p.duration * (p.unit === 'week' ? 7 : 1))
  return date.toISOString().slice(0, 10)
}
export default function Memberships({
  session,
  branch,
  permissions,
  owner,
  member,
}: {
  session: Session
  branch: string
  permissions: string[]
  owner?: boolean
  member?: string
}) {
  const cache = useQueryClient()
  const [page, go] = useState(1),
    [edit, set] = useState<Plan>(),
    [command, review] = useState<{ description: string; body: object }>(),
    [busy, wait] = useState(false),
    [message, note] = useState('')
  const path = root + '?branch=' + branch + '&page=' + page + (member ? '&member=' + member : '')
  const q = useQuery({
    queryKey: ['terms', path],
    queryFn: ({ signal }) => session.organization<Data>(path, undefined, signal),
    enabled: !!branch,
    retry: false,
  })
  if (!branch) return <p>Select an authorized branch.</p>
  if (!q.data) return q.isError ? <p>Membership details unavailable</p> : <Skeleton />
  const data = q.data
  const can = (action: string) => permissions.includes('memberships.' + action)
  const plans = data.plans.filter(
    (item, i) => data.plans.findIndex((x) => x.plan.code === item.plan.code) === i,
  )
  const ask = (description: string, action: string, values: object) =>
    review({
      description,
      body: { operation: crypto.randomUUID(), branch, member, expected: data.version, action, ...values },
    })
  async function save() {
    if (!command || busy) return
    wait(true)
    try {
      await session.organization(root, command.body)
      set(undefined)
      await Promise.all(['terms', 'finance'].map((key) => cache.invalidateQueries({ queryKey: [key] })))
      note('Membership change saved')
      review(undefined)
    } catch {
      note('Change declined or unconfirmed. Refresh and check the version, dates and permissions.')
      review(undefined)
      await q.refetch()
    } finally {
      wait(false)
    }
  }
  const input = (label: string, key: string, value: string | number = '', type = 'text') => (
    <label>
      {label}
      <input
        name={key}
        type={type}
        defaultValue={value}
        required
        min={type === 'number' ? 0 : undefined}
        step={type === 'number' ? '0.01' : undefined}
      />
    </label>
  )
  function packageForm(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const f = new FormData(e.currentTarget)
    const num = (key: string) => Number(f.get(key))
    const plan = {
      ...Object.fromEntries(f),
      code: edit?.code ?? String(f.get('code')).trim().toUpperCase(),
      version: (edit?.version ?? 0) + 1,
      branch,
      price: num('price'),
      joining: num('joining'),
      duration: num('duration'),
      opens: num('opens'),
      closes: num('closes'),
      freezeDays: num('freezeDays'),
      reminderDays: num('reminderDays'),
      active: f.has('active'),
      renewable: f.has('renewable'),
      future: f.has('future'),
      extend: f.has('extend'),
      settlement: {
        minimumPaid: f.get('minimumPaid'),
        creditAllowance: f.get('creditAllowance'),
        graceDays: num('graceDays'),
        dueDays: num('dueDays'),
      },
      requireSettlement: f.has('requireSettlement'),
      visits: num('visits') || null,
    }
    ask('Publish ' + plan.code + ' version ' + plan.version + ' for this branch?', 'package', {
      expected: plan.version - 1,
      plan,
    })
  }
  const changes = data.version > 0
  return (
    <motion.section className="org commercial" initial={{ opacity: 0 }} animate={{ opacity: 1 }}>
      <Card>
        <div className="eyebrow">{member ? 'Member agreement' : 'Branch overview'}</div>
        <h2>{member ? 'Membership history' : 'Expiration dashboard'}</h2>
        <p>Business date {data.today} · End dates are exclusive. Fees are contractual only.</p>
        {message && <p role="status">{message}</p>}
        {!member && (
          <>
            <div className="org-stats">
              {['Active', 'Scheduled', 'Frozen', 'Expired'].map((s) => (
                <div key={s}>
                  {s}
                  <strong>{data.counts[s] ?? 0}</strong>
                </div>
              ))}
            </div>
            <p>
              Last valid day today {data.lastDay} · Within 7 days {data.week} · Within 30 days {data.month} ·
              Renewals in 30 days {data.renewals}
            </p>
            {Object.entries(data.packages).map(([name, n]) => (
              <Status key={name}>
                {name} · {n}
              </Status>
            ))}
            <h2>Membership packages</h2>
            {!plans.length && <p>No packages at this branch</p>}
            {plans.map(({ plan: p }) => (
              <article key={p.code}>
                <h3>
                  {p.name} · {p.code}
                </h3>
                <p>
                  {p.duration} {p.unit} · {p.currency} {p.price} + joining {p.joining} ·{' '}
                  {p.active ? 'Available' : 'Inactive'}
                </p>
                {owner && <Button onClick={() => set(p)}>Edit {p.code}</Button>}
                <details>
                  <summary>Version history</summary>
                  {data.plans
                    .filter((x) => x.plan.code === p.code)
                    .map(({ operation, plan }) => (
                      <p key={operation}>
                        v{plan.version} · {plan.currency} {plan.price} · {plan.terms}
                      </p>
                    ))}
                </details>
              </article>
            ))}
            {owner && can('update') && (
              <form key={edit?.version + '-' + edit?.code} onSubmit={packageForm}>
                <h3>{edit ? 'Edit package' : 'Create package'}</h3>
                <div className="org-fields">
                  {!edit && input('Package code', 'code')}
                  {input('Package name', 'name', edit?.name)}
                  {input('Description and terms', 'terms', edit?.terms)}
                  {input('Duration', 'duration', edit?.duration ?? 1, 'number')}
                  <label>
                    Unit
                    <select name="unit" defaultValue={edit?.unit ?? 'month'}>
                      {['day', 'week', 'month', 'year'].map((u) => (
                        <option key={u}>{u}</option>
                      ))}
                    </select>
                  </label>
                  {input('Price', 'price', edit?.price, 'number')}
                  {input('Joining fee', 'joining', edit?.joining, 'number')}
                  {input('Currency', 'currency', edit?.currency ?? 'PKR')}
                  {input('Maximum freeze days', 'freezeDays', edit?.freezeDays ?? 0, 'number')}
                  {input('Reminder days', 'reminderDays', edit?.reminderDays ?? 0, 'number')}
                  {input('Opening minute from midnight', 'opens', edit?.opens ?? 0, 'number')}
                  {input('Closing minute from midnight', 'closes', edit?.closes ?? 1440, 'number')}
                  {input('Payment due days from start', 'dueDays', edit?.settlement?.dueDays ?? 0, 'number')}
                  {input(
                    'Minimum verified installment (0 full)',
                    'minimumPaid',
                    edit?.settlement?.minimumPaid ?? 0,
                    'number',
                  )}
                  {input(
                    'Credit allowance',
                    'creditAllowance',
                    edit?.settlement?.creditAllowance ?? 0,
                    'number',
                  )}
                  {input('Payment grace days', 'graceDays', edit?.settlement?.graceDays ?? 0, 'number')}
                  {input('Visit cap (0 unlimited)', 'visits', edit?.visits ?? 0, 'number')}
                  {(['active', 'future', 'renewable', 'extend', 'requireSettlement'] as const).map((k, i) => (
                    <label key={k}>
                      <input type="checkbox" name={k} defaultChecked={edit?.[k] ?? i < 3} />
                      {
                        [
                          'Available',
                          'Allow future starts',
                          'Renewable',
                          'Extend for freezes',
                          'Require verified payment',
                        ][i]
                      }
                    </label>
                  ))}
                </div>
                <Button type="submit">Review package</Button>
                {edit && (
                  <Button type="button" onClick={() => set(undefined)}>
                    Discard edit
                  </Button>
                )}
              </form>
            )}
          </>
        )}
        {member && can(changes ? 'update' : 'create') && plans.some((x) => x.plan.active) && (
          <form
            onSubmit={(e) => {
              e.preventDefault()
              const f = new FormData(e.currentTarget)
              const selected = plans.find((x) => x.operation === f.get('package'))!
              const p = selected.plan
              ask(
                p.name +
                  ' · ' +
                  p.terms +
                  ' · ' +
                  p.currency +
                  ' ' +
                  p.price +
                  ' · joining ' +
                  (data.hasAgreement ? 0 : p.joining) +
                  ' · discount ' +
                  (f.get('discount') ?? 0) +
                  ' · starts ' +
                  f.get('start') +
                  ' · exclusive end ' +
                  endDate(String(f.get('start')), p),
                changes ? 'renew' : 'assign',
                { package: selected.operation, start: f.get('start'), discount: Number(f.get('discount')) },
              )
            }}
          >
            <div className="org-fields">
              <label>
                Package
                <select name="package">
                  {plans
                    .filter((x) => x.plan.active)
                    .map((x) => (
                      <option key={x.operation} value={x.operation}>
                        {x.plan.name} · {x.plan.price} {x.plan.currency}
                      </option>
                    ))}
                </select>
              </label>
              {input('Starts', 'start', data.today, 'date')}
              {can('approve') && input('Approved discount', 'discount', 0, 'number')}
            </div>
            <Button type="submit">{changes ? 'Renew membership' : 'Assign membership'}</Button>
          </form>
        )}
        <h3>Membership periods</h3>
        {data.periods.map(({ term: t, status, days, remind, eligibility, member: id }) => (
          <article key={t.id}>
            <h3>
              {t.plan.name} · {status}
            </h3>
            <p>
              {!member && id.slice(0, 8)} {t.start} → {t.end} ·{' '}
              {status === 'Cancelled' ? 0 : Math.max(0, days)} days to end {remind && '· Reminder due'}
            </p>
            {member && (
              <>
                <p>
                  {t.plan.terms} · {t.plan.currency} {t.plan.price} + {t.joining} − {t.discount} · Branch
                  eligibility {eligibility?.reason}
                </p>
                {can('update') && !['Expired', 'Cancelled'].includes(status) && (
                  <form
                    onSubmit={(e) => {
                      e.preventDefault()
                      const f = new FormData(e.currentTarget)
                      const a = String(f.get('action'))
                      ask(a + ' · ' + t.plan.name + ' · ' + f.get('reason'), a, {
                        period: t.id,
                        reason: f.get('reason'),
                        until: a === 'freeze' ? f.get('until') : null,
                      })
                    }}
                  >
                    <div className="org-fields">
                      <label>
                        Change
                        <select name="action">
                          {status === 'Active' && <option value="freeze">Freeze</option>}
                          {['Frozen', 'Suspended'].includes(status) && <option value="resume">Resume</option>}
                          {can('approve') && status === 'Active' && <option value="suspend">Suspend</option>}
                          {can('approve') && <option value="cancel">Cancel</option>}
                        </select>
                      </label>
                      <label>
                        Freeze until
                        <input type="date" name="until" />
                      </label>
                      {input('Change reason', 'reason')}
                    </div>
                    <Button type="submit">Review status</Button>
                  </form>
                )}
              </>
            )}
          </article>
        ))}
        {member &&
          data.history.map((x) => (
            <p key={x.operation}>
              {x.at} · {x.action} · {x.reason} · v{x.version}
            </p>
          ))}
        <Button disabled={page === 1} onClick={() => go(page - 1)}>
          Previous terms
        </Button>
        <Button
          disabled={page * 20 >= Math.max(data.total, member ? data.version : 0)}
          onClick={() => go(page + 1)}
        >
          More terms
        </Button>
      </Card>
      {command && (
        <Dialog title="Review agreement" close={() => review(undefined)}>
          <p>{command.description}</p>
          <Button disabled={busy} onClick={save}>
            Confirm agreement
          </Button>
        </Dialog>
      )}
    </motion.section>
  )
}
