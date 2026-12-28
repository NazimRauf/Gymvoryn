import { chromium } from 'playwright-core'
import axe from 'axe-core'
import https from 'node:https'
import assert from 'node:assert/strict'
import { mkdir } from 'node:fs/promises'
let data = ''
for await (const chunk of process.stdin) data += chunk
const { origin, ca, platform, tenant, login, password, code } = JSON.parse(data)
const browser = await chromium.launch({ channel: 'chrome', headless: true })
const dir = '../docs/frontend/screenshots'
const name = platform ? 'platform' : 'gym'
await mkdir(dir, { recursive: true })
const page = await browser.newPage({
  viewport: { width: 1440, height: 1090 },
  colorScheme: 'dark',
  reducedMotion: 'reduce',
})
page.setDefaultTimeout(8000)
let offline = false
let external = false
let phase = 'startup'
const failures = []
page.on('pageerror', () => failures.push('runtime error'))
// The bridge trusts only this run's public certificate. It never synthesizes a successful response.
await page.route('**/*', async (route) => {
  const request = route.request()
  const url = new URL(request.url())
  if (url.origin !== origin) {
    external = true
    return route.abort()
  }
  if (offline && /^\/(health|api)\//.test(url.pathname)) return route.abort()
  const headers = await request.allHeaders()
  delete headers['accept-encoding']
  const response = await new Promise((resolve, reject) => {
    const req = https.request(url, { method: request.method(), ca, headers }, (res) => {
      const chunks = []
      res.on('data', (b) => chunks.push(b))
      res.on('end', () =>
        resolve({ status: res.statusCode, headers: res.headers, body: Buffer.concat(chunks) }),
      )
    })
    req.on('error', reject)
    req.end(request.postDataBuffer())
  })
  delete response.headers['transfer-encoding']
  delete response.headers.connection
  await route.fulfill(response)
})
const click = (name) => page.getByRole('button', { name, exact: true }).click()
async function inspect(label) {
  await page.evaluate(() => document.fonts.ready)
  await page.waitForTimeout(450)
  await page.screenshot({ path: dir + '/' + name + '-' + label + '.png', fullPage: true })
  assert.equal(await page.evaluate(() => matchMedia('(prefers-reduced-motion: reduce)').matches), true)
  assert.equal(await page.evaluate(() => getComputedStyle(document.body).transitionDuration), '0s')
  await page.evaluate(axe.source)
  const issues = await page.evaluate(async () =>
    (
      await window.axe.run(document, {
        runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'] },
      })
    ).violations.map((v) => [v.id, v.nodes.map((n) => n.target)]),
  )
  if (issues.length) failures.push([label, issues])
  for (const width of [1024, 768, 390]) {
    await page.setViewportSize({ width, height: 844 })
    if (await page.evaluate(() => document.documentElement.scrollWidth > innerWidth))
      failures.push(label + ' overflow ' + width)
  }
}
try {
  phase = 'login page'
  await page.goto(origin)
  await page.getByText('Cloud API online').waitFor()
  await inspect('login')
  phase = 'credentials'
  if (tenant) await page.locator('#gym').fill(tenant)
  await page.locator('#login').fill(login)
  await page.locator('#password').fill(password)
  await click('Continue')
  await page.locator('#code').fill(code)
  await click('Sign in')
  phase = 'dashboard'
  await page.getByText('Successful sign-in').first().waitFor()
  await click('Toggle navigation')
  await page.getByRole('navigation', { name: 'Primary' }).waitFor()
  await page.keyboard.press('Escape')
  await page.setViewportSize({ width: 1440, height: 1090 })
  await page.locator('main').focus()
  await inspect('dashboard')
  phase = 'light theme'
  await click('Theme')
  await click('light')
  await page.waitForTimeout(500)
  const mobileIssues = await page.evaluate(async () =>
    (
      await window.axe.run(document, {
        runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'] },
      })
    ).violations.map((v) => [v.id, v.nodes.map((n) => n.target)]),
  )
  if (mobileIssues.length) failures.push(['light', mobileIssues])
  phase = 'logout'
  assert.equal(await page.evaluate(() => localStorage.length + sessionStorage.length), 0)
  await click('Profile menu')
  phase = 'profile sign out'
  await page.locator('.drop').getByRole('button', { name: 'Sign out' }).click()
  phase = 'confirm sign out'
  const signedOut = page.waitForResponse(response => response.url().endsWith('/auth/logout'))
  await click('Confirm sign out')
  assert.equal((await signedOut).status(), 204)
  phase = 'after sign out'
  await page.getByText('Welcome back').waitFor()
  phase = 'offline'
  offline = true
  await page.reload()
  await page.getByText('Cloud API unavailable').waitFor()
  assert.equal(await page.locator('#login').inputValue(), '')
  assert.equal(external, false)
  if (failures.length) throw Error('browser checks')
} catch (error) {
  console.error(
    JSON.stringify({
      phase,
      failures,
      reason: error.name,
      control: phase.includes('sign out') ? error.message.split('\n')[0].slice(0, 120) : undefined,
    }),
  )
  process.exitCode = 1
} finally {
  await browser.close()
}
