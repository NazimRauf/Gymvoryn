import { chromium } from 'playwright-core'
import https from 'node:https'
import assert from 'node:assert/strict'
import axe from 'axe-core'
let data = ''
for await (const part of process.stdin) data += part
const { origin, ca, invitation, secret } = JSON.parse(data)
const browser = await chromium.launch({ channel: 'chrome', headless: true })
const page = await browser.newPage({
  viewport: { width: 1440, height: 1024 },
  reducedMotion: 'reduce',
  colorScheme: 'dark',
})
page.setDefaultTimeout(12000)
let stage = 'start'
await page.route('**/*', async (route) => {
  const req = route.request()
  const url = new URL(req.url())
  if (url.origin !== origin) return route.abort()
  const headers = await req.allHeaders()
  delete headers['accept-encoding']
  const response = await new Promise((resolve, reject) => {
    const r = https.request(url, { method: req.method(), ca, headers }, (res) => {
      const chunks = []
      res.on('data', (b) => chunks.push(b))
      res.on('end', () =>
        resolve({ status: res.statusCode, headers: res.headers, body: Buffer.concat(chunks) }),
      )
    })
    r.on('error', reject)
    r.end(req.postDataBuffer())
  })
  delete response.headers['transfer-encoding']
  delete response.headers.connection
  await route.fulfill(response)
})
const click = (name) => page.getByRole('button', { name, exact: true }).click()
async function submit(button) {
  const response = page.waitForResponse((r) => r.url().endsWith('/setup/activation'))
  await click(button)
  const status = await response
  if (!status.ok()) {
    stage += ' ' + status.status() + ' ' + ((await status.json()).reason || 'error')
    throw Error()
  }
}
try {
  await page.goto(origin)
  await page.getByText(/Offline license · Restricted/).waitFor()
  await page.screenshot({ path: '../docs/frontend/screenshots/local-license.png', fullPage: true })
  await click('Start activation')
  await page.locator('#activation-code').waitFor()
  await page.evaluate(() => document.fonts.ready)
  await page.waitForTimeout(400)
  await page.screenshot({ path: '../docs/frontend/screenshots/local-activation.png', fullPage: true })
  await page.evaluate(axe.source)
  const issues = await page.evaluate(async () =>
    (
      await window.axe.run(document, {
        runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'] },
      })
    ).violations.map((i) => i.id),
  )
  if (issues.length) {
    stage = 'accessibility ' + issues.join(',')
    throw Error()
  }
  await page.setViewportSize({ width: 390, height: 844 })
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth > innerWidth), false)
  stage = 'verify'
  await page.locator('#operator-code').fill(secret)
  await page.locator('#activation-code').fill(invitation)
  await submit('Verify installation')
  await page.getByText('Confirm gym').waitFor()
  stage = 'provision'
  await submit('Confirm and provision')
  await page.getByText('Activation complete').waitFor()
  await click('Done')
  assert.equal(await page.evaluate(() => localStorage.length + sessionStorage.length), 0)
} catch (e) {
  console.error(stage, e.name)
  process.exitCode = 1
} finally {
  await browser.close()
}
