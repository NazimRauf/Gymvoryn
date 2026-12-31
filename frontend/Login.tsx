import { useEffect, useRef, useState } from 'react'
import { OfflineStatus } from './Licenses'
import Activation from './Activation'
import type { FormEvent } from 'react'
import { motion, useReducedMotion } from 'motion/react'
import {
  ArrowLeft,
  ArrowRight,
  Building2,
  Fingerprint,
  KeyRound,
  LockKeyhole,
  ShieldCheck,
  Smartphone,
  UserRound,
} from 'lucide-react'
import { safeError, type Session } from './client'
import { Brand, Button, Field, Notice, Status, Theme } from './ui'

type Stage = 'login' | 'factor' | 'invite' | 'setup' | 'codes'
const uuid = /^[a-f\d]{8}-(?:[a-f\d]{4}-){3}[a-f\d]{12}$/i
const validPassword = (s: string) => s.length >= 15 && s.length <= 128 && new Set(s).size >= 5

export default function LoginPage({ session, live }: { session: Session; live?: boolean }) {
  const [stage, setStage] = useState<Stage>('login')
  const [tenant, setTenant] = useState('')
  const [name, setName] = useState('')
  const [password, setPassword] = useState('')
  const [code, setCode] = useState('')
  const [token, setToken] = useState('')
  const [seed, setSeed] = useState('')
  const [codes, setCodes] = useState<string[]>([])
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [recovery, setRecovery] = useState(false)
  const art = useRef<HTMLDivElement>(null)
  const heading = useRef<HTMLHeadingElement>(null)
  const reduced = useReducedMotion()
  const { platform, local } = session
  const reason = session.snapshot().reason
  const expired = reason === 'expired'
  const title = expired
    ? 'Session expired'
    : stage === 'login'
      ? 'Welcome back'
      : stage === 'factor'
        ? recovery
          ? 'Recovery code'
          : 'Verify your identity'
        : stage === 'invite'
          ? 'Activate account'
          : stage === 'setup'
            ? 'Set up authenticator'
            : 'Save recovery codes'
  const subtitle = expired
    ? 'Sign in again to continue securely.'
    : stage === 'login'
      ? platform
        ? 'Sign in to the platform administration console.'
        : 'Sign in to your gym workspace.'
      : stage === 'factor'
        ? recovery
          ? 'Enter one unused 64-character recovery code.'
          : 'Enter the six-digit code from your authenticator app.'
        : stage === 'invite'
          ? 'Enter the details from your private invitation.'
          : stage === 'setup'
            ? 'Add this setup key to your authenticator, then choose a password.'
            : 'Keep these one-use codes somewhere secure. You will not see them again.'
  useEffect(() => {
    if (reduced) return
    let stop: (() => void) | undefined
    let mounted = true
    void import('gsap').then(({ gsap }) => {
      if (!mounted || !art.current) return
      const animation = gsap.fromTo(
        art.current,
        { scale: 1 },
        { scale: 1.05, duration: 22, repeat: -1, yoyo: true, ease: 'sine.inOut' },
      )
      stop = () => animation.revert()
    })
    return () => {
      mounted = false
      stop?.()
    }
  }, [reduced])
  useEffect(() => {
    heading.current?.focus({ preventScroll: true })
  }, [stage])
  function reset(invite = false) {
    session.clear()
    setStage(invite ? 'invite' : 'login')
    setError('')
    setName('')
    setPassword('')
    setCode('')
    setToken('')
    setSeed('')
    setCodes([])
    setRecovery(false)
  }
  async function submit(e: FormEvent) {
    e.preventDefault()
    if (busy) return
    if (expired || stage === 'codes') {
      reset()
      return
    }
    setError('')
    const tenantId = platform ? null : tenant.trim()
    const invitation = { tenantId, userId: name.trim(), token: token.trim() }
    if (!platform && !uuid.test(tenantId!)) return setError('Enter the full gym ID from your administrator.')
    if (stage === 'login') {
      if (!name.trim() || !password) return setError('Enter your login and password.')
      setStage('factor')
      return
    }
    if (stage === 'invite' && (!uuid.test(invitation.userId) || !/^[\da-f]{64}$/i.test(invitation.token)))
      return setError('Check your user ID and invitation token.')
    if (stage === 'setup' && !validPassword(password))
      return setError('Use 15–128 characters with at least five distinct characters.')
    if (stage !== 'invite' && !(recovery ? /^[\da-f]{64}$/i : /^\d{6}$/).test(code.trim()))
      return setError(recovery ? 'Enter a valid recovery code.' : 'Enter exactly six digits.')
    setBusy(true)
    try {
      if (stage === 'invite') {
        setSeed(await session.enroll(invitation))
        setStage('setup')
      } else if (stage === 'setup') {
        setCodes(await session.activate(invitation, password, code))
        setPassword('')
        setCode('')
        setToken('')
        setSeed('')
        setStage('codes')
      } else {
        await session.login({ tenantId, loginName: name.trim(), password, code: code.trim() })
      }
    } catch (err) {
      setCode('')
      setError(safeError(err))
    } finally {
      setBusy(false)
    }
  }
  const first = stage === 'login' || stage === 'invite'
  const hero = platform ? 'Platform console' : 'Gym portal'
  return (
    <main className="login">
      <section className="visual" aria-label="Gymvoryn">
        <div ref={art} className="photo" />
        <Brand />
        <div className="slogan">
          <div className="slash">
            <i />
            <i />
            <i />
          </div>
          <div>
            Power your
            <br />
            <em>fitness business.</em>
          </div>
        </div>
      </section>
      <div className="access">
        <header>
          <div className="mobileLogo">
            <Brand />
          </div>
          <Theme session={session} />
        </header>
        <div className="center">
          {local ? (
            <>
              <Activation />
              <OfflineStatus session={session} />
            </>
          ) : (
            <motion.form
              key={stage}
              noValidate
              onSubmit={submit}
              initial={{ opacity: 0, y: 10 }}
              animate={{ opacity: 1, y: 0 }}
            >
              <div className="eyebrow">
                {platform ? <ShieldCheck size={18} /> : <Fingerprint size={19} />}
                {hero}
              </div>
              <h1 ref={heading} tabIndex={-1}>
                {title}
              </h1>
              <p>{subtitle}</p>
              {reason === 'changed' && <p role="status">Password changed. Sign in with your new password.</p>}
              {reason === 'unconfirmed' && (
                <Notice text="Signed out on this device. Server revocation could not be confirmed." />
              )}
              {expired ? (
                <Button className="primary wide" type="submit">
                  Back to sign in <ArrowRight size={19} />
                </Button>
              ) : (
                <>
                  {first && !platform && (
                    <Field
                      label="Gym ID"
                      id="gym"
                      icon={<Building2 />}
                      autoComplete="organization"
                      placeholder="Enter your gym ID"
                      value={tenant}
                      onChange={(e) => setTenant(e.target.value)}
                    />
                  )}
                  {first && (
                    <Field
                      label={stage === 'login' ? 'Email or username' : 'User ID'}
                      id="login"
                      icon={<UserRound />}
                      autoComplete={stage === 'login' ? 'username' : 'off'}
                      placeholder={stage === 'login' ? 'Enter email or username' : 'Enter your user ID'}
                      value={name}
                      onChange={(e) => setName(e.target.value)}
                    />
                  )}
                  {stage === 'invite' && (
                    <Field
                      label="Invitation token"
                      type="password"
                      id="invite"
                      icon={<KeyRound />}
                      autoComplete="off"
                      value={token}
                      onChange={(e) => setToken(e.target.value)}
                    />
                  )}
                  {stage === 'setup' && (
                    <div className="secret">
                      <strong>Setup key</strong>
                      <code>{seed}</code>
                    </div>
                  )}
                  {(stage === 'login' || stage === 'setup') && (
                    <Field
                      label={stage === 'login' ? 'Password' : 'New password'}
                      id="password"
                      icon={<LockKeyhole />}
                      type="password"
                      placeholder={stage === 'login' ? 'Enter your password' : 'At least 15 characters'}
                      autoComplete={stage === 'login' ? 'current-password' : 'new-password'}
                      value={password}
                      onChange={(e) => setPassword(e.target.value)}
                    />
                  )}
                  {(stage === 'factor' || stage === 'setup') && (
                    <Field
                      id="code"
                      label={recovery ? 'Recovery code' : 'Authenticator code'}
                      inputMode={recovery ? 'text' : 'numeric'}
                      type={recovery ? 'password' : 'text'}
                      autoComplete="one-time-code"
                      icon={<Smartphone />}
                      value={code}
                      maxLength={recovery ? 64 : 6}
                      onChange={(e) => setCode(e.target.value)}
                    />
                  )}
                  {stage === 'codes' && (
                    <div className="secret">
                      {codes.map((c) => (
                        <code key={c}>{c}</code>
                      ))}
                      <p>Wait for a fresh authenticator code before signing in.</p>
                    </div>
                  )}
                  <Notice text={error} />
                  <Button className="primary wide" type="submit" busy={busy}>
                    {
                      {
                        login: 'Continue',
                        factor: 'Sign in',
                        invite: 'Continue',
                        setup: 'Activate account',
                        codes: 'I saved my codes',
                      }[stage]
                    }
                    <ArrowRight size={20} />
                  </Button>
                  {stage === 'login' ? (
                    <div className="join">
                      Have an invitation?{' '}
                      <Button disabled={busy} onClick={() => reset(true)}>
                        Activate account
                      </Button>
                    </div>
                  ) : (
                    stage !== 'codes' && (
                      <div className="row below">
                        <Button disabled={busy} onClick={() => reset()}>
                          <ArrowLeft size={15} /> Back
                        </Button>
                        {stage === 'factor' && (
                          <Button
                            disabled={busy}
                            onClick={() => {
                              setRecovery(!recovery)
                              setCode('')
                              setError('')
                            }}
                          >
                            {recovery ? 'Use authenticator' : 'Use recovery code'}
                          </Button>
                        )}
                      </div>
                    )
                  )}
                </>
              )}
            </motion.form>
          )}
        </div>
        <footer>
          <Status good={live}>
            {local ? 'Local' : 'Cloud'} API{' '}
            {live === undefined ? 'checking' : live ? 'online' : 'unavailable'}
          </Status>
          <span>
            <ShieldCheck size={15} />
            Secure access
          </span>
        </footer>
      </div>
    </main>
  )
}
