import { useState, type FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import type { Session } from './client'
import { Card, Button, Status, Skeleton, Dialog } from './ui'

type Plan = {
  code: string
  version: number
  name: string
  description: string
  currency: string
  monthly: number
  yearly: number
  trialDays: number
  branches: number
  installations: number
  devices: number
  staff: number
  members: number
  features: string[]
  active: boolean
}
type Period = { plan: Plan; start: string; end: string; terms: { annual: boolean } }
type Payment = {
  action: string
  key: string
  invoice: string
  payment: string
  reference: string
  date: string
  amount: number
  method: string
}
type Account = {
  tenant: string
  customer: string
  version: number
  status: string
  current?: Period
  next?: Period
  history: { request: Payment; at: string }[]
  invoices: {
    invoice: {
      id: string
      customer: string
      number: string
      issued: string
      due: string
      period: Period
      line: { price: number; discount: number; tax: number; total: number }
    }
    paid: number
    pending: number
    credits: number
    due: number
    status: string
  }[]
}
type Summary = {
  gyms: number
  active: number
  trials: number
  monthly: number
  yearly: number
  expiring: number
  overdue: number
  cancelled: number
  planDistribution: {code:string;version:number;name:string;total:number;active:number;trial:number}[]
  currencies: { currency: string; mrr: number; arr: number; collected: number; outstanding: number }[]
}
const limits = ['branches', 'installations', 'devices', 'staff', 'members'] as const
function Benefits({ plan }: { plan: Plan }) {
  return (
    <>
      <p>{plan.features.join(' · ')}</p>
      <div className="org-stats">
        {limits.map((k) => (
          <div key={k}>
            {k}
            <strong>{plan[k]}</strong>
          </div>
        ))}
      </div>
    </>
  )
}
const money = (value: number, code: string) =>
  code + ' ' + value.toLocaleString('en-PK', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
export function Commercial({ session }: { session: Session }) {
  const { data: s, isError } = useQuery({
    queryKey: ['commercial', 'summary'],
    queryFn: ({ signal }) => session.organization<Summary>('billing/summary', undefined, signal),
    retry: false,
  })
  if (!s) return isError ? <p>Commercial summary unavailable</p> : <Skeleton />
  return (
    <div className="org">
      <Card>
        <div className="eyebrow">Commercial dashboard</div>
        <div className="org-stats">
          {Object.entries({
            'Registered gyms': s.gyms,
            'Active paid': s.active,
            Trials: s.trials,
            Monthly: s.monthly,
            Yearly: s.yearly,
            'Expires in 30 days': s.expiring,
            Overdue: s.overdue,
            Cancelled: s.cancelled,
          }).map(([k, v]) => (
            <div key={k}>
              {k}
              <strong>{v}</strong>
            </div>
          ))}
        </div>
        {s.currencies.map((row) => (
          <div key={row.currency} className="org-fields">
            {Object.entries({
              'Estimated MRR': row.mrr,
              'Estimated ARR': row.arr,
              'Net collected': row.collected,
              Outstanding: row.outstanding,
            }).map(([k, v]) => (
              <div key={k}>
                {k}
                <strong> {money(v, row.currency)}</strong>
              </div>
            ))}
          </div>
        ))}
        <h3>Subscription plan distribution</h3>
        {s.planDistribution.length?<div className="table-scroll"><table><caption>Platform SaaS subscriptions by stored plan version</caption>
          <thead><tr><th scope="col">Plan version</th><th scope="col">Total</th><th scope="col">Active</th><th scope="col">Trial</th></tr></thead>
          <tbody>{s.planDistribution.map(row=><tr key={`${row.code}@${row.version}`}><th scope="row">{row.name} · {row.code}@v{row.version}</th>
            <td>{row.total.toLocaleString()}</td><td>{row.active.toLocaleString()}</td><td>{row.trial.toLocaleString()}</td></tr>)}</tbody>
        </table></div>:<p>No plan distribution data is available.</p>}
      </Card>
    </div>
  )
}
export default function Billing({
  session,
  page,
  permissions,
}: {
  session: Session
  page: string
  permissions: string[]
}) {
  const write = session.platform && permissions.includes('billing.configure')
  const approve = write && permissions.includes('billing.approve')
  const catalog = page === 'plans'
  const [index, go] = useState(1),
    [search, find] = useState(''),
    [status, filter] = useState(''),
    [from, since] = useState(''),
    [to, until] = useState('')
  const [edit, choose] = useState<Plan | null>(),
    [message, say] = useState(''),
    [busy, setBusy] = useState(false)
  const [command, ask] = useState<{ path: string; body: object; title: string }>()
  const cache = useQueryClient()
  const path =
    'billing/accounts?page=' +
    index +
    '&search=' +
    encodeURIComponent(search) +
    '&status=' +
    status +
    (page === 'payments' ? '&invoices=true' + (from ? '&from=' + from : '') + (to ? '&to=' + to : '') : '')
  const plans = useQuery({
    queryKey: ['commercial', 'plans'],
    queryFn: ({ signal }) => session.organization<Plan[]>('billing/plans', undefined, signal),
    enabled: session.platform,
    retry: false,
  })
  const latest = (plans.data ?? []).filter((p, i, all) => all.findIndex((v) => v.code === p.code) === i)
  const accounts = useQuery({
    queryKey: ['commercial', path],
    queryFn: async ({ signal }) =>
      session.platform
        ? session.organization<{ items: Account[]; total: number }>(path, undefined, signal)
        : { items: [await session.organization<Account>('gym/subscription', undefined, signal)], total: 1 },
    enabled: !catalog,
    retry: false,
  })
  async function save() {
    if (!command || busy) return
    setBusy(true)
    try {
      await session.organization(command.path, command.body)
      choose(undefined)
      say('Saved successfully')
    } catch {
      say('Could not confirm this change. Check current history, amounts and references before retrying.')
    } finally {
      ask(undefined)
      await cache.invalidateQueries({ queryKey: ['commercial'] })
      setBusy(false)
    }
  }
  const field = (label: string, name: string, value?: string | number, type = 'number', required = true) => (
    <label>
      {label}
      <input
        name={name}
        type={type}
        required={required}
        min={type === 'number' ? 0 : undefined}
        step={type === 'number' ? '0.01' : undefined}
        defaultValue={value}
      />
    </label>
  )
  function values(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    return Object.fromEntries(Array.from(new FormData(e.currentTarget), ([k, v]) => [k, String(v).trim()]))
  }
  function planForm(e: FormEvent<HTMLFormElement>) {
    const v = values(e)
    const body = {
      ...v,
      code: v.code.toUpperCase(),
      currency: v.currency.toUpperCase(),
      active: v.active === 'on',
      version: (edit?.version ?? 0) + 1,
      features: v.features
        .split(',')
        .map((f) => f.trim())
        .filter(Boolean),
      ...Object.fromEntries(['monthly', 'yearly', 'trialDays', ...limits].map((k) => [k, Number(v[k])])),
    }
    ask({ title: 'Publish plan version', path: 'billing/plans', body })
  }
  return (
    <div className="org commercial">
      {message && <p role="status">{message}</p>}
      {catalog ? (
        <>
          <Card>
            <div className="row">
              <h2>Plan comparison</h2>
              {write && (
                <Button className="primary" onClick={() => choose(null)}>
                  Create plan
                </Button>
              )}
            </div>
            {edit !== undefined && (
              <form key={edit?.code ?? 'new'} onSubmit={planForm}>
                <div className="org-fields">
                  <label>
                    Plan code
                    <input name="code" required readOnly={!!edit} defaultValue={edit?.code} />
                  </label>
                  {field('Plan name', 'name', edit?.name, 'text')}
                  {field('Description', 'description', edit?.description, 'text')}
                  {field('Currency', 'currency', edit?.currency ?? 'PKR', 'text')}
                  {field('Monthly price', 'monthly', edit?.monthly)}
                  {field('Yearly price', 'yearly', edit?.yearly)}
                  {field('Trial days (0 disables)', 'trialDays', edit?.trialDays)}
                  {limits.map((k) => (
                    <div key={k}>{field(k + ' limit', k, edit?.[k])}</div>
                  ))}
                  {field('Features, comma separated', 'features', edit?.features.join(', '), 'text', false)}
                  <label>
                    <input type="checkbox" name="active" defaultChecked={edit?.active ?? true} /> Active
                  </label>
                </div>
                <Button type="submit">Review plan</Button>
              </form>
            )}
          </Card>
          {plans.isError ? (
            <p>Plans unavailable</p>
          ) : plans.isLoading ? (
            <Skeleton />
          ) : !latest.length ? (
            <p>No plans published</p>
          ) : (
            latest.map((p) => (
              <Card key={p.code}>
                <div className="row">
                  <h3>{p.name}</h3>
                  <Status>{p.active ? 'Active' : 'Inactive'}</Status>
                </div>
                <p>
                  {p.code} · v{p.version} · {p.description}
                </p>
                <strong>
                  {money(p.monthly, p.currency)} monthly · {money(p.yearly, p.currency)} yearly
                </strong>
                <p>{p.trialDays} trial days</p>
                <Benefits plan={p} />
                {write && (
                  <Button
                    onClick={() => {
                      choose(p)
                      window.scrollTo(0, 0)
                    }}
                  >
                    Edit plan
                  </Button>
                )}
              </Card>
            ))
          )}
        </>
      ) : (
        <>
          {session.platform && (
            <Card>
              <h2>{page === 'payments' ? 'Billing center' : 'Subscription center'}</h2>
              <div className="org-fields">
                <label>
                  Gym or invoice
                  <input
                    type="search"
                    value={search}
                    onChange={(e) => {
                      find(e.target.value)
                      go(1)
                    }}
                  />
                </label>
                <label>
                  Subscription status
                  <select
                    value={status}
                    onChange={(e) => {
                      filter(e.target.value)
                      go(1)
                    }}
                  >
                    <option value="">All statuses</option>
                    {[
                      'Unassigned',
                      'Trial',
                      'Active',
                      'Upcoming',
                      'Pending',
                      'PastDue',
                      'GracePeriod',
                      'Expired',
                      'Suspended',
                      'Cancelled',
                    ].map((x) => (
                      <option key={x}>{x}</option>
                    ))}
                  </select>
                </label>
                {page === 'payments' && (
                  <>
                    <label>
                      Issued from
                      <input
                        type="date"
                        value={from}
                        onChange={(e) => {
                          since(e.target.value)
                          go(1)
                        }}
                      />
                    </label>
                    <label>
                      Issued through
                      <input
                        type="date"
                        value={to}
                        onChange={(e) => {
                          until(e.target.value)
                          go(1)
                        }}
                      />
                    </label>
                  </>
                )}
              </div>
              <div className="row">
                <Button disabled={index === 1} onClick={() => go(index - 1)}>
                  Previous
                </Button>
                Page {index}
                <Button disabled={index * 10 >= (accounts.data?.total ?? 0)} onClick={() => go(index + 1)}>
                  Next
                </Button>
              </div>
            </Card>
          )}
          {accounts.isLoading ? (
            <Skeleton />
          ) : accounts.isError ? (
            <p role="alert">Subscription unavailable</p>
          ) : !accounts.data?.items.length ? (
            <p>No matching gyms</p>
          ) : (
            accounts.data.items.map((a) => {
              const current = a.current
              const send = (action: string, extra: object = {}, detail = '') =>
                ask({
                  path: 'billing/accounts/' + a.tenant,
                  title: action + ' · ' + a.customer + detail,
                  body: { action, key: crypto.randomUUID(), expected: a.version, ...extra },
                })
              return (
                <Card key={a.tenant + a.version}>
                  <div className="row">
                    <h3>{a.customer}</h3>
                    <Status>{a.status}</Status>
                  </div>
                  {current && (
                    <>
                      <strong>
                        {current.plan.name} · {current.terms.annual ? 'Yearly' : 'Monthly'} · {current.start}{' '}
                        – {current.end} (exclusive)
                      </strong>
                      <Benefits plan={current.plan} />
                    </>
                  )}
                  {a.next && (
                    <p>
                      Scheduled · {a.next.plan.name} from {a.next.start}
                    </p>
                  )}
                  {!session.platform && (
                    <p>
                      Contact your platform administrator to renew. Include your invoice number with any
                      payment inquiry.
                    </p>
                  )}

                  {write && page === 'subscriptions' && a.status !== 'Cancelled' && (
                    <>
                      <div className="row">
                        {current && (
                          <>
                            {a.status === 'Suspended' ? (
                              <Button onClick={() => send('resume')}>Resume</Button>
                            ) : (
                              <>
                                {!a.next && <Button onClick={() => send('renew')}>Issue renewal</Button>}
                                {['Active', 'Trial'].includes(a.status) && (
                                  <Button onClick={() => send('suspend')}>Suspend billing</Button>
                                )}
                              </>
                            )}
                            {!a.next && <Button onClick={() => send('cancel')}>Cancel subscription</Button>}
                          </>
                        )}
                      </div>
                      {a.status === 'Trial' && !a.next && (
                        <form onSubmit={(e) => send('extend', { days: Number(values(e).days) })}>
                          {field('Additional days', 'days')}
                          <Button type="submit">Extend trial</Button>
                        </form>
                      )}
                      {!a.next && a.status !== 'Suspended' && (
                        <details>
                          <summary>{current ? 'Change next period' : 'Assign subscription'}</summary>
                          <form
                            onSubmit={(e) => {
                              const v = values(e)
                              const p = latest.find((x) => x.code === v.code)
                              if (!p) return
                              send(current ? 'change' : v.trial ? 'trial' : 'assign', {
                                terms: {
                                  code: p.code,
                                  version: p.version,
                                  annual: v.period === 'Yearly',
                                  grace: +v.grace,
                                  lead: +v.lead,
                                  auto: !!v.auto,
                                  custom: v.custom ? +v.custom : null,
                                  fixed: +v.fixed,
                                  percent: +v.percent,
                                  until: v.until || null,
                                  tax: +v.tax,
                                },
                              })
                            }}
                          >
                            <div className="org-fields">
                              <label>
                                Plan
                                <select name="code" required>
                                  <option value="">Select plan</option>
                                  {latest
                                    .filter((p) => p.active)
                                    .map((p) => (
                                      <option key={p.code} value={p.code}>
                                        {p.name} · v{p.version}
                                      </option>
                                    ))}
                                </select>
                              </label>
                              <label>
                                Cycle
                                <select name="period">
                                  <option>Monthly</option>
                                  <option>Yearly</option>
                                </select>
                              </label>
                              {field('Grace days', 'grace')}
                              {field('Invoice lead days', 'lead')}
                              {field('Custom price', 'custom', undefined, 'number', false)}
                              {field('Fixed discount', 'fixed', 0)}
                              {field('Percent discount', 'percent', 0)}
                              {field('Discount through', 'until', undefined, 'date', false)}
                              {field('Tax percent', 'tax', 0)}
                              {!current && (
                                <label>
                                  <input type="checkbox" name="trial" /> Start with trial
                                </label>
                              )}
                              <label>
                                <input type="checkbox" name="auto" /> Automatic invoices
                              </label>
                            </div>
                            <Button type="submit" className="primary">
                              Review subscription
                            </Button>
                          </form>
                        </details>
                      )}
                    </>
                  )}
                  {page !== 'subscriptions' &&
                    a.invoices
                      .filter((b) => (!from || b.invoice.issued >= from) && (!to || b.invoice.issued <= to))
                      .map((b) => {
                        const i = b.invoice,
                          currency = i.period.plan.currency
                        const cash = (n: number) => money(n, currency)
                        const payments = a.history.map((x) => x.request).filter((x) => x.invoice === i.id)
                        return (
                          <article key={i.id} className="bill">
                            <div className="row">
                              <strong>{i.number}</strong>
                              <Status>{b.status}</Status>
                            </div>
                            <p>
                              {i.customer} · Issued {i.issued} · Due {i.due}
                            </p>
                            <p>
                              {i.period.plan.name} · {i.period.start} – {i.period.end} · {cash(i.line.price)}
                            </p>
                            <p>
                              Discount {cash(i.line.discount)} · Tax {cash(i.line.tax)} · Total{' '}
                              {cash(i.line.total)}
                            </p>
                            <p>
                              Paid {cash(b.paid)} · Credits {cash(b.credits)} · Pending {cash(b.pending)}
                            </p>
                            <strong>Outstanding {cash(b.due)}</strong>
                            {payments
                              .filter((x) => x.action === 'record')
                              .map((p) => {
                                const verified = payments.some(
                                  (x) => x.payment === p.key && x.action === 'verify',
                                )
                                const rejected = payments.some(
                                  (x) => x.payment === p.key && x.action === 'reject',
                                )
                                return (
                                  <div key={p.key}>
                                    <p>
                                      {verified ? 'Receipt' : rejected ? 'Rejected' : 'Unverified'} ·{' '}
                                      {p.reference} · {p.method} · {p.date} · {cash(p.amount)}
                                    </p>
                                    {approve && !verified && !rejected && (
                                      <div className="row">
                                        {['verify', 'reject'].map((action) => (
                                          <Button
                                            key={action}
                                            onClick={() =>
                                              send(
                                                action,
                                                { invoice: i.id, payment: p.key },
                                                ' · ' + p.reference + ' · ' + cash(p.amount),
                                              )
                                            }
                                          >
                                            {action}
                                          </Button>
                                        ))}
                                      </div>
                                    )}
                                  </div>
                                )
                              })}
                            {payments
                              .filter((x) => ['refund', 'reverse', 'credit'].includes(x.action))
                              .map((p) => (
                                <p key={p.key}>
                                  {p.action} · {p.reference} · {cash(p.amount)}
                                </p>
                              ))}
                            <Button
                              onClick={(e) => {
                                const node = e.currentTarget.closest('article')
                                node?.classList.add('printing')
                                window.print()
                                node?.classList.remove('printing')
                              }}
                            >
                              Print invoice & receipts
                            </Button>
                            {write && (
                              <details>
                                <summary>Record payment or correction</summary>
                                <form
                                  onSubmit={(e) => {
                                    const v = values(e)
                                    send(v.kind, {
                                      invoice: i.id,
                                      amount: +v.amount,
                                      reference: v.reference,
                                      currency,
                                      method: v.method,
                                      date: v.date || null,
                                      payment: v.payment || null,
                                    })
                                  }}
                                >
                                  <div className="org-fields">
                                    <label>
                                      Entry type
                                      <select name="kind">
                                        <option value="record">Manual payment</option>
                                        {approve && (
                                          <>
                                            <option value="credit">Credit note</option>
                                            <option value="refund">Refund</option>
                                            <option value="reverse">Reverse payment</option>
                                          </>
                                        )}
                                      </select>
                                    </label>
                                    {field('Amount · ' + currency, 'amount')}
                                    {field('Unique reference', 'reference', undefined, 'text')}
                                    {field('Payment date', 'date', undefined, 'date', false)}
                                    {field('Method', 'method', undefined, 'text', false)}
                                    <label>
                                      Original payment for refund or reversal
                                      <select name="payment">
                                        <option value="">None</option>
                                        {payments
                                          .filter((p) => p.action === 'record')
                                          .map((p) => (
                                            <option key={p.key} value={p.key}>
                                              {p.reference}
                                            </option>
                                          ))}
                                      </select>
                                    </label>
                                  </div>
                                  <Button type="submit">Review transaction</Button>
                                </form>
                              </details>
                            )}
                          </article>
                        )
                      })}
                  {!!a.history.length && (
                    <details>
                      <summary>Account history</summary>
                      {a.history.map((x) => (
                        <p key={x.request.key}>
                          {x.at.slice(0, 10)} · {x.request.action} {x.request.reference}
                        </p>
                      ))}
                    </details>
                  )}
                </Card>
              )
            })
          )}
        </>
      )}
      {command && (
        <Dialog title={'Confirm ' + command.title} close={() => ask(undefined)}>
          <p>Review this permanent history entry before submitting.</p>
          <dl className="bill-review">
            {Object.entries(command.body)
              .filter(([k, v]) => !['key', 'expected', 'action'].includes(k) && v != null)
              .map(([k, v]) => (
                <div key={k}>
                  <dt>{k}</dt>
                  <dd>
                    {typeof v === 'object'
                      ? Object.entries(v)
                          .filter(([, value]) => value != null)
                          .map(([label, value]) => label + ' ' + String(value))
                          .join(' · ')
                      : String(v)}
                  </dd>
                </div>
              ))}
          </dl>
          <Button busy={busy} onClick={() => void save()}>
            Confirm entry
          </Button>
        </Dialog>
      )}
    </div>
  )
}
