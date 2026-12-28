import { randomBytes } from 'node:crypto'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

const nonce = randomBytes(24).toString('base64')
const target = process.env.PLATFORM_API_ORIGIN
if (target && new URL(target).protocol !== 'https:') throw Error('An HTTPS API origin is required')
const headers = {
  'X-Content-Type-Options': 'nosniff',
  'Content-Security-Policy': "frame-ancestors 'none'; object-src 'none'",
  'Referrer-Policy': 'no-referrer',
  'Permissions-Policy': 'camera=(), microphone=(), geolocation=()',
}
const proxy = target ? { '^/(api|health)/': { target, changeOrigin: true, secure: true } } : undefined
export default defineConfig({
  plugins: [
    react(),
    {
      name: 'development-refresh-nonce',
      apply: 'serve',
      transformIndexHtml: {
        order: 'pre',
        handler: (html) => html.replace("script-src 'self'", "script-src 'self' 'nonce-" + nonce + "'"),
      },
    },
  ],
  html: process.env.NODE_ENV === 'production' ? {} : { cspNonce: nonce },
  resolve: { preserveSymlinks: true },
  server: { proxy, headers },
  preview: { proxy, headers },
  test: { environment: 'jsdom', globals: false },
})
