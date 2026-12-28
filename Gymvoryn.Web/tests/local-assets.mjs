import { chromium } from 'playwright-core'
import { readFile } from 'node:fs/promises'
import { join } from 'node:path'
import assert from 'node:assert/strict'
import axe from 'axe-core'

const browser = await chromium.launch({ channel: 'chrome', headless: true })
const page = await browser.newPage({ viewport: { width: 390, height: 844 }, reducedMotion: 'reduce' })
const dist = process.argv[2]
const origin = 'https://localhost'
const calls = []
const types = {
  html: 'text/html',
  js: 'text/javascript',
  css: 'text/css',
  svg: 'image/svg+xml',
  webp: 'image/webp',
  woff2: 'font/woff2',
}
await page.route('**/*', async (route) => {
  const url = new URL(route.request().url())
  calls.push(url.href)
  if (url.origin !== origin || url.pathname.startsWith('/health/') || url.pathname.startsWith('/api/'))
    return route.abort()
  const file = url.pathname === '/' ? 'index.html' : url.pathname.slice(1)
  if (!/^(assets\/)?[\w.-]+$/.test(file)) return route.abort()
  await route.fulfill({
    body: await readFile(join(dist, file)),
    contentType: types[file.split('.').pop()],
  })
})
try {
  await page.goto(origin)
  await page.getByText('Local API unavailable').waitFor()
  await page.getByText(/Offline sign-in is disabled/).waitFor()
  assert.equal(await page.locator('input').count(), 0)
  await page.getByRole('button', { name: 'Theme' }).click()
  await page.getByRole('button', { name: 'light' }).click()
  await page.waitForTimeout(400)
  assert.equal(await page.evaluate(() => document.documentElement.dataset.theme), 'light')
  await page.evaluate(axe.source)
  const issues = await page.evaluate(async () =>
    (
      await window.axe.run(document, {
        runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'] },
      })
    ).violations.map((v) => v.id),
  )
  assert.deepEqual(issues, [])
  assert(calls.every((url) => url.startsWith(origin + '/') && !url.includes('/api/')))
  assert(calls.some((url) => url.endsWith('.woff2')))
  console.log('Local bundle passed with no external requests, no API and offline sign-in disabled.')
} finally {
  await browser.close()
}
