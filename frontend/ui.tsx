import { Component, useCallback, useEffect, useRef, useState } from 'react'
import type { ComponentProps, CSSProperties, ReactNode } from 'react'
import { AnimatePresence, motion } from 'motion/react'
import type { Session } from './client'
import { appearanceModes, premiumThemes } from './theme'
import { animationModes, getAnimationMode, setAnimationMode, subscribeAnimationMode } from './motion'
import { useSyncExternalStore } from 'react'
import { accountAppearancePendingKey, readPendingAccountAppearance, syncPendingAccountAppearance, writePendingAccountAppearance } from './appearanceSync'
import {
  ArrowLeft,
  ArrowRight,
  Check,
  ChevronDown,
  Dumbbell,
  Eye,
  EyeOff,
  Inbox,
  LoaderCircle,
  Monitor,
  Mountain,
  Moon,
  Search,
  Sun,
  X,
} from 'lucide-react'

export function Brand() {
  const [mark, setMark] = useState(() => document.documentElement.dataset.brandLogo ?? 'monogram')
  useEffect(() => {
    const update = () => setMark(document.documentElement.dataset.brandLogo ?? 'monogram')
    window.addEventListener('gymvoryn-appearance', update)
    return () => window.removeEventListener('gymvoryn-appearance', update)
  }, [])
  return (
    <div className="brand">
      {mark === 'mountain' ? <Mountain width="43" height="38" aria-hidden="true" /> :
        mark === 'strength' ? <Dumbbell width="43" height="38" aria-hidden="true" /> :
          <img width="43" height="38" alt="" src="/favicon.svg" />}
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
type AppearanceView = {
  effectiveTheme: string
  themeSource: string
  accountTheme: string | null
  branchTheme: string | null
  tenantTheme: string | null
  brandColors: Record<string, string>
  brandSource: string
  tenantColors: Record<string, string>
  branchColors: Record<string, string>
  accountVersion: number
  branchVersion: number | null
  tenantVersion: number
  logoId: 'monogram' | 'mountain' | 'strength' | null
  animationMode: typeof animationModes[number]
}
type ThemeCache = { effectiveTheme: string; brandColors: Record<string, string>; logoId?: string | null; animationMode?: string }
const brandProperties: Record<string, string> = {
  background: '--bg', surface: '--surface', text: '--text', muted: '--muted', accent: '--accent',
  brand: '--brand', brandInk: '--brand-ink', success: '--ok', warning: '--warning', danger: '--bad', info: '--info',
}
function applyBrandColors(colors: Record<string, string>) {
  for (const [name, property] of Object.entries(brandProperties)) {
    const value = colors[name]
    if (/^#[\da-f]{6}$/i.test(value ?? '')) document.documentElement.style.setProperty(property, value!)
    else document.documentElement.style.removeProperty(property)
  }
}
function applyThemeDocument(theme: string) {
  document.documentElement.dataset.theme = theme
}
function applyBrandLogo(value: string | null | undefined) {
  document.documentElement.dataset.brandLogo = value === 'mountain' || value === 'strength' ? value : 'monogram'
  window.dispatchEvent(new Event('gymvoryn-appearance'))
}
function validTheme(value: unknown): value is string {
  return typeof value === 'string' && [...premiumThemes.map((theme) => theme.id), ...appearanceModes].includes(value)
}
export function Theme({ session, branch, page = false }: { session?: Session; branch?: string; page?: boolean }) {
  const [selected, setSelected] = useState(() => document.documentElement.dataset.theme ?? 'dark')
  const appliedCacheKey = useRef<string | null | undefined>(undefined)
  const selectedAnimation = useSyncExternalStore(subscribeAnimationMode, getAnimationMode, getAnimationMode)
  const [appearance, setAppearance] = useState<AppearanceView>()
  const [brandColors, setBrandColors] = useState<Record<string, string>>({})
  const [brandTarget, setBrandTarget] = useState<'tenant' | 'branch'>('tenant')
  const [saveStatus, setSaveStatus] = useState('')
  const [preview, setPreview] = useState<string | null>(null)
  const identity = session?.snapshot().user
  const realm = session?.platform ? 'platform' : 'cloud'
  const cacheKey = identity ? `gymvoryn-appearance-v1:${identity.tenantId ?? 'platform'}:${identity.userId}:${branch ?? 'all'}` : null
  const pendingKey = identity && session && !session.local
    ? accountAppearancePendingKey({ realm, tenantId: identity.tenantId, accountId: identity.userId }) : null
  const remember = useCallback((value: ThemeCache) => {
    if (!cacheKey) return
    try {
      localStorage.setItem(cacheKey, JSON.stringify(value))
      window.dispatchEvent(new Event('gymvoryn-appearance-cache'))
    } catch { /* Appearance cache is optional. */ }
  }, [cacheKey])
  const refreshAppearance = async () => {
    if (!session || session.local) return
    const route = session.platform ? 'appearance' : `gym/appearance${branch ? `?branch=${encodeURIComponent(branch)}` : ''}`
    const value = await session.appearance<AppearanceView>(route)
    setAppearance(value)
    const resolvedColors = value.brandColors ?? {}
    setBrandColors(brandTarget === 'branch' ? value.branchColors ?? {} : value.tenantColors ?? {})
    setSelected(value.effectiveTheme)
    applyThemeDocument(value.effectiveTheme)
    applyBrandColors(resolvedColors)
    applyBrandLogo(value.logoId)
    if (animationModes.includes(value.animationMode)) setAnimationMode(value.animationMode)
    remember({ effectiveTheme: value.effectiveTheme, brandColors: resolvedColors, logoId: value.logoId, animationMode: value.animationMode })
    return value
  }
  useEffect(() => {
    if (appliedCacheKey.current !== cacheKey) {
      appliedCacheKey.current = cacheKey
      applyThemeDocument('system')
      // Reset account/branch scope before its asynchronous refresh.
      setSelected('system')
      applyBrandColors({})
      applyBrandLogo('monogram')
      setAnimationMode('Smooth')
    }
    if (!session || !cacheKey) return
    let active = true
    try {
      const raw = localStorage.getItem(cacheKey)
      if (raw) {
        const cached = JSON.parse(raw) as Partial<ThemeCache>
        if (validTheme(cached.effectiveTheme)) {
          applyThemeDocument(cached.effectiveTheme)
          // Hydrate the cached selection before the asynchronous preference request.
          // eslint-disable-next-line react-hooks/set-state-in-effect
          setSelected(cached.effectiveTheme)
          applyBrandColors(cached.brandColors ?? {})
          setBrandColors(cached.brandColors ?? {})
          applyBrandLogo(cached.logoId)
          if (animationModes.includes(cached.animationMode as typeof animationModes[number]))
            setAnimationMode(cached.animationMode as typeof animationModes[number])
        }
      }
    } catch { /* Ignore a damaged or unavailable non-sensitive theme cache. */ }
    if (!session.local) {
      const route = session.platform
        ? 'appearance'
        : `gym/appearance${branch ? `?branch=${encodeURIComponent(branch)}` : ''}`
      void session.appearance<AppearanceView>(route, undefined, undefined,
        { userId: identity!.userId, tenantId: identity!.tenantId, platform: session.platform }).then(async (value) => {
        if (!active || !validTheme(value.effectiveTheme)) return
        let resolved = value
        if (pendingKey && identity) {
          const queued = readPendingAccountAppearance(localStorage, pendingKey)
          const syncResult = await syncPendingAccountAppearance({
            storage: localStorage,
            key: pendingKey,
            authenticated: { realm, tenantId: identity.tenantId, accountId: identity.userId },
            serverVersion: value.accountVersion,
            save: (pending) => session.appearance<{ version: number }>(
              session.platform ? 'appearance/account' : 'gym/appearance/account',
              { themeId: pending.themeId, animationMode: pending.animationMode, version: pending.baseVersion },
              undefined,
              { userId: identity.userId, tenantId: identity.tenantId, platform: session.platform },
            ),
          })
          if (syncResult === 'synced' && queued) resolved = { ...value,
            effectiveTheme: queued.themeId,
            accountTheme: queued.themeId,
            accountVersion: value.accountVersion + 1,
            animationMode: animationModes.includes(queued.animationMode as typeof animationModes[number])
              ? queued.animationMode as typeof animationModes[number] : value.animationMode,
            themeSource: 'account',
          }
          else if (syncResult === 'conflict') setSaveStatus('A pending account appearance change conflicts with a newer server version. Choose a theme again to apply it safely.')
          else if (syncResult === 'failed') setSaveStatus('A pending account appearance change could not be synchronized. It remains on this device for a later authenticated session.')
        }
        if (!active) return
        const resolvedColors = resolved.brandColors ?? {}
        setAppearance(resolved)
        setBrandColors(brandTarget === 'branch' ? resolved.branchColors ?? {} : resolved.tenantColors ?? {})
        setSelected(resolved.effectiveTheme)
        applyThemeDocument(resolved.effectiveTheme)
        applyBrandColors(resolvedColors)
        applyBrandLogo(resolved.logoId)
        if (animationModes.includes(resolved.animationMode)) setAnimationMode(resolved.animationMode)
        remember({ effectiveTheme: resolved.effectiveTheme, brandColors: resolvedColors, logoId: resolved.logoId, animationMode: resolved.animationMode })
      }).catch(() => { if (active) setSaveStatus('Using the last saved appearance on this device.') })
    }
    return () => { active = false }
  }, [session, branch, cacheKey, brandTarget, remember])
  const apply = async (id: string) => {
    applyThemeDocument(id)
    setSelected(id)
    if (!session || !identity || !cacheKey) return
    if (session.local) {
      remember({ effectiveTheme: id, brandColors: appearance?.brandColors ?? {}, logoId: appearance?.logoId, animationMode: selectedAnimation })
      setSaveStatus('This theme is active on this device. Account changes require an online session.')
      return
    }
    setSaveStatus('Saving your account preference…')
    const route = session.platform ? 'appearance/account' : 'gym/appearance/account'
    try {
      const result = await session.appearance<{ version: number }>(route, {
        themeId: id, animationMode: selectedAnimation, version: appearance?.accountVersion ?? 0,
      })
      setAppearance((current) => current ? { ...current, effectiveTheme: id, themeSource: 'account', accountTheme: id,
        accountVersion: result.version, animationMode: selectedAnimation } : current)
      applyBrandColors(appearance?.brandColors ?? {})
      remember({ effectiveTheme: id, brandColors: appearance?.brandColors ?? {}, logoId: appearance?.logoId, animationMode: selectedAnimation })
      setSaveStatus('Account appearance saved.')
    } catch {
      remember({ effectiveTheme: id, brandColors: appearance?.brandColors ?? {}, logoId: appearance?.logoId, animationMode: selectedAnimation })
      if (pendingKey) {
        try { writePendingAccountAppearance(localStorage, pendingKey, { realm, tenantId: identity.tenantId,
          accountId: identity.userId, themeId: id, animationMode: selectedAnimation, baseVersion: appearance?.accountVersion ?? 0 }) }
        catch { /* Local cache failure must not affect authentication or account state. */ }
      }
      setSaveStatus(pendingKey
        ? 'The account update did not complete. This appearance change is queued for this account and will retry after an authenticated connection.'
        : 'This theme is active on this device. Account changes require an online session.')
    }
  }
  const saveAnimationMode = async (mode: typeof animationModes[number]) => {
    setAnimationMode(mode)
    const cached = { effectiveTheme: selected, brandColors: appearance?.brandColors ?? {}, logoId: appearance?.logoId, animationMode: mode }
    remember(cached)
    if (!session || !identity || session.local) {
      if (session?.local) setSaveStatus('Animation preference is saved on this device. Account sync requires an online session.')
      return
    }
    const route = session.platform ? 'appearance/account' : 'gym/appearance/account'
    try {
      const result = await session.appearance<{ version: number }>(route, {
        themeId: appearance?.accountTheme ?? null, animationMode: mode, version: appearance?.accountVersion ?? 0,
      })
      setAppearance((current) => current ? { ...current, animationMode: mode, accountVersion: result.version } : current)
      setSaveStatus('Animation preference saved to your account.')
    } catch {
      if (pendingKey && identity) {
        try { writePendingAccountAppearance(localStorage, pendingKey, { realm, tenantId: identity.tenantId,
          accountId: identity.userId, themeId: appearance?.accountTheme ?? selected, animationMode: mode,
          baseVersion: appearance?.accountVersion ?? 0 }) }
        catch { /* Optional preference cache only. */ }
      }
      setSaveStatus(pendingKey
        ? 'The account update did not complete. This animation preference is queued for this account and will retry after an authenticated connection.'
        : 'Animation preference is active on this device. Account sync requires an online session.')
    }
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
    applyThemeDocument(selected)
    applyBrandColors(appearance?.brandColors ?? {})
  }
  const showPreview = (id: string) => {
    setPreview(id)
    applyThemeDocument(id)
    applyBrandColors({})
  }
  const controls = (
      <section className={page ? 'theme-picker appearance-settings' : 'theme-picker'} aria-label="Appearance themes" onPointerLeave={restorePreview}
        onBlur={(event) => { if (!event.currentTarget.contains(event.relatedTarget as Node | null)) restorePreview() }}>
        <small>Premium themes</small>
        <div className="theme-gallery" role="group" aria-label="Premium themes">
          {premiumThemes.map((theme) => (
            <Button
              key={theme.id}
              className="theme-choice"
              aria-label={theme.name}
              aria-pressed={selected === theme.id}
              onPointerEnter={() => showPreview(theme.id)}
              onFocus={() => showPreview(theme.id)}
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
        {appearance && <small>Effective source: {appearance.themeSource}. Tenant branding source: {appearance.brandSource}.</small>}
        {saveStatus && <small role="status">{saveStatus}</small>}
        {identity && !session?.platform && appearance && (identity.permissions.includes('settings.configure') ||
            (identity.role === 'GymOwner' && identity.permissions.includes('branches.configure') && branch)) && (
          <div className="theme-classic" role="group" aria-label="Brand defaults">
            {identity.role === 'GymOwner' && branch && <label className="brand-color-target">Brand scope
              <select aria-label="Brand scope" value={brandTarget} onChange={(event) => {
                const target = event.target.value === 'branch' ? 'branch' : 'tenant'
                setBrandTarget(target)
                const colors = target === 'branch' ? appearance.branchColors : appearance.tenantColors
                setBrandColors(colors)
                applyBrandColors({ ...appearance.tenantColors, ...colors })
              }}>
                <option value="tenant">Gym</option><option value="branch">This branch</option>
              </select>
            </label>}
            {['brand','brandInk','background','surface','text','muted'].map((name) => {
              const theme = premiumThemes.find((item) => item.id === selected)
              const fallback = name === 'brandInk' ? theme?.tokens.brandInk :
                name === 'brand' ? theme?.tokens.brand : name === 'background' ? theme?.tokens.bg :
                  name === 'surface' ? theme?.tokens.surface : name === 'text' ? theme?.tokens.text : theme?.tokens.muted
              return <label key={name} className="brand-color-field">{name}
                <input aria-label={`${name} brand color`} type="color" value={brandColors[name] ?? fallback ?? '#222222'}
                  onChange={(event) => {
                    const next = { ...brandColors, [name]: event.target.value.toUpperCase() }
                    setBrandColors(next)
                    applyBrandColors(next)
                  }} />
              </label>
            })}
            {brandTarget === 'tenant' && <label className="brand-color-field">Gym logo mark
              <select aria-label="Gym logo mark" value={appearance.logoId ?? 'monogram'} onChange={(event) => {
                const logoId = event.target.value === 'mountain' || event.target.value === 'strength' ? event.target.value : 'monogram'
                applyBrandLogo(logoId)
                setAppearance((current) => current ? { ...current, logoId } : current)
              }}>
                <option value="monogram">Gymvoryn monogram</option>
                <option value="mountain">Mountain</option>
                <option value="strength">Strength</option>
              </select>
            </label>}
            {brandTarget === 'tenant' && identity.permissions.includes('settings.configure') && <Button onClick={() => {
              void session.appearance<{ version: number }>('gym/appearance/tenant', { themeId: selected, brandColors, logoId: appearance.logoId,
                version: appearance.tenantVersion }).then((result) => {
                  setAppearance((current) => current ? { ...current, tenantVersion: result.version, tenantTheme: selected,
                    tenantColors: brandColors, brandColors: { ...brandColors, ...current.branchColors }, brandSource: 'tenant', logoId: appearance.logoId } : current)
                  const effectiveColors = { ...brandColors, ...appearance.branchColors }
                  applyBrandColors(effectiveColors)
                  applyBrandLogo(appearance.logoId)
                  remember({ effectiveTheme: selected, brandColors: effectiveColors, logoId: appearance.logoId,
                    animationMode: appearance.animationMode })
                  setSaveStatus('Gym default saved.')
                }).catch(() => setSaveStatus('Could not save the gym default.'))
            }}>Save gym defaults</Button>}
            {brandTarget === 'branch' && identity.role === 'GymOwner' && identity.permissions.includes('branches.configure') && branch && <Button onClick={() => {
              void session.appearance<{ version: number }>(`gym/appearance/branches/${encodeURIComponent(branch)}`, {
                themeId: selected, brandColors, version: appearance.branchVersion ?? 0,
              }).then((result) => {
                const effectiveColors = { ...appearance.tenantColors, ...brandColors }
                setAppearance((current) => current ? { ...current, branchVersion: result.version, branchTheme: selected,
                  branchColors: brandColors, brandColors: effectiveColors, brandSource: 'branch' } : current)
                applyBrandColors(effectiveColors)
                remember({ effectiveTheme: selected, brandColors: effectiveColors, logoId: appearance.logoId,
                  animationMode: appearance.animationMode })
                setSaveStatus('Branch default saved.')
              }).catch(() => setSaveStatus('Could not save the branch default.'))
            }}>Save branch defaults</Button>}
            {brandTarget === 'tenant' && identity.permissions.includes('settings.configure') && <Button onClick={() => {
              void session.appearance('gym/appearance/tenant', { reset: true, version: appearance.tenantVersion })
                .then(async () => { await refreshAppearance(); setSaveStatus('Gym appearance reset.') })
                .catch(() => setSaveStatus('Could not reset the gym appearance.'))
            }}>Reset gym defaults</Button>}
            {brandTarget === 'branch' && identity.role === 'GymOwner' && identity.permissions.includes('branches.configure') && branch && <Button onClick={() => {
              void session.appearance(`gym/appearance/branches/${encodeURIComponent(branch)}`, {
                reset: true, version: appearance.branchVersion ?? 0,
              }).then(async () => { await refreshAppearance(); setSaveStatus('Branch appearance reset.') })
                .catch(() => setSaveStatus('Could not reset the branch appearance.'))
            }}>Reset branch default</Button>}
          </div>
        )}
        {identity && <Button onClick={() => {
          const route = session?.platform ? 'appearance/account' : 'gym/appearance/account'
          void session?.appearance(route, { themeId: null, reset: true, version: appearance?.accountVersion ?? 0 })
            .then(async () => {
              await refreshAppearance()
              setSaveStatus('Account override reset to the effective inherited appearance.')
            })
            .catch(() => setSaveStatus('Could not reset the account appearance.'))
        }}>Reset account to inherited appearance</Button>}
        <small>Classic appearance</small>
        <div className="theme-classic" role="group" aria-label="Classic appearance modes">
          {appearanceModes.map((mode) => {
            const Icon = mode === 'dark' ? Moon : mode === 'light' ? Sun : Monitor
            return <Button key={mode} aria-pressed={selected === mode} onClick={() => apply(mode)}>{<Icon size={16} />}{mode}</Button>
          })}
        </div>
        <small>Animation</small>
        <div className="theme-classic" role="group" aria-label="Animation intensity">
          {animationModes.map((mode) => (
            <Button key={mode} aria-pressed={selectedAnimation === mode} onClick={() => void saveAnimationMode(mode)}>{mode}</Button>
          ))}
        </div>
      </section>
  )
  return page ? <div className="appearance-page">
    <header className="appearance-heading">
      <span className="eyebrow">Personalize your workspace</span>
      <h2>Appearance &amp; personalization</h2>
      <p>Choose a theme for your account. Authorized gym owners can also set shared gym or branch branding.</p>
      {session?.local && <p className="appearance-offline" role="status">Offline: changes are saved on this device only. They are not synchronized to the gym or other computers.</p>}
      {!session?.local && <p className="appearance-offline">Your account theme is stored with your account. Gym and branch defaults require the appropriate owner permissions.</p>}
    </header>
    {controls}
  </div> : <Menu label="Theme" trigger={<Sun size={19} />}>{controls}</Menu>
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
