import { useEffect, useState } from 'react'

/** Keep controlled input feedback immediate while limiting query-key churn. */
export function useDebouncedValue<T>(value: T, delayMs = 220): T {
  const [settled, setSettled] = useState(value)

  useEffect(() => {
    const timer = window.setTimeout(() => setSettled(value), delayMs)
    return () => window.clearTimeout(timer)
  }, [value, delayMs])

  return settled
}
