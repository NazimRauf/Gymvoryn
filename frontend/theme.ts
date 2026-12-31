export type ThemeTokens = {
  bg: string
  surface: string
  raised: string
  text: string
  muted: string
  line: string
  brand: string
  brandInk: string
  ok: string
  bad: string
  info: string
}

export type PremiumTheme = { id: string; name: string; scheme: 'dark' | 'light'; tokens: ThemeTokens }

// Keep this catalog aligned with the semantic custom properties in portal.css.
export const premiumThemes: readonly PremiumTheme[] = [
  { id: 'midnight-gold', name: 'Midnight Gold', scheme: 'dark', tokens: { bg: '#11100c', surface: '#1d1a13', raised: '#2b2519', text: '#fff9eb', muted: '#d1c5a7', line: '#51452d', brand: '#f3c969', brandInk: '#4b3500', ok: '#75dfa5', bad: '#ff9c9c', info: '#9acbff' } },
  { id: 'ocean-blue', name: 'Ocean Blue', scheme: 'dark', tokens: { bg: '#071522', surface: '#0d2132', raised: '#153149', text: '#eef8ff', muted: '#b8cede', line: '#34536c', brand: '#63c7ff', brandInk: '#06466d', ok: '#75e0b0', bad: '#ff9eaa', info: '#93d8ff' } },
  { id: 'emerald-fitness', name: 'Emerald Fitness', scheme: 'dark', tokens: { bg: '#081a14', surface: '#10271e', raised: '#19372a', text: '#effcf5', muted: '#b6d6c4', line: '#365e49', brand: '#62dfa0', brandInk: '#075230', ok: '#80e5aa', bad: '#ff9da0', info: '#9dd7ff' } },
  { id: 'crimson-power', name: 'Crimson Power', scheme: 'dark', tokens: { bg: '#1b0b11', surface: '#2a1019', raised: '#3b1924', text: '#fff2f3', muted: '#e0bec5', line: '#67404c', brand: '#ff8198', brandInk: '#70172b', ok: '#83e0a4', bad: '#ff9ba2', info: '#a8d6ff' } },
  { id: 'royal-purple', name: 'Royal Purple', scheme: 'dark', tokens: { bg: '#130e22', surface: '#1d1732', raised: '#2b2245', text: '#f7f1ff', muted: '#cbc0e2', line: '#51456e', brand: '#c3a2ff', brandInk: '#48217e', ok: '#86e5ae', bad: '#ff9dae', info: '#a8d7ff' } },
  { id: 'cyber-neon', name: 'Cyber Neon', scheme: 'dark', tokens: { bg: '#080e12', surface: '#10191e', raised: '#19262b', text: '#f1fffd', muted: '#bdd3d0', line: '#3a5555', brand: '#71f4df', brandInk: '#064e48', ok: '#88edb3', bad: '#ff9db7', info: '#9ad8ff' } },
  { id: 'arctic-white', name: 'Arctic White', scheme: 'light', tokens: { bg: '#f1f7fb', surface: '#ffffff', raised: '#e2edf4', text: '#102635', muted: '#435f70', line: '#b4c7d2', brand: '#a6def2', brandInk: '#0b4965', ok: '#126443', bad: '#a52636', info: '#075b88' } },
  { id: 'luxury-rose', name: 'Luxury Rose', scheme: 'dark', tokens: { bg: '#1b1018', surface: '#291622', raised: '#392030', text: '#fff3f8', muted: '#dfc1ce', line: '#674657', brand: '#f2a0c1', brandInk: '#702647', ok: '#84dfa9', bad: '#ffa1a7', info: '#a8d7ff' } },
  { id: 'titanium-gray', name: 'Titanium Gray', scheme: 'dark', tokens: { bg: '#11161a', surface: '#1b2228', raised: '#28323a', text: '#f4f8fb', muted: '#c1cbd2', line: '#4c5a63', brand: '#b4d0df', brandInk: '#304a57', ok: '#7ce1ad', bad: '#ff9ea4', info: '#a2d7ff' } },
  { id: 'sunset-orange', name: 'Sunset Orange', scheme: 'dark', tokens: { bg: '#1c110a', surface: '#2b1a10', raised: '#3b2516', text: '#fff5ec', muted: '#e0c6ae', line: '#684a31', brand: '#ffb675', brandInk: '#733409', ok: '#7fe0a7', bad: '#ff9ba4', info: '#a5d7ff' } },
] as const

export const appearanceModes = ['dark', 'light', 'system'] as const
export type AppearanceMode = (typeof appearanceModes)[number]

function linear(value: number) {
  const channel = value / 255
  return channel <= 0.04045 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4
}

function luminance(hex: string) {
  const value = hex.replace('#', '')
  const channels = [0, 2, 4].map((offset) => Number.parseInt(value.slice(offset, offset + 2), 16))
  return 0.2126 * linear(channels[0]!) + 0.7152 * linear(channels[1]!) + 0.0722 * linear(channels[2]!)
}

export function contrastRatio(first: string, second: string) {
  const values = [luminance(first), luminance(second)].sort((a, b) => b - a)
  return (values[0]! + 0.05) / (values[1]! + 0.05)
}

export function hasReadableThemeText(theme: PremiumTheme) {
  const accent = theme.scheme === 'light' ? theme.tokens.brandInk : theme.tokens.brand
  return [theme.tokens.bg, theme.tokens.surface, theme.tokens.raised].every((background) =>
    contrastRatio(theme.tokens.text, background) >= 4.5 &&
    contrastRatio(theme.tokens.muted, background) >= 4.5 &&
    contrastRatio(accent, background) >= 4.5,
  ) && contrastRatio(theme.tokens.brandInk, theme.tokens.brand) >= 4.5
}
