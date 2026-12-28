export const regions = {
  'en-PK': { language: 'English · Pakistan', direction: 'ltr', heading: 'Regional format' },
  'ur-PK': { language: 'اردو · پاکستان', direction: 'rtl', heading: 'علاقائی ترتیب' },
} as const
export type Locale = keyof typeof regions
export const defaults = { currency: 'PKR', timeZone: 'Asia/Karachi' }
export function formatDate(value: string, locale: Locale, timeZone = defaults.timeZone) {
  return new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeStyle: 'short', timeZone }).format(
    new Date(value),
  )
}
export function formatAmount(value: number, locale: Locale, currency = defaults.currency) {
  return new Intl.NumberFormat(locale, { style: 'currency', currency }).format(value)
}
