import { act, renderHook } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { useDebouncedValue } from './useDebouncedValue'

export function performanceChecks() {
  afterEach(() => vi.useRealTimers())

  it('settles search keys only after the debounce window and cancels stale values', () => {
    vi.useFakeTimers()
    const { result, rerender } = renderHook(({ value }) => useDebouncedValue(value, 220), {
      initialProps: { value: '' },
    })
    expect(result.current).toBe('')

    rerender({ value: 's' })
    act(() => vi.advanceTimersByTime(100))
    rerender({ value: 'strength' })
    act(() => vi.advanceTimersByTime(219))
    expect(result.current).toBe('')
    act(() => vi.advanceTimersByTime(1))
    expect(result.current).toBe('strength')
  })
}
