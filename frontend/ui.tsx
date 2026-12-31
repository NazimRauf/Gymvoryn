import { Component, useEffect, useRef, useState } from 'react'
import type { ComponentProps, CSSProperties, ReactNode } from 'react'
import { AnimatePresence, motion } from 'motion/react'
import { appearanceModes, premiumThemes } from './theme'
import {
  ArrowLeft,
  ArrowRight,
  Check,
  ChevronDown,
  Eye,
  EyeOff,
  Inbox,
  LoaderCircle,
  Monitor,
  Moon,
  Search,
  Sun,
  X,
} from 'lucide-react'

export function Brand() {
  return (
    <div className="brand">
      <img width="43" height="38" alt="" src="/favicon.svg" />
      <span>GYMVORYN</span>
    </div>
  )
}
export function Button({
  className = '',
  busy,
  children,
  ...props
}: ComponentProps<'button'> & { busy?: boolean }) {
  return (
    <button
      type="button"
      {...props}
      disabled={busy || props.disabled}
      aria-busy={busy}
      className={'btn ' + className}
    >
      {busy ? (
        <>
          <LoaderCircle className="spin" size={18} />
          Please wait
        </>
      ) : (
        children
      )}
    </button>
  )
}
export function Field({
  label,
  icon,
  type,
  ...props
}: ComponentProps<'input'> & { label: string; icon?: ReactNode }) {
  const [show, setShow] = useState(false)
  return (
    <div className="field">
      <label htmlFor={props.id}>{label}</label>
      <div className="control">
        {icon}
        <input type={show ? 'text' : type} {...props} />
        {type === 'password' && (
          <button
            type="button"
            aria-label={show ? 'Hide ' + label : 'Show ' + label}
            aria-pressed={show}
            onClick={() => setShow(!show)}
          >
            {show ? <EyeOff /> : <Eye />}
          </button>
        )}
      </div>
    </div>
  )
}
export function Select({ label, children, ...props }: ComponentProps<'select'> & { label: string }) {
  return (
    <label className="select">
      <span className="sr">{label}</span>
      <select aria-label={label} {...props}>
        {children}
      </select>
      <ChevronDown size={15} />
    </label>
  )
}
export function Tabs({
  items,
  value,
  onSelect,
}: {
  items: string[]
  value: string
  onSelect: (name: string) => void
}) {
  return (
    <div className="tabs" role="group" aria-label="View">
      {items.map((item) => (
        <Button key={item} aria-pressed={value === item} onClick={() => onSelect(item)}>
          {item}
        </Button>
      ))}
    </div>
  )
}
export function Status({ children, good }: { children: ReactNode; good?: boolean }) {
  return (
    <span className={'status ' + (good === undefined ? '' : good ? 'good' : 'warn')}>
      <i />
      {children}
    </span>
  )
}
export function Card({ className = '', ...props }: ComponentProps<'section'>) {
  return <section {...props} className={'card ' + className} />
}
export function Empty({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <Card className="empty">
      <Inbox size={32} />
      <h2>{title}</h2>
      {children}
    </Card>
  )
}
export function Skeleton() {
  return (
    <div className="skeleton" role="status">
      <span className="sr">Loading</span>
    </div>
  )
}
export function Notice({ text }: { text: string }) {
  return (
    <AnimatePresence>
      {text && (
        <motion.p
          role="alert"
          className="notice"
          initial={{ y: -6, opacity: 0 }}
          animate={{ y: 0, opacity: 1 }}
          exit={{ opacity: 0 }}
        >
          {text}
        </motion.p>
      )}
    </AnimatePresence>
  )
}
export function Toast({ message, close }: { message: string; close: () => void }) {
  return (
    <AnimatePresence>
      {message && (
        <motion.div
          className="toast"
          role="status"
          initial={{ y: 12, opacity: 0 }}
          animate={{ y: 0, opacity: 1 }}
          exit={{ opacity: 0 }}
        >
          <Check size={18} />
          {message}
          <Button aria-label="Dismiss" onClick={close}>
            <X size={16} />
          </Button>
        </motion.div>
      )}
    </AnimatePresence>
  )
}
export function Dialog({
  title,
  close,
  children,
}: {
  title: string
  close: () => void
  children: ReactNode
}) {
  const ref = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    const dialog = ref.current!
    dialog.showModal()
    return () => dialog.close()
  }, [])
  return (
    <dialog
      ref={ref}
      aria-label={title}
      onCancel={(e) => {
        e.preventDefault()
        close()
      }}
    >
      <motion.div
        initial={{ scale: 0.97, opacity: 0 }}
        animate={{ scale: 1, opacity: 1 }}
        exit={{ opacity: 0 }}
      >
        <div className="row">
          <h2>{title}</h2>
          <Button onClick={close} aria-label="Close">
            <X size={18} />
          </Button>
        </div>
        {children}
      </motion.div>
    </dialog>
  )
}
export function Confirm({
  text,
  accept,
  close,
}: {
  text: string
  accept: () => void
  close: () => void
}) {
  return (
    <Dialog title="Sign out?" close={close}>
      <p>{text}</p>
      <div className="row">
        <Button onClick={close}>Cancel</Button>
        <Button className="primary" onClick={accept}>
          Confirm sign out
        </Button>
      </div>
    </Dialog>
  )
}
export function Menu({
  label,
  trigger,
  children,
}: {
  label: string
  trigger: ReactNode
  children: ReactNode
}) {
  const [open, toggle] = useState(false)
  const ref = useRef<HTMLDivElement>(null)
  useEffect(() => {
    function outside(e: PointerEvent) {
      if (!ref.current?.contains(e.target as Node)) toggle(false)
    }
    document.addEventListener('pointerdown', outside)
    return () => document.removeEventListener('pointerdown', outside)
  }, [])
  return (
    <div
      ref={ref}
      className="menu"
      onBlur={(e) => {
        if (!e.currentTarget.contains(e.relatedTarget)) toggle(false)
      }}
      onKeyDown={(e) => {
        if (e.key === 'Escape') {
          toggle(false)
          ref.current?.querySelector('button')?.focus()
        }
      }}
    >
      <Button className="icon" aria-label={label} aria-expanded={open} onClick={() => toggle(!open)}>
        {trigger}
      </Button>
      <AnimatePresence>
        {open && (
          <motion.div
            className="drop"
            initial={{ opacity: 0, y: -6 }}
            animate={{ opacity: 1, y: 0 }}
            exit={{ opacity: 0 }}
            onClick={(e) => {
              if ((e.target as Element).closest('button,a')) toggle(false)
            }}
          >
            {children}
          </motion.div>
        )}
      </AnimatePresence>
    </div>
  )
}
export function Theme() {
  const [selected, setSelected] = useState(() => document.documentElement.dataset.theme ?? 'dark')
  const [preview, setPreview] = useState<string | null>(null)
  const apply = (id: string) => {
    document.documentElement.dataset.theme = id
    setSelected(id)
  }
  const previewTheme = premiumThemes.find((theme) => theme.id === preview) ??
    premiumThemes.find((theme) => theme.id === selected)
  const previewStyle = previewTheme ? {
    '--bg': previewTheme.tokens.bg,
    '--surface': previewTheme.tokens.surface,
    '--raised': previewTheme.tokens.raised,
    '--text': previewTheme.tokens.text,
    '--muted': previewTheme.tokens.muted,
    '--line': previewTheme.tokens.line,
    '--brand': previewTheme.tokens.brand,
    '--brand-ink': previewTheme.tokens.brandInk,
    '--accent': previewTheme.scheme === 'light' ? previewTheme.tokens.brandInk : previewTheme.tokens.brand,
    '--ok': previewTheme.tokens.ok,
    '--bad': previewTheme.tokens.bad,
    '--info': previewTheme.tokens.info,
  } as CSSProperties : undefined
  const restorePreview = () => {
    setPreview(null)
    document.documentElement.dataset.theme = selected
  }
  return (
    <Menu label="Theme" trigger={<Sun size={19} />}>
      <section className="theme-picker" aria-label="Appearance themes" onPointerLeave={restorePreview}
        onBlur={(event) => { if (!event.currentTarget.contains(event.relatedTarget as Node | null)) restorePreview() }}>
        <small>Premium themes</small>
        <div className="theme-gallery" role="group" aria-label="Premium themes">
          {premiumThemes.map((theme) => (
            <Button
              key={theme.id}
              className="theme-choice"
              aria-label={theme.name}
              aria-pressed={selected === theme.id}
              onPointerEnter={() => { setPreview(theme.id); document.documentElement.dataset.theme = theme.id }}
              onFocus={() => { setPreview(theme.id); document.documentElement.dataset.theme = theme.id }}
              onClick={() => apply(theme.id)}
            >
              <span className="theme-swatches" aria-hidden="true">
                <i style={{ background: theme.tokens.bg }} />
                <i style={{ background: theme.tokens.surface }} />
                <i style={{ background: theme.tokens.brand }} />
              </span>
              <span>{theme.name}</span>
            </Button>
          ))}
        </div>
        {previewTheme && (
          <div className="theme-live-preview" style={previewStyle} aria-live="polite" aria-label={`${previewTheme.name} theme preview`}>
            <strong>{previewTheme.name}</strong>
            <div className="theme-preview-card">
              <span>Gymvoryn appearance preview</span>
              <span className="theme-preview-value">Sample dashboard metric</span>
              <b aria-label="Preview only">—</b>
            </div>
          </div>
        )}
        <small>Classic appearance</small>
        <div className="theme-classic" role="group" aria-label="Classic appearance modes">
          {appearanceModes.map((mode) => {
            const Icon = mode === 'dark' ? Moon : mode === 'light' ? Sun : Monitor
            return <Button key={mode} aria-pressed={selected === mode} onClick={() => apply(mode)}>{<Icon size={16} />}{mode}</Button>
          })}
        </div>
      </section>
    </Menu>
  )
}
export function Tooltip({ text, children }: { text: string; children: ReactNode }) {
  return (
    <span className="tip" tabIndex={0}>
      {children}
      <span role="tooltip">{text}</span>
    </span>
  )
}
export function Table({ headers, rows }: { headers: string[]; rows: string[][] }) {
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(0)
  const filtered = rows.filter((row) => row.join(' ').toLowerCase().includes(search.toLowerCase()))
  const pages = Math.max(1, Math.ceil(filtered.length / 6))
  const current = Math.min(page, pages - 1)
  return (
    <Card>
      <Field
        type="search"
        id="search"
        icon={<Search />}
        label="Search"
        value={search}
        onChange={(e) => {
          setPage(0)
          setSearch(e.target.value)
        }}
      />
      <div className="table">
        <table>
          <thead>
            <tr>
              {headers.map((h) => (
                <th key={h}>{h}</th>
              ))}
            </tr>
          </thead>
          <tbody>
            {filtered.slice(6 * current, 6 * current + 6).map((row, i) => (
              <tr key={i}>
                {row.map((v, k) => (
                  <td key={k}>{v}</td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {!filtered.length && <p>No matching entries.</p>}
      <nav className="row" aria-label="Pagination">
        <Button disabled={!current} onClick={() => setPage(current - 1)}>
          <ArrowLeft size={16} />
          Previous
        </Button>
        <span>
          {current + 1} / {pages}
        </span>
        <Button disabled={current + 1 >= pages} onClick={() => setPage(current + 1)}>
          Next
          <ArrowRight size={16} />
        </Button>
      </nav>
    </Card>
  )
}
export class Boundary extends Component<{ children: ReactNode; reset: () => void }> {
  state = { failed: false }
  static getDerivedStateFromError() {
    return { failed: true }
  }
  componentDidCatch() {
    this.props.reset()
  }
  render() {
    return this.state.failed ? (
      <main className="empty">
        <h1>Something went wrong</h1>
        <Button onClick={() => location.reload()}>Reload securely</Button>
      </main>
    ) : (
      this.props.children
    )
  }
}
