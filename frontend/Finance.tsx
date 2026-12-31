import { useState, type FormEvent } from 'react'
import { motion } from 'motion/react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Button, Card, Dialog, Skeleton, Status } from './ui'
import { useDebouncedValue } from './useDebouncedValue'
import type { Session } from './client'
import './fees.css'

type Allocation = { invoice: string; amount: number }
type Command = {
  member: string
  operation: string
  currency: string
  amount: number
  action: string
  method?: string
  reference?: string
  discount: number
  tax: number
  due?: string
  lines?: { name: string; amount: number }[]
  allocations?: Allocation[]
  reason?: string
}
type Entry = {
  actor: string
  number: string
  day: string
  command: Command
  start?: string
  end?: string
  version: number
}
type Bill = { document: Entry; paid: number; credited: number; outstanding: number; status: string }
type Payment = {
  document: Entry
  status: string
  posted?: string
  advance: number
  refunded: number
  conflict: boolean
  balances: { number: string; outstanding: number; start?: string; end?: string; lines: { name: string }[] }[]
  applied: Allocation[]
}
type Metrics = {
  currency: string
  invoiced: number
  outstanding: number
  today: number
  month: number
  pending: number
  overdue: number
  collected: number
  refunded: number
  advances: number
  methods: Record<string, number>
  aging: { min: number; amount: number }[]
}
type Result = {
  gym: string
  people: { name: string; number: string; id: string }[]
  invoices: Bill[]
  payments: Payment[]
  history: Entry[]
  metrics: Metrics[]
  version: number
  today: string
  more: boolean
}
const methods = ['Cash', 'Bank', 'Cheque', 'JazzCash', 'Easypaisa', 'Terminal', 'Other']
const base = 'gym/finance'
const money = (n: number) => n.toFixed(2)
const input = (label: string, key: string, value: string = '', type = 'text', required = true) => (
  <label>
    {label}
    <input name={key} type={type} required={required} defaultValue={value} maxLength={120} />
  </label>
)
const amount = (label: string, key: string, value: string = '') => (
  <label>
    {label}
    <input
      name={key}
      type="text"
      inputMode="decimal"
      pattern="[0-9]{1,10}([.][0-9]{1,2})?"
      required
      defaultValue={value}
    />
  </label>
)
export default function Finance({
  session,
  permissions,
  branch,
  branchName,
  member,
}: {
  session: Session
  permissions: string[]
  branch: string
  branchName: string
  member?: string
}) {
  const client = useQueryClient()
  const [selected, select] = useState(member ?? ''),
    [page, go] = useState(1),
    [search, find] = useState(''),
    [from, start] = useState(''),
    [to, end] = useState(''),
    [method, filter] = useState('')
  const settledSearch = useDebouncedValue(search)
  const [view, show] = useState(member ? 'Statement' : 'Dashboard'),
    [notice, note] = useState(''),
    [busy, wait] = useState(false)
  const [review, ask] = useState<{ title: string; body: object }>()
  const [preview, print] = useState<{ bill?: Bill; payment?: Payment }>()
  const [width, size] = useState('80mm')
  const can = (k: string) => permissions.includes('finance.' + k)
  const path =
    base +
    '?' +
    new URLSearchParams({
      branch,
      page: String(page),
      ...(selected ? { member: selected } : { search: settledSearch }),
      ...(from ? { from } : {}),
      ...(to ? { to } : {}),
      ...(method ? { method } : {}),
    })
  const data = useQuery({
    queryKey: ['finance', path],
    queryFn: ({ signal }) => session.organization<Result>(path, undefined, signal),
    staleTime: 0,
    enabled: !!branch,
    retry: false,
  })
  const d = data.data
  if (!branch) return <p>Select a branch for finance</p>
  const person = d?.people.find((x) => x.id === selected)
  function change(next: string) {
    show(next)
    go(1)
    print(undefined)
    note('')
  }
  function open(id: string) {
    select(id)
    start('')
    end('')
    filter('')
    change(id ? 'Statement' : 'Dashboard')
  }
  function command(title: string, action: string, values: object) {
    note('')
    ask({
      title,
      body: {
        operation: crypto.randomUUID(),
        branch,
        member: selected,
        expected: d?.version,
        action,
        ...values,
      },
    })
  }
  async function submit() {
    if (busy || !review) return
    wait(true)
    try {
      await session.organization(base, review.body)
      await Promise.all(
        ['finance', 'operations', 'terms'].map((key) => client.invalidateQueries({ queryKey: [key] })),
      )
      ask(undefined)
      change('Statement')
      note('Entry recorded. Check verification status before issuing a receipt.')
    } catch {
      note(
        'Entry declined or response unavailable. Retry the same request or check history before resubmitting.',
      )
    } finally {
      wait(false)
    }
  }
  function form(action: string, source?: string, currency?: string) {
    return (e: FormEvent<HTMLFormElement>) => {
      e.preventDefault()
      const fd = new FormData(e.currentTarget)
      const value = (key: string) => String(fd.get(key) ?? '').trim()
      const code = currency || value('currency').toUpperCase()
      const allocations = [...fd.entries()]
        .filter(([k, v]) => k.startsWith('apply-') && /[1-9]/.test(String(v)))
        .map(([k, v]) => ({ invoice: k.slice(6), amount: v }))
      const reason = value('reason') || null
      const fields =
        action === 'invoice'
          ? {
              lines: [{ name: value('title'), amount: value('amount') }],
              discount: value('discount') || '0',
              percent: value('percent') || '0',
              tax: value('tax'),
              due: value('due'),
            }
          : action === 'reject' || action === 'verifyAdvance'
            ? {}
            : {
                amount: value('amount'),
                allocations,
                ...(action === 'payment'
                  ? { method: value('method'), reference: value('reference') || null }
                  : {}),
              }
      command(
        action +
          ' · ' +
          code +
          ' ' +
          value('amount') +
          ' ' +
          value('method') +
          ' · ' +
          (reason || '') +
          allocations.map((a) => ' · INV-' + a.invoice.slice(0, 8) + ' ' + a.amount).join('') +
          (action === 'invoice'
            ? ' · ' +
              value('title') +
              ' · tax ' +
              value('tax') +
              ' · discount ' +
              (value('discount') || '0') +
              ' + ' +
              (value('percent') || '0') +
              '%'
            : ''),
        action,
        { currency: code, source, reason, ...fields },
      )
    }
  }
  const doc = preview?.bill?.document ?? preview?.payment?.document
  const options = methods.map((m) => <option key={m}>{m}</option>)
  const tabs = selected
    ? [
        'Statement',
        'Invoices',
        'Payments',
        ...(can('collect') ? ['Collect fee'] : []),
        ...(can('create') ? ['Issue invoice'] : []),
      ]
    : ['Dashboard', 'Outstanding', 'Payments', 'Members']
  const apply = (code?: string) =>
    d?.invoices
      .filter((i) => i.outstanding > 0 && (!code || code === i.document.command.currency))
      .map((i) =>
        amount(
          i.document.number.slice(0, 12) +
            ' · due ' +
            i.document.command.currency +
            ' ' +
            money(i.outstanding),
          'apply-' + i.document.command.operation,
          '0',
        ),
      )
      .map((x, i) => <div key={i}>{x}</div>)
  return (
    <motion.section className="org commercial fees" initial={{ opacity: 0 }} animate={{ opacity: 1 }}>
      <Card>
        <div className="eyebrow">{branchName} · Member finance</div>
        <h2>{selected ? person?.name + ' · Fees' : 'Finance center'}</h2>
        {selected && !member && <Button onClick={() => open('')}>All accounts</Button>}
        <div className="row">
          {tabs.map((t) => (
            <Button key={t} aria-pressed={view === t} onClick={() => change(t)}>
              {t}
            </Button>
          ))}
        </div>
        {!selected && (
          <label>
            Member name or number
            <input
              value={search}
              onChange={(e) => {
                find(e.target.value)
                change('Members')
              }}
            />
          </label>
        )}
        {['Payments', 'Invoices', 'Outstanding', 'Statement'].includes(view) && (
          <div className="org-fields">
            <label>
              From
              <input
                type="date"
                value={from}
                onChange={(e) => {
                  go(1)
                  start(e.target.value)
                }}
              />
            </label>
            <label>
              To
              <input
                type="date"
                value={to}
                onChange={(e) => {
                  go(1)
                  end(e.target.value)
                }}
              />
            </label>
            {view === 'Payments' && (
              <label>
                Method
                <select
                  value={method}
                  onChange={(e) => {
                    go(1)
                    filter(e.target.value)
                  }}
                >
                  <option value="">All methods</option>
                  {options}
                </select>
              </label>
            )}
          </div>
        )}
        <p role="status">{notice}</p>
        {data.isError ? (
          <p>Finance unavailable for this branch.</p>
        ) : !d ? (
          <Skeleton />
        ) : (
          <>
            {view === 'Members' && (
              <>
                <h3>Member lookup</h3>
                {d.people.map((p) => (
                  <p key={p.id}>
                    <Button onClick={() => open(p.id)}>
                      {p.name} · {p.number}
                    </Button>
                  </p>
                ))}
                {!d.people.length && <p>No matching members</p>}
              </>
            )}
            {['Dashboard', 'Statement'].includes(view) && (
              <>
                <h3>{selected ? 'Account statement' : 'Verified collections'}</h3>
                {!d.metrics.length && <p>No financial entries</p>}
                {d.metrics.map((m) => (
                  <section key={m.currency}>
                    <h3>{m.currency} · All records</h3>
                    <div className="org-stats">
                      {(
                        [
                          'today',
                          'month',
                          'collected',
                          'pending',
                          'outstanding',
                          'overdue',
                          'invoiced',
                          'advances',
                          'refunded',
                        ] as const
                      ).map((k, i) => (
                        <div key={k}>
                          {
                            [
                              'Today',
                              'Month',
                              'Gross collected',
                              'Pending',
                              'Outstanding',
                              'Overdue',
                              'Invoiced',
                              'Available advance',
                              'Refunded or reversed',
                            ][i]
                          }
                          <strong>{money(m[k])}</strong>
                        </div>
                      ))}
                    </div>
                    <p>Gross collections include advance deposits. Refunds are shown separately.</p>
                    {Object.entries(m.methods).map(([k, v]) => (
                      <Status key={k}>
                        {k} · {money(v)}
                      </Status>
                    ))}
                    <p>
                      Overdue aging ·{' '}
                      {m.aging
                        .map(
                          (x) => x.min + '–' + (x.min === 91 ? '∞' : x.min + 29) + ' days ' + money(x.amount),
                        )
                        .join(' / ')}
                    </p>
                  </section>
                ))}
                {can('statement') && (
                  <>
                    <h3>Recent entries</h3>
                    {d.history.map((x) => (
                      <p key={x.number}>
                        {x.day} · {x.command.action} · {x.command.currency} {money(x.command.amount)} ·{' '}
                        {x.number}
                      </p>
                    ))}
                  </>
                )}
                {can('reconcile') && (
                  <p>
                    Cloud ledger · Offline payment posting disabled. No disconnected allocation queue is
                    enabled.
                  </p>
                )}
              </>
            )}
            {selected && view === 'Collect fee' && (
              <form onSubmit={form('payment')}>
                <h3>Record payment</h3>
                <div className="org-fields">
                  {amount('Received amount', 'amount')}
                  {input('Currency', 'currency', d.metrics[0]?.currency ?? 'PKR')}
                  <label>
                    Payment method<select name="method">{options}</select>
                  </label>
                  {input('Transaction reference only', 'reference', '', 'text', false)}
                </div>
                <p>
                  Never enter card or banking credentials. Unallocated funds become an advance after
                  verification.
                </p>
                <div className="org-fields">{apply()}</div>
                <Button type="submit">Review payment</Button>
              </form>
            )}
            {selected && view === 'Issue invoice' && (
              <form onSubmit={form('invoice')}>
                <div className="org-fields">
                  {input('Service', 'title')}
                  {amount('Charge', 'amount')}
                  {input('Currency', 'currency', 'PKR')}
                  {input('Due on', 'due', d.today, 'date')}
                  {amount('Tax amount', 'tax', '0')}
                  {can('discount') && (
                    <>
                      {amount('Fixed discount', 'discount', '0')}
                      {amount('Percentage discount', 'percent', '0')}
                      {input('Discount reason', 'reason', '', 'text', false)}
                    </>
                  )}
                </div>
                <Button type="submit">Review invoice</Button>
              </form>
            )}
            {['Outstanding', 'Invoices', 'Statement'].includes(view) && (
              <>
                <h3>{view === 'Outstanding' ? 'Outstanding dues' : 'Invoice history'}</h3>
                {d.invoices
                  .filter((i) => view !== 'Outstanding' || i.outstanding > 0)
                  .map((i) => {
                    const x = i.document,
                      c = x.command
                    return (
                      <article key={x.number}>
                        <Status>{i.status}</Status>
                        <h3>{x.number}</h3>
                        <p>
                          {x.day} · Due {c.due} · {c.currency} {money(c.amount)} · Paid {money(i.paid)} ·
                          Remaining {money(i.outstanding)}
                        </p>
                        {!selected ? (
                          <Button onClick={() => open(c.member)}>Open account {c.member.slice(0, 8)}</Button>
                        ) : (
                          <>
                            <Button
                              onClick={() => {
                                print({ bill: i })
                                size('A4')
                              }}
                            >
                              Invoice details {x.number.slice(-6)}
                            </Button>
                            {can('approve') && i.outstanding > 0 && (
                              <details>
                                <summary>Credit note</summary>
                                <form onSubmit={form('credit', c.operation, c.currency)}>
                                  {amount('Credit amount', 'amount')}
                                  {input('Credit reason', 'reason')}
                                  <Button type="submit">Review credit</Button>
                                </form>
                              </details>
                            )}
                          </>
                        )}
                      </article>
                    )
                  })}
              </>
            )}
            {['Payments', 'Statement'].includes(view) && (
              <>
                <h3>Payment history</h3>
                {d.payments.map((p) => {
                  const x = p.document,
                    c = x.command
                  return (
                    <article key={x.number}>
                      <Status>{p.status}</Status>
                      <h3>
                        {c.method} · {c.currency} {money(c.amount)}
                      </h3>
                      <p>
                        {x.day} · {c.reference} · Advance {money(p.advance)} · Returned {money(p.refunded)} ·{' '}
                        {c.operation}
                      </p>
                      {!selected ? (
                        <Button onClick={() => open(c.member)}>Open account {c.member.slice(0, 8)}</Button>
                      ) : (
                        <>
                          {p.conflict && (
                            <p role="alert">
                              Requested allocation exceeds current dues. Retain for review or verify as an
                              unallocated advance.
                            </p>
                          )}
                          {p.conflict && can('verify') && can('reconcile') && (
                            <form onSubmit={form('verifyAdvance', c.operation, c.currency)}>
                              {input('Reconciliation reason', 'reason')}
                              <Button type="submit">Verify as advance</Button>
                            </form>
                          )}
                          {p.status === 'Pending' && can('verify') && (
                            <>
                              <Button
                                onClick={() =>
                                  command(
                                    'Confirm independent verification of ' +
                                      c.currency +
                                      ' ' +
                                      money(c.amount) +
                                      ' ' +
                                      (c.reference ?? c.method),
                                    'verify',
                                    { currency: c.currency, source: c.operation },
                                  )
                                }
                              >
                                Verify payment
                              </Button>
                              <form onSubmit={form('reject', c.operation, c.currency)}>
                                {input('Rejection reason', 'reason')}
                                <Button type="submit">Reject payment</Button>
                              </form>
                            </>
                          )}
                          {p.posted && (
                            <Button
                              onClick={() => {
                                print({ payment: p })
                                size('80mm')
                              }}
                            >
                              Receipt {x.number.slice(-6)}
                            </Button>
                          )}
                          {p.advance > 0 && can('collect') && (
                            <details>
                              <summary>Apply advance</summary>
                              <form onSubmit={form('allocate', c.operation, c.currency)}>
                                {amount('Total to allocate', 'amount')}
                                {apply(c.currency)}
                                <Button type="submit">Review allocation</Button>
                              </form>
                            </details>
                          )}
                          {p.status === 'Verified' &&
                            (['refund', 'reverse'] as const).filter(can).map((a) => (
                              <details key={a}>
                                <summary>{a === 'refund' ? 'Refund payment' : 'Reverse payment'}</summary>
                                <p>
                                  Another authorized staff member must approve. Enter the total including
                                  unused advance and specify the part to reopen per invoice.
                                </p>
                                <form onSubmit={form(a, c.operation, c.currency)}>
                                  {amount('Total correction', 'amount')}
                                  {p.applied.map((x) => (
                                    <div key={x.invoice}>
                                      {amount(
                                        'Reopen ' + x.invoice.slice(0, 8) + ' · max ' + money(x.amount),
                                        'apply-' + x.invoice,
                                        '0',
                                      )}
                                    </div>
                                  ))}
                                  {input('Correction reason', 'reason')}
                                  <Button type="submit">Review {a}</Button>
                                </form>
                              </details>
                            ))}
                        </>
                      )}
                    </article>
                  )
                })}
              </>
            )}
            {d.more || page > 1 ? (
              <div className="row">
                <Button disabled={page === 1} onClick={() => go(page - 1)}>
                  Previous entries
                </Button>{' '}
                {page}{' '}
                <Button disabled={!d.more} onClick={() => go(page + 1)}>
                  More entries
                </Button>
              </div>
            ) : null}
            {can('export') && (
              <Button
                onClick={async () => {
                  if (
                    !window.confirm(
                      'Export the current finance response, including member details, to this device?',
                    )
                  )
                    return
                  try {
                    const result = await session.organization(path + '&export=true')
                    const a = document.createElement('a')
                    a.href = URL.createObjectURL(
                      new Blob([JSON.stringify(result)], { type: 'application/json' }),
                    )
                    a.download = 'statement.json'
                    a.click()
                    setTimeout(() => URL.revokeObjectURL(a.href), 1000)
                  } catch {
                    note('Export unavailable')
                  }
                }}
              >
                Export finance page
              </Button>
            )}
            {doc && person && (
              <Dialog
                title={preview?.bill ? 'Invoice preview' : 'Receipt preview'}
                close={() => print(undefined)}
              >
                <label>
                  Paper
                  <select value={width} onChange={(e) => size(e.target.value)}>
                    <option>80mm</option>
                    <option>58mm</option>
                    <option>A4</option>
                  </select>
                </label>
                <article className="printing fee-paper" style={{ width: width === 'A4' ? '100%' : width }}>
                  <h2>{d.gym}</h2>
                  <p>{branchName}</p>
                  <strong>{preview?.bill ? 'INVOICE' : 'RECEIPT · REPRINT'}</strong>
                  <p>
                    {doc.number} · {doc.day}
                  </p>
                  <p>
                    {person.name} · {person.number}
                  </p>
                  {doc.start && (
                    <p>
                      {doc.start} – {doc.end} (exclusive)
                    </p>
                  )}
                  {doc.command.lines?.map((line, i) => (
                    <p key={i}>
                      {line.name} · {money(line.amount)}
                    </p>
                  ))}
                  {preview?.bill && (
                    <p>
                      Discount {money(doc.command.discount)} · Tax {money(doc.command.tax)} · Paid{' '}
                      {money(preview.bill.paid)} · Credit {money(preview.bill.credited)} · Balance{' '}
                      {money(preview.bill.outstanding)}
                    </p>
                  )}
                  {preview?.payment && (
                    <>
                      <p>
                        {doc.command.method} · Posted {preview.payment.posted} · {preview.payment.status}
                      </p>
                      {preview.payment.balances.map((i) => (
                        <p key={i.number}>
                          {i.lines.map((l) => l.name).join(' / ')} {i.start} {i.end} · {i.number} · Current
                          due {money(i.outstanding)}
                        </p>
                      ))}
                      {preview.payment.applied.map((a) => (
                        <p key={a.invoice}>
                          INV-{a.invoice.replaceAll('-', '').toUpperCase()} · {money(a.amount)}
                        </p>
                      ))}
                      <p>
                        Advance remaining {money(preview.payment.advance)} · Refunded{' '}
                        {money(preview.payment.refunded)}
                      </p>
                    </>
                  )}
                  <strong>
                    {preview?.bill ? 'Total' : 'Received'} {doc.command.currency} {money(doc.command.amount)}
                  </strong>
                  <p>Recorded by {doc.actor}</p>
                  <p>{import.meta.env.VITE_RECEIPT_FOOTER}</p>
                </article>
                <Button onClick={() => window.print()}>Print document</Button>
              </Dialog>
            )}
          </>
        )}
      </Card>
      {review && (
        <Dialog
          title="Confirm financial entry"
          close={() => {
            if (!busy) ask(undefined)
          }}
        >
          <p>
            {person?.name} · {review.title}
          </p>
          <p>
            Check the member, amount and allocations. Posted transactions require a correction to reverse.
          </p>
          <p role="alert">{notice}</p>
          <Button disabled={busy} onClick={submit}>
            Confirm posting
          </Button>
        </Dialog>
      )}
    </motion.section>
  )
}
