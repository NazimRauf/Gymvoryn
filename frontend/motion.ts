export const animationModes = ['Disabled', 'Minimal', 'Smooth', 'Premium'] as const
export type AnimationMode = (typeof animationModes)[number]

export type MotionPolicy = {
  reducedMotion: 'always' | 'never'
  transition: { duration: number }
}

export function resolveMotionPolicy(mode: AnimationMode, prefersReducedMotion: boolean): MotionPolicy {
  if (prefersReducedMotion || mode === 'Disabled') {
    return { reducedMotion: 'always', transition: { duration: 0 } }
  }
  const duration = mode === 'Minimal' ? 0.08 : mode === 'Smooth' ? 0.18 : 0.3
  return { reducedMotion: 'never', transition: { duration } }
}

let currentMode: AnimationMode = 'Smooth'
const listeners = new Set<() => void>()

export function getAnimationMode() { return currentMode }
export function subscribeAnimationMode(listener: () => void) {
  listeners.add(listener)
  return () => { listeners.delete(listener) }
}

export function setAnimationMode(mode: AnimationMode) {
  if (!animationModes.includes(mode)) return
  currentMode = mode
  if (typeof document !== 'undefined') document.documentElement.dataset.motionMode = mode.toLowerCase()
  for (const listener of listeners) listener()
}
