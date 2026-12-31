import { lazy, Suspense, useEffect, useState, useSyncExternalStore } from 'react'
import { QueryClientProvider, useQuery } from '@tanstack/react-query'
import { MotionConfig } from 'motion/react'
import LoginPage from './Login'
import { Session, type PortalPath } from './client'
import { Boundary, Skeleton } from './ui'
import { getAnimationMode, resolveMotionPolicy, subscribeAnimationMode } from './motion'
import './portal.css'

const Workspace = lazy(() => import('./Workspace'))
function Content({ session }: { session: Session }) {
  const state = useSyncExternalStore(session.subscribe, session.snapshot)
  const live = useQuery({
    queryKey: ['live'],
    queryFn: ({ signal }) => session.health('live', signal),
    refetchInterval: 30000,
  })
  useEffect(() => {
    function focus() {
      if (!document.hidden) void session.check()
    }
    function hide() {
      session.clear()
    }
    window.addEventListener('focus', focus)
    window.addEventListener('pagehide', hide)
    document.addEventListener('visibilitychange', focus)
    const poll = setInterval(focus, 60000)
    return () => {
      clearInterval(poll)
      window.removeEventListener('focus', focus)
      window.removeEventListener('pagehide', hide)
      document.removeEventListener('visibilitychange', focus)
    }
  }, [session])
  if (!state.user) return <LoginPage session={session} live={live.data} />
  return (
    <Suspense fallback={<Skeleton />}>
      <Workspace
        key={state.user.userId}
        session={session}
        user={state.user}
        live={live.data}
        expires={state.expires!}
      />
    </Suspense>
  )
}

export default function Portal({ path, local }: { path: PortalPath; local: boolean }) {
  const [session] = useState(() => new Session(path, local))
  const mode = useSyncExternalStore(subscribeAnimationMode, getAnimationMode, getAnimationMode)
  const [prefersReducedMotion, setPrefersReducedMotion] = useState(() =>
    typeof window !== 'undefined' && window.matchMedia('(prefers-reduced-motion: reduce)').matches,
  )
  useEffect(() => {
    const media = window.matchMedia('(prefers-reduced-motion: reduce)')
    const update = () => setPrefersReducedMotion(media.matches)
    update()
    media.addEventListener('change', update)
    return () => media.removeEventListener('change', update)
  }, [])
  const motionPolicy = resolveMotionPolicy(mode, prefersReducedMotion)
  return (
    <Boundary reset={session.clear}>
      <QueryClientProvider client={session.query}>
        <MotionConfig reducedMotion={motionPolicy.reducedMotion} transition={motionPolicy.transition}>
          <Content session={session} />
        </MotionConfig>
      </QueryClientProvider>
    </Boundary>
  )
}
