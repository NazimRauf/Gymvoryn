import { useState, type FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { motion, useReducedMotion } from 'motion/react'
import { ResponsiveContainer, BarChart, Bar, XAxis, Tooltip } from 'recharts'
import { Button, Card, Dialog, Skeleton, Status } from './ui'
import type { Session } from './client'
type Account = { code: string; name: string; kind: string; active: boolean; balance: number }
type Register = Account & { session?: string; account: string; cashier: string; expected: number }
type Line = { account: string; debit: number; credit: number }
type Event = {
  operation: string
  action: string
  state?: string
  actor: string
  day: string
  at: string
  amount: number
  reference?: string
  unresolved: boolean
  journal: Line[]
  entry?: {
    code?: string
    name?: string
    account: string
    destination?: string
    category?: string
    payee?: string
    description?: string
    amount: number
    expectedCash?: number
    difference?: number
    date?: string
  }
}
type Summary = {
  todayCollections: number
  monthCollections: number
  breakdown: { category: string; amount: number }[]
  comparison: { branch: string; income: number; expenses: number; collections: number }[]
  daily: { day: string; income: number; expenses: number; collections: number; cash: number }[]
  trial: Line[]
  todayExpense: number
  monthExpense: number
  yearCollections: number
  netCash: number
  income: number
  expenses: number
  pending: number
  unresolved: number
}
type Result = {
  today: string
  locked: boolean
  version: number
  accounts: Account[]
  categories: Account[]
  registers: Register[]
  missing: {
    operation: string
    name: string
    member: string
    amount: number
    start: string
    cancelled: boolean
  }[]
  items: Event[]
  summary?: Summary
  total: number
}
const route = 'gym/finance/operations'
const field = (label: string, key: string, value = '', required = true, type = 'text') => (
  <label>
    {label}
    <input name={key} type={type} defaultValue={value} required={required} maxLength={140} />
  </label>
)
const money = (label = 'Amount') => (
  <label>
    {label}
    <input name="amount" required inputMode="decimal" pattern="[0-9]{1,10}([.][0-9]{1,2})?" />
  </label>
)
const pick = (label: string, key: string, values: string[]) => (
  <label>
    {label}
    <select required name={key}>
      {values.map((v) => (
        <option key={v}>{v}</option>
      ))}
    </select>
  </label>
)
export default function Operations({
  session,
  branch,
  name,
  permissions,
  actor,
  expenses = false,
}: {
  session: Session
  branch: string
  name: string
  permissions: string[]
  actor: string
  expenses?: boolean
}) {
  const can = (k: string) => permissions.includes(k)
  const [view, tab] = useState(expenses ? 'Expenses' : can('finance.reports') ? 'Overview' : 'Registers')
  const [currency, unit] = useState('PKR'),
    [page, go] = useState(1),
    [search, find] = useState(''),
    [category, group] = useState(''),
    [from, start] = useState(''),
    [to, end] = useState('')
  const [pending, confirm] = useState<{ title: string; body: object }>(),
    [busy, wait] = useState(false),
    [message, note] = useState(''),
    [paper, print] = useState<Event | 'report'>()
  const cache = useQueryClient(),
    reduce = useReducedMotion()
  const path =
    route +
    '?' +
    new URLSearchParams({
      branch,
      currency,
      section: view,
      page: String(page),
      search,
      category,
      ...(from ? { from } : {}),
      ...(to ? { to } : {}),
    })
  const q = useQuery({
    queryKey: ['operations', path],
    queryFn: ({ signal }) => session.organization<Result>(path, undefined, signal),
    enabled: !!branch && currency.length === 3,
    retry: false,
    staleTime: 0,
  })
  const d = q.data,
    s = d?.summary
  const choices = [
    ['Overview', 'finance.reports'],
    ['Accounts', 'finance.accounts'],
    ['Expenses', 'expenses.view'],
    ['Other income', 'finance.income'],
    ['Transfers', 'finance.transfer'],
    ['Registers', 'finance.open'],
    ['Reconciliation', 'finance.variance'],
    ['Reports', 'finance.reports'],
    ['Periods', 'finance.period'],
  ]
  const accounts = (d?.accounts ?? []).filter((a) => a.active)
  const asset = accounts.filter((a) => ['Cash', 'Bank', 'Wallet'].includes(a.kind)).map((a) => a.code)
  const categories = (d?.categories ?? [])
    .filter((x) => x.kind === (view === 'Other income' ? 'Income' : 'Expense'))
    .map((a) => a.code)
  const noteField = field('Reason or details', 'description')
  const form =
    (action: string, label: string, target?: string, extra: object = {}) =>
    (e: FormEvent<HTMLFormElement>) => {
      e.preventDefault()
      const values = Object.fromEntries(new FormData(e.currentTarget).entries())
      note('')
      confirm({
        title:
          label + ' · ' + name + ' · ' + currency + ' · ' + Object.values(values).filter(Boolean).join(' · '),
        body: {
          operation: action === 'recover' ? target : crypto.randomUUID(),
          branch,
          currency,
          expected: d?.version,
          action,
          target,
          ...extra,
          ...Object.fromEntries(Object.entries(values).filter(([, v]) => v !== '')),
        },
      })
    }
  async function save() {
    if (!pending || busy) return
    wait(true)
    try {
      await session.organization(route, pending.body)
      await Promise.all(
        ['operations', 'finance', 'terms'].map((k) => cache.invalidateQueries({ queryKey: [k] })),
      )
      note('Recorded · ' + pending.title)
      confirm(undefined)
    } catch {
      note(
        'Unconfirmed. Check permissions, open sessions, available funds and history. Retry only the same instruction.',
      )
    } finally {
      wait(false)
    }
  }
  async function download() {
    try {
      const value = await session.organization<string>(path + '&export=true')
      const a = document.createElement('a')
      a.href = URL.createObjectURL(new Blob([value], { type: 'text/csv;charset=utf-8' }))
      a.download = 'statement.csv'
      a.click()
      setTimeout(() => URL.revokeObjectURL(a.href), 1000)
    } catch {
      note('Export denied or unavailable')
    }
  }
  const fmt = (value: number) => value.toFixed(2)
  const report = s && (
    <>
      <h3>Income and expenses · {currency}</h3>
      <p>
        Other income {fmt(s.income)} · Expenses {fmt(s.expenses)} · Net cash movement {fmt(s.netCash)}
      </p>
      <p>
        Gross collections this year in range {fmt(s.yearCollections)}. Transfers are internal. These figures
        do not establish profit.
      </p>
      {s.daily.map((day) => (
        <p key={day.day}>
          {day.day} · Collections {fmt(day.collections)} · Income {fmt(day.income)} · Expenses{' '}
          {fmt(day.expenses)} · Cash {fmt(day.cash)}
        </p>
      ))}
      <h3>Authorized branches</h3>
      {s.comparison.map((b) => (
        <p key={b.branch}>
          {b.branch} · Collections {fmt(b.collections)} · Income {fmt(b.income)} · Expenses {fmt(b.expenses)}
        </p>
      ))}
      <h3>Journal totals</h3>
      {s.trial.map((j) => (
        <p key={j.account}>
          {j.account} · Debit {fmt(j.debit)} · Credit {fmt(j.credit)}
        </p>
      ))}
    </>
  )
  const voucher = (x: Event) => (
    <>
      <strong>
        {x.action} · {x.day} · {currency} {fmt(x.entry?.amount ?? x.amount)}
      </strong>
      <p>
        {x.entry?.name} {x.entry?.code} {x.entry?.account} {x.entry?.destination} {x.entry?.category}{' '}
        {x.entry?.payee} {x.entry?.description} {x.reference}
      </p>
      {x.entry?.expectedCash != null && (
        <p>
          Expected {fmt(x.entry.expectedCash)} · Counted {fmt(x.entry.amount)} · Difference{' '}
          {fmt(x.entry.difference ?? 0)}
        </p>
      )}
      {x.journal.map((j, i) => (
        <span key={i}>
          {j.account} · DR {fmt(j.debit)} CR {fmt(j.credit)}{' '}
        </span>
      ))}
      <p>
        {x.operation} · Staff {x.actor}
      </p>
    </>
  )
  const active =
    view === 'Expenses'
      ? ['draft', 'generate', 'schedule', 'approve', 'reject', 'post', 'submit', 'direct', 'reverse']
      : view === 'Transfers'
        ? ['transfer', 'reverse']
        : view === 'Other income'
          ? ['income', 'reverse']
          : view === 'Periods'
            ? ['lock', 'unlock']
            : view === 'Reconciliation'
              ? ['close', 'resolve', 'dispute']
              : null
  const list = d?.items.filter((x) => !active || active.includes(x.action))
  const button = (label: string) => (
    <Button type="submit" disabled={busy}>
      {label}
    </Button>
  )
  return (
    <motion.section
      className="org commercial fees operations"
      initial={{ opacity: 0 }}
      animate={{ opacity: 1 }}
    >
      <Card>
        <div className="eyebrow">{name} · Branch finance</div>
        <h2>{view}</h2>
        <div className="row">
          {choices
            .filter(([, k]) => can(k))
            .map(([label]) => (
              <Button
                key={label}
                aria-pressed={view === label}
                onClick={() => {
                  tab(label)
                  go(1)
                  note('')
                }}
              >
                {label}
              </Button>
            ))}
        </div>
        <div className="org-fields">
          <label>
            Ledger currency
            <input
              maxLength={3}
              value={currency}
              onChange={(e) => {
                unit(e.target.value.toUpperCase())
                go(1)
              }}
            />
          </label>
          <label>
            Start date
            <input
              type="date"
              value={from}
              onChange={(e) => {
                start(e.target.value)
                go(1)
              }}
            />
          </label>
          <label>
            End date
            <input
              type="date"
              value={to}
              onChange={(e) => {
                end(e.target.value)
                go(1)
              }}
            />
          </label>
          <label>
            Search entries
            <input
              value={search}
              onChange={(e) => {
                find(e.target.value)
                go(1)
              }}
            />
          </label>
          <label>
            Category code
            <input
              value={category}
              onChange={(e) => {
                group(e.target.value.toUpperCase())
                go(1)
              }}
            />
          </label>
        </div>
        <p role="status">{message}</p>
        {!branch ? (
          <p>Select a branch</p>
        ) : currency.length !== 3 ? (
          <p>Enter a three-letter currency</p>
        ) : q.isError ? (
          <p>Ledger unavailable</p>
        ) : !d ? (
          <Skeleton />
        ) : (
          <>
            <Status good={!d.locked}>
              {d.today} · {d.locked ? 'Period closed' : 'Period open'}
            </Status>
            {view === 'Overview' && s && (
              <>
                <div className="org-stats">
                  {(
                    ['todayExpense', 'monthExpense', 'income', 'netCash', 'pending', 'unresolved'] as const
                  ).map((k, i) => (
                    <div key={k}>
                      {
                        [
                          'Expenses today',
                          'Month expenses',
                          'Other income',
                          'Cash movement',
                          'Awaiting approval',
                          'Unresolved closings',
                        ][i]
                      }
                      <motion.strong key={s[k]} initial={{ opacity: 0.4 }} animate={{ opacity: 1 }}>
                        {i < 4 ? fmt(s[k]) : s[k]}
                      </motion.strong>
                    </div>
                  ))}
                </div>
                <p>
                  Gross collections · Today {fmt(s.todayCollections)} · Month {fmt(s.monthCollections)}
                </p>
                {s.breakdown.length > 0 && (
                  <>
                    <h3>Expenses by category</h3>
                    <div
                      role="group"
                      style={{ width: '100%', height: 150, overflow: 'hidden', contain: 'inline-size' }}
                      aria-label="Expense breakdown"
                    >
                      <ResponsiveContainer>
                        <BarChart data={s.breakdown}>
                          <XAxis dataKey="category" />
                          <Tooltip />
                          <Bar dataKey="amount" fill="#3B82F6" isAnimationActive={!reduce} />
                        </BarChart>
                      </ResponsiveContainer>
                    </div>
                    {s.breakdown.map((x) => (
                      <p key={x.category}>
                        {x.category} · {fmt(x.amount)}
                      </p>
                    ))}
                  </>
                )}
                {s.daily.length > 0 && (
                  <div
                    role="group"
                    style={{
                      width: '100%',
                      height: 210,
                      minWidth: 0,
                      overflow: 'hidden',
                      contain: 'inline-size',
                    }}
                    aria-label="Daily income and expense totals"
                  >
                    <ResponsiveContainer>
                      <BarChart data={s.daily}>
                        <XAxis dataKey="day" />
                        <Tooltip />
                        <Bar dataKey="income" fill="#3B82F6" isAnimationActive={!reduce} />
                        <Bar dataKey="expenses" fill="#d97706" isAnimationActive={!reduce} />
                      </BarChart>
                    </ResponsiveContainer>
                  </div>
                )}
                {d.registers.map((r) => (
                  <p key={r.code}>
                    {r.name} · {fmt(r.expected)} · {r.session ? 'Open' : 'Closed'}
                  </p>
                ))}
              </>
            )}
            {view === 'Accounts' && (
              <>
                {d.accounts.map((a) => (
                  <p key={a.code}>
                    {a.code} · {a.name} · {a.kind} · {fmt(a.balance)} {a.active ? '' : 'Inactive'}
                  </p>
                ))}
                {can('finance.configure') && (
                  <>
                    <form onSubmit={form('account', 'Create account')}>
                      <div className="org-fields">
                        {field('Account code', 'code')}
                        {field('Account name', 'name')}
                        {pick('Account type', 'kind', [
                          'Cash',
                          'Bank',
                          'Wallet',
                          'Receivable',
                          'Advance',
                          'Income',
                          'Expense',
                        ])}
                      </div>
                      {button('Create account')}
                    </form>
                    <form onSubmit={form('opening', 'Opening balance')}>
                      <div className="org-fields">
                        {pick(
                          'Opening account',
                          'account',
                          accounts.map((a) => a.code),
                        )}
                        {money('Opening balance')}
                        {noteField}
                      </div>
                      {button('Post opening')}
                    </form>
                    <form onSubmit={form('disable', 'Deactivate')}>
                      <div className="org-fields">
                        {field('Account, register or category code', 'code')}
                        {noteField}
                      </div>
                      {button('Deactivate')}
                    </form>
                  </>
                )}
              </>
            )}
            {view === 'Expenses' && can('finance.configure') && (
              <>
                <form onSubmit={form('category', 'Category')}>
                  <div className="org-fields">
                    {field('Category code', 'code')}
                    {field('Category name', 'name')}
                    {pick('Category type', 'kind', ['Expense', 'Income'])}
                  </div>
                  {button('Create category')}
                </form>
                <form onSubmit={form('policy', 'Direct posting policy')}>
                  <div className="org-fields">
                    {money('Direct posting ceiling')}
                    {noteField}
                  </div>
                  {button('Set approval policy')}
                </form>
              </>
            )}
            {view === 'Expenses' && (
              <p>
                Active categories ·{' '}
                {d.categories.map((a) => a.name + ' (' + a.code + ')').join(', ') || 'None'}
              </p>
            )}
            {((view === 'Expenses' && can('expenses.create')) || view === 'Other income') && (
              <>
                {(view === 'Expenses'
                  ? [
                      'draft',
                      ...(can('expenses.post') ? ['direct'] : []),
                      ...(can('finance.configure') ? ['schedule'] : []),
                    ]
                  : ['income']
                ).map((action) => (
                  <details key={action} open={action === 'draft' || action === 'income'}>
                    <summary>
                      {action === 'draft'
                        ? 'Add expense'
                        : action === 'schedule'
                          ? 'Monthly reminder'
                          : action === 'direct'
                            ? 'Direct posting'
                            : 'Record income'}
                    </summary>
                    <form onSubmit={form(action, action)} data-action={action}>
                      <div className="org-fields">
                        {pick('Category', 'category', categories)}
                        {pick('Payment account', 'account', asset)}
                        {money()}
                        {field('Payee or customer', 'payee')}
                        {noteField}
                        {field('Reference', 'reference', '', false)}
                        {action === 'schedule' && (
                          <>
                            {field('Schedule code', 'code')}
                            {field('Schedule name', 'name')}
                            {field('First due', 'date', d.today, true, 'date')}
                          </>
                        )}
                      </div>
                      {button(action === 'draft' ? 'Save expense draft' : 'Record ' + action)}
                    </form>
                  </details>
                ))}
              </>
            )}
            {view === 'Transfers' && (
              <form onSubmit={form('transfer', 'Transfer')}>
                <div className="org-fields">
                  {pick('Source', 'account', asset)}
                  {pick('Destination', 'destination', asset)}
                  {money()}
                  {field('Transfer reference', 'reference')}
                </div>
                {button('Transfer funds')}
              </form>
            )}
            {view === 'Registers' && (
              <>
                {can('finance.configure') && (
                  <form onSubmit={form('register', 'Create register')}>
                    <div className="org-fields">
                      {field('Register code', 'code')}
                      {field('Register name', 'name')}
                      {field('Authorized cashier ID', 'cashier', actor)}
                      {pick(
                        'Cash account',
                        'account',
                        accounts.filter((a) => a.kind === 'Cash').map((a) => a.code),
                      )}
                    </div>
                    {button('Create register')}
                  </form>
                )}
                {d.registers
                  .filter((r) => r.active)
                  .map((r) => (
                    <article key={r.code}>
                      <h3>
                        {r.name} · {r.session ? 'Open' : 'Closed'}
                      </h3>
                      <p>
                        {r.account} · Expected {fmt(r.expected)}
                      </p>
                      {actor === r.cashier && (
                        <form
                          onSubmit={form(r.session ? 'close' : 'open', r.name, r.session ?? undefined, {
                            code: r.code,
                          })}
                        >
                          <div className="org-fields">
                            {money(r.session ? 'Closing count' : 'Opening count')}
                            {field('Count notes', 'description', '', false)}
                          </div>
                          {button(r.session ? 'Close register' : 'Open register')}
                        </form>
                      )}
                    </article>
                  ))}
              </>
            )}
            {view === 'Reports' && s && (
              <>
                {report}
                <Button onClick={() => print('report')}>Print report</Button>
              </>
            )}
            {view === 'Periods' && (
              <>
                {['lock', 'unlock'].map((a) => (
                  <form key={a} onSubmit={form(a, a)}>
                    <div className="org-fields">
                      {pick('Period', 'kind', ['day', 'month'])}
                      {field('Business date', 'date', d.today, true, 'date')}
                      {noteField}
                    </div>
                    {button(a === 'lock' ? 'Close period' : 'Reopen period')}
                  </form>
                ))}
              </>
            )}
            {view === 'Reconciliation' && (
              <>
                <h3>Unbilled historical periods</h3>
                {!d.missing.length && <p>No missing obligations</p>}
                {d.missing.map((m) => (
                  <article key={m.operation}>
                    {m.name} · {m.start} · Member {m.member} · {fmt(m.amount)}
                    {m.cancelled
                      ? 'Cancelled · manual review'
                      : can('finance.approve') && (
                          <form
                            onSubmit={form(
                              'recover',
                              'Issue historical invoice ' + fmt(m.amount),
                              m.operation,
                              { amount: m.amount },
                            )}
                          >
                            {button('Confirm historical invoice')}
                          </form>
                        )}
                  </article>
                ))}
              </>
            )}
            <h3>Activity · page {page}</h3>
            {!list?.length && <p>No matching activity on this page</p>}
            {list?.map((x) => (
              <article key={x.operation}>
                {voucher(x)}
                {x.state && <Status>{x.state}</Status>}
                {x.unresolved && <Status good={false}>Unresolved discrepancy</Status>}
                {can('finance.reports') && <Button onClick={() => print(x)}>Print voucher</Button>}
                {view === 'Expenses' && ['draft', 'generate'].includes(x.action) && (
                  <>
                    {!x.state && can('expenses.create') && (
                      <form onSubmit={form('submit', 'Submit expense', x.operation)}>
                        {button('Submit expense')}
                      </form>
                    )}
                    {x.state === 'submit' && can('expenses.approve') && (
                      <>
                        <p>Pending approval · A different authorized staff member must approve.</p>
                        {actor !== x.actor && (
                          <>
                            <form onSubmit={form('approve', 'Approve expense', x.operation)}>
                              {button('Approve expense')}
                            </form>
                            <form onSubmit={form('reject', 'Reject expense', x.operation)}>
                              {noteField}
                              {button('Reject expense')}
                            </form>
                          </>
                        )}
                      </>
                    )}
                    {x.state === 'approve' && can('expenses.post') && (
                      <form onSubmit={form('post', 'Post expense', x.operation)}>
                        {button('Post expense')}
                      </form>
                    )}
                  </>
                )}
                {x.action === 'schedule' && can('expenses.create') && (
                  <form onSubmit={form('generate', 'Create monthly draft', x.operation)}>
                    {field('Due date', 'date', x.entry?.date, true, 'date')}
                    {button('Generate draft')}
                  </form>
                )}
                {['income', 'direct', 'post', 'transfer'].includes(x.action) &&
                  !x.state &&
                  can('expenses.reverse') &&
                  can('finance.approve') && (
                    <form onSubmit={form('reverse', 'Reverse ' + fmt(x.amount), x.operation)}>
                      {noteField}
                      {button('Reverse entry')}
                    </form>
                  )}
                {x.unresolved &&
                  can('finance.variance') &&
                  actor !== x.actor &&
                  ['resolve', 'dispute'].map((a) => (
                    <form key={a} onSubmit={form(a, a, x.operation)}>
                      {noteField}
                      {button(a === 'resolve' ? 'Approve adjustment' : 'Dispute count')}
                    </form>
                  ))}
              </article>
            ))}
            <Button disabled={page === 1} onClick={() => go(page - 1)}>
              Previous activity
            </Button>
            <Button disabled={page * 25 >= d.total} onClick={() => go(page + 1)}>
              More activity
            </Button>
            {can('finance.export') && can('finance.reports') && (
              <Button onClick={download}>Export ledger CSV</Button>
            )}
          </>
        )}
        {pending && (
          <Dialog
            title="Review branch transaction"
            close={() => {
              if (!busy) confirm(undefined)
            }}
          >
            <p>{pending.title}</p>
            <p role="alert">{message}</p>
            <Button disabled={busy} onClick={save}>
              Confirm transaction
            </Button>
          </Dialog>
        )}
        {paper && (
          <Dialog title="Print preview" close={() => print(undefined)}>
            <article className="printing fee-paper">
              <h2>{name}</h2>
              {paper === 'report' ? report : voucher(paper)}
            </article>
            <Button onClick={() => window.print()}>Print document</Button>
          </Dialog>
        )}
      </Card>
    </motion.section>
  )
}
