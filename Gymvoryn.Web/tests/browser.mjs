import { chromium } from 'playwright-core'
import axe from 'axe-core'
import https from 'node:https'
import assert from 'node:assert/strict'
import { mkdir } from 'node:fs/promises'
let data = ''
for await (const chunk of process.stdin) data += chunk
const { origin, ca, platform, tenant, deviceInstallation, deviceBranch, login, password, code } = JSON.parse(data)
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
  phase = 'organization'
  const desktop = () => page.setViewportSize({ width: 1440, height: 1090 })
  await desktop()
  if (platform) {
    await page.locator('a[href="#/tenants"]').click()
    await click('Register gym')
    const fill = async (values) => {
      for (const [key, value] of Object.entries(values)) await page.locator('#org-' + key).fill(value)
    }
    await fill({ name: 'Summit Training Club', code: 'SUMMIT-TEST', legalName: 'Summit Training' })
    await click('Continue')
    await fill({
      contactPerson: 'Alex Taylor',
      email: 'test@example.org',
      phone: '+92 300 1234567',
      address: '10 Test Road',
      city: 'Karachi',
    })
    await inspect('wizard')
    await desktop()
    await click('Continue')
    await fill({ branchName: 'Central', branchCode: 'CENTRAL', branchAddress: '10 Test Road' })
    await click('Continue')
    await fill({ ownerName: 'Alex Taylor', ownerLogin: 'owner@example.org' })
    await click('Continue')
    phase = 'registration'
    const registered = page.waitForResponse(
      (r) => r.url().endsWith('/platform/tenants') && r.request().method() === 'POST',
    )
    await click('Register gym')
    assert.equal((await registered).status(), 200)
    await click('I have secured the invitation')
    await page.getByText('Central', { exact: true }).waitFor()
    await inspect('branches')
    await desktop()
    await click('← All gyms')
    await page.locator('#gym-search').fill('SUMMIT-TEST')
    await page.getByText('SUMMIT-TEST', { exact: true }).waitFor()
    await inspect('directory')
    phase = 'installation center'
    await desktop()
    await page.locator('a[href="#/installations"]').click()
    await page.locator('#gym-search').fill('SUMMIT-TEST')
    await page.getByText('SUMMIT-TEST', { exact: true }).click()
    await page.locator('#pc-name').fill('Front reception')
    await page.getByLabel('Authorized branch').selectOption({ label: 'Central' })
    await click('Create invitation')
    await click('Confirm create')
    await click('Handoff complete')
    await page.getByText('Installation directory', { exact: true }).waitFor()
    await page.getByText('Revoke invitation', { exact: true }).waitFor()
    await inspect('installations')
    await desktop()
    await inspect('device-monitoring')
    await page.getByText('ADMS Push monitoring').waitFor()
    await inspect('adms-monitoring')
    await page.getByText('Controller monitoring',{exact:true}).waitFor()
    await inspect('controller-monitoring')
    await desktop()
    await inspect('hikvision-monitoring')
  } else {
    await page.locator('a[href="#/branches"]').click()
    await click('Add branch')
    await page.locator('#org-branchName').fill('North Annex')
    await page.locator('#org-branchCode').fill('NORTH')
    await page.locator('#org-branchAddress').fill('North Test Road')
    await click('Save branch')
    await page.locator('main').getByText('North Annex', { exact: true }).first().waitFor()
    await inspect('branches')
    await desktop()
    phase = 'owner settings'
    await page.locator('a[href="#/settings"]').click()
    await click('Edit profile')
    await page.locator('#org-contactPerson').fill('Test Owner')
    await page.locator('#org-phone').fill('+92 300 1234567')
    await page.locator('#org-address').fill('10 Test Road')
    await page.locator('#org-city').fill('Karachi')
    await page.getByLabel('Default branch').selectOption({ label: 'North Annex' })
    await page.getByLabel('Gym logo').selectOption('mountain')
    await click('Save profile')
    await page.getByText(/Test Owner ·/).waitFor()
    assert.equal(await page.getByRole('button', { name: /^(suspend|activate|close)$/i }).count(), 0)
    await inspect('settings')
  }
  phase = 'sync'
  await desktop()
  await page.locator('a[href="#/sync"]').click()
  if (platform) {
    await page.locator('#gym-search').fill('SUMMIT-TEST')
    await page.getByText('SUMMIT-TEST', { exact: true }).click()
    await page.getByText('Front reception', { exact: true }).waitFor()
  } else {
    await page.getByText('Reception PC', { exact: true }).waitFor()
    await page.getByRole('button', { name: 'Sync now', exact: true }).first().click()
    await click('Confirm request')
    await page.getByText('Worker request pending').waitFor()
  }
  await inspect('sync')
  await desktop()
  const visit = async (id) => {
    await desktop()
    phase = id
    await page.locator('a[href="#/' + id + '"]').click()
  }
  if (platform) {
    await visit('plans')
    await click('Create plan')
    const enter = async (fields) => {
      for (const [k, v] of Object.entries(fields))
        await page.locator('main [name="' + k + '"]').fill(String(v))
    }
    await enter({
      code: 'BROWSER',
      name: 'Test Studio',
      description: 'Synthetic annual agreement',
      monthly: 100,
      yearly: 1000,
      trialDays: 7,
      branches: 3,
      devices: 4,
      staff: 10,
      installations: 2,
      members: 500,
      features: 'reports',
    })
    await click('Review plan')
    await click('Confirm entry')
    await page.getByText('Test Studio', { exact: true }).waitFor()
    await inspect('plans')
    await visit('subscriptions')
    await page.getByLabel('Gym or invoice').fill('Summit Training')
    await page.getByText('Assign subscription', { exact: true }).click()
    await page.locator('select[name="code"]').selectOption('BROWSER')
    await page.locator('select[name="period"]').selectOption('Yearly')
    await enter({ grace: 3, lead: 5 })
    await click('Review subscription')
    await click('Confirm entry')
    await page.getByText(/Test Studio · Yearly/).waitFor()
    await inspect('subscriptions')
    await visit('payments')
    await page.getByRole('heading', { name: 'Billing center' }).waitFor()
    await page.getByLabel('Gym or invoice').fill('Summit Training')
    phase = 'invoice amount'
    await page.getByText(/Test Studio · Yearly/).waitFor()
    await page.getByLabel('Gym or invoice').evaluate((el) => {
      if (!el.value) throw Error('Empty filter')
    })
    const amount = await page.locator('article.bill strong').filter({ hasText: 'Outstanding' }).innerText()
    assert.equal(amount.replaceAll(',', ''), 'Outstanding PKR 1000.00')
    await inspect('billing')
    await desktop()
    phase = 'manual payment'
    await page.getByText('Record payment or correction').click()
    const issued = (await page.locator('article.bill').innerText()).match(/Issued (\d{4}-\d\d-\d\d)/)[1]
    await enter({ amount: 1000, reference: 'TEST-COLLECTION', method: 'Bank transfer', date: issued })
    await click('Review transaction')
    await click('Confirm entry')
    await click('verify')
    await click('Confirm entry')
    await page.getByText(/Receipt · TEST-COLLECTION/).waitFor()
    await visit('dashboard')
    await page.getByText('Commercial dashboard').waitFor()
    await inspect('commercial')
  } else {
    await visit('subscription')
    await page.getByText(/Owner test plan · Monthly/).waitFor()
    await inspect('subscription')
  }
  await desktop()
  await visit('licenses')
  if (platform) {
    await page.locator('#gym-search').fill('SUMMIT-TEST')
    await page.getByText('SUMMIT-TEST', { exact: true }).click()
    await page.getByText('Offline policy', { exact: true }).click()
    for (const [k, v] of Object.entries({
      hours: 12,
      refreshMinutes: 20,
      graceHours: 0,
      installationLimit: 2,
      features: 'reports',
    }))
      await page.locator('main [name="' + k + '"]').fill(String(v))
    await click('Review policy')
    await click('Confirm decision')
    await page.getByText('License decision recorded').waitFor()
    await inspect('licenses')
  } else {
    await page.getByText(/Offline lease expiring/).waitFor()
    await inspect('licenses')
    await desktop()
    await page
      .getByText(/Offline lease expiring/)
      .locator('..')
      .screenshot({ path: dir + '/license-warning.png' })
  }
  await desktop()
  if (!platform) {
    await visit('members')
    await page.getByText('No matching members').waitFor()
    await inspect('member-directory')
    await desktop()
    await click('Add member')
    phase = 'registration'
    await page.locator('main input[name=name]').fill('Alex Example')
    await page.locator('main input[name=phone]').fill('+923001234567')
    await page.locator('main input[name=adult]').check()
    await inspect('member-registration')
    await desktop()
    await click('Review changes')
    await click('Confirm member change')
    phase = 'profile'
    await page.getByText('Activity and status history').waitFor()
    await inspect('member-profile')
    await desktop()
    await inspect('member-attendance')
    await desktop()
    await click('Identification card')
    await page.locator('.printing').waitFor()
    assert.ok(!(await page.locator('.printing').innerText()).includes('3001234567'))
    await inspect('member-card')
    await visit('dashboard')
    await page
      .getByText(/Alex Example/)
      .first()
      .waitFor()
    await inspect('member-dashboard')
    await visit('memberships')
    const termField = async (key, value) => page.locator('main input[name="' + key + '"]').fill(value)
    for (const [k, v] of Object.entries({
      code: 'CORE',
      name: 'Core Monthly',
      terms: 'Standard access',
      price: '1200',
      joining: '100',
      freezeDays: '10',
    }))
      await termField(k, v)
    await click('Review package')
    await click('Confirm agreement')
    await page.getByText('Core Monthly · CORE').waitFor()
    await inspect('membership-packages')
    await visit('members')
    await click('Alex Example')
    await click('Assign membership')
    await inspect('membership-assignment')
    await desktop()
    await click('Confirm agreement')
    await page.getByText('Core Monthly · Active').waitFor()
    await inspect('membership-profile')
    await desktop()
    const day = await page.locator('main input[name=start]').inputValue()
    const plus = (n) => new Date(Date.parse(day) + n * 86400000).toISOString().slice(0, 10)
    await termField('until', plus(3))
    phase = 'membership freeze'
    await page.getByLabel('Change reason', { exact: true }).fill('Travel')
    await click('Review status')
    await click('Confirm agreement')
    await page.getByText('Core Monthly · Frozen').waitFor()
    await inspect('membership-freeze')
    await desktop()
    await termField('start', plus(36))
    await click('Renew membership')
    await inspect('membership-renewal')
    await desktop()
    await click('Confirm agreement')
    await page.getByText('Core Monthly · Scheduled').waitFor()
    await visit('memberships')
    await page.getByText('Core Monthly · Frozen').waitFor()
    await inspect('membership-expiration')
    await visit('finance')
    const fees = page.locator('main .fees')
    const feeClick = async (name) => fees.getByRole('button', { name, exact: true }).click()
    phase = 'fee dashboard'
    await fees.getByText('Verified collections').waitFor()
    await inspect('finance-dashboard')
    await desktop()
    await feeClick('Outstanding')
    await fees.getByText('Outstanding dues').waitFor()
    await inspect('finance-dues')
    await desktop()
    await feeClick('Members')
    await fees.getByRole('button', { name: /Alex Example/ }).click()
    phase = 'fee statement'
    await fees.getByText('Account statement').waitFor()
    await inspect('finance-statement')
    await desktop()
    await fees
      .getByRole('button', { name: /Invoice details/ })
      .first()
      .click()
    await inspect('finance-invoice')
    await desktop()
    await click('Close')
    await feeClick('Collect fee')
    phase = 'fee collection'
    await fees.getByLabel('Received amount').fill('100')
    await fees.locator('input[name^="apply-"]').first().fill('100')
    await inspect('finance-collection')
    await desktop()
    await feeClick('Review payment')
    await click('Confirm posting')
    await fees.getByText(/Entry recorded/).waitFor()
    phase = 'fee receipt'
    await fees.getByRole('button', { name: /Receipt / }).click()
    await inspect('finance-receipt')
    await desktop()
    await page.emulateMedia({ media: 'print' })
    assert.ok(await page.locator('.fee-paper').isVisible())
    assert.ok((await page.pdf({ preferCSSPageSize: true })).length > 1000)
    await page.emulateMedia({ media: 'screen' })
    await click('Close')
    await fees.getByText('Refund payment', { exact: true }).click()
    await inspect('finance-refund')
    await desktop()
    await feeClick('Payments')
    assert.equal(await fees.getByRole('button', { name: /Receipt / }).count(), 1)
    await visit('expenses')
    const op = page.locator('.operations')
    const choose = async (title) => {
      phase = 'branch ' + title
      await op.getByRole('button', { name: title, exact: true }).click()
    }
    const fill = async (label, value) => op.getByLabel(label, { exact: true }).first().fill(value)
    const commit = async (label) => {
      await choose(label)
      await click('Confirm transaction')
      await page.getByRole('dialog').waitFor({ state: 'hidden' })
    }
    const capture = async (label) => {
      await inspect('operations-' + label)
      await desktop()
    }
    await choose('Accounts')
    await fill('Account code', 'DESK')
    await fill('Account name', 'Reception cash')
    await commit('Create account')
    await fill('Opening balance', '500')
    await fill('Reason or details', 'Initial count')
    await commit('Post opening')
    await fill('Account code', 'BANK')
    await fill('Account name', 'Branch bank')
    await op.getByLabel('Account type').selectOption('Bank')
    await commit('Create account')
    await capture('accounts')
    await choose('Registers')
    await fill('Register code', 'FRONT')
    await fill('Register name', 'Front desk')
    await commit('Create register')
    await fill('Opening count', '500')
    await capture('opening')
    await commit('Open register')
    await choose('Expenses')
    await op.locator('input[name=code]').first().fill('RENT')
    await fill('Category name', 'Rent')
    await commit('Create category')
    await fill('Direct posting ceiling', '100')
    await fill('Reason or details', 'Approved petty cash limit')
    await commit('Set approval policy')
    const expense = async (kind, n) => {
      const f = op.locator('[data-action=' + kind + ']')
      await f.locator('[name=amount]').fill(n)
      await f.locator('[name=description]').fill('Room hire')
      await f.locator('[name=payee]').fill('Example venue')
    }
    await expense('draft', '200')
    await commit('Save expense draft')
    await capture('expenses')
    await commit('Submit expense')
    await op.getByText(/Pending approval ·/).waitFor()
    await capture('approval')
    await op.getByText('Direct posting', { exact: true }).click()
    await expense('direct', '50')
    await commit('Record direct')
    await choose('Transfers')
    await op.locator('select[name=destination]').selectOption('BANK')
    await fill('Amount', '100')
    await fill('Transfer reference', 'TX-ONE')
    await capture('transfer')
    await commit('Transfer funds')
    await choose('Registers')
    await op.getByText(/Expected 350.00/).waitFor()
    await fill('Closing count', '345')
    await fill('Count notes', 'Counted twice')
    await capture('closing')
    await commit('Close register')
    await choose('Reconciliation')
    await op.getByText('Unresolved discrepancy').waitFor()
    await capture('reconciliation')
    await choose('Reports')
    await capture('reports')
    await choose('Overview')
    await capture('dashboard')
    await desktop()
    phase = 'device inventory'
    await visit('devices')
    const branchPicker = page.getByRole('combobox', { name: 'Branch', exact: true })
    const memberBranch = await branchPicker.inputValue()
    await branchPicker.selectOption(deviceBranch)
    await page.getByText('Model catalog', { exact: true }).waitFor()
    const hik = page.getByText('Hikvision Device Center',{exact:true})
    await hik.click()
    await page.getByLabel('Hikvision candidate').selectOption('DS-K1T804')
    await inspect('hikvision-center')
    await desktop()
    await hik.click()
    const pushPanel = page.getByText('ADMS Device Center', { exact:true })
    await pushPanel.click()
    await page.getByText(/Physical Push receiver disabled/).waitFor()
    await inspect('adms-center')
    await desktop()
    await pushPanel.click()
    const pull = page.getByText('ZKTeco Pull configuration', { exact: true })
    await pull.click()
    await page.getByText(/SDK unavailable · No physical session/).waitFor()
    await page.getByLabel('Terminal candidate').selectOption('K40')
    await page.getByText(/SDK documentation pending/).waitFor()
    await page.getByLabel('Terminal candidate').selectOption('F21')
    assert.ok(await page.getByRole('button', {name:'Retrieve attendance'}).isDisabled())
    await inspect('pull-configuration')
    await desktop()
    await pull.click()
    await page.getByLabel('Find model').fill('ASA1222E')
    await inspect('device-catalog')
    await desktop()
    const field = (key) => page.locator('main input[name=' + key + ']').first()
    await field('installation').fill(deviceInstallation)
    await field('name').fill('Synthetic desk')
    await field('code').fill('DESK')
    await field('address').fill('192.168.1.25')
    await field('port').fill('443')
    await page.locator('main select[name=model]').selectOption('F22')
    await page.locator('main select[name=protocol]').selectOption('TA Push')
    await field('serial').fill('SYNTHETIC01')
    await field('firmware').fill('fixture.1')
    await inspect('adms-registration')
    await desktop()
    await page.locator('main select[name=model]').selectOption('C3-200')
    await page.locator('main select[name=protocol]').selectOption('Controller SDK')
    await inspect('controller-registration')
    await desktop()
    await inspect('device-registration')
    await desktop()
    phase='Hikvision registration'
    await page.locator('#registered-vendor').selectOption('Hikvision')
    await page.locator('main select[name=model]').selectOption('DS-K27M02')
    await page.locator('main select[name=protocol]').selectOption('ISAPI')
    await inspect('hikvision-configuration')
    await desktop()
    phase = 'submit register'
    const registration = page.waitForResponse(r => r.url().endsWith('/gym/devices') && r.request().method() === 'POST')
    await click('Submit register')
    phase = 'device response ' + (await registration).status()
    await page.getByText('NotConfigured', { exact: true }).waitFor()
    await inspect('device-center')
    await desktop()
    phase = 'edit registered device'
    await page.locator('summary').filter({ hasText: 'Synthetic desk' }).first().click()
    await click('Edit configuration')
    await field('name').fill('Synthetic terminal')
    await inspect('device-configuration')
    await desktop()
    await click('Submit edit')
    await page.locator('summary').filter({ hasText: 'Synthetic terminal' }).first().waitFor()
    await inspect('device-diagnostics')
    await desktop()
    const review = page.getByText('Unknown user review', { exact:true })
    await review.click()
    await review.scrollIntoViewIfNeeded()
    await inspect('unknown-review')
    await desktop()
    await review.click()
    await page.getByText('Simulator command history', { exact:true }).click()
    await page.getByText('Simulator attendance reception', { exact:true }).click()
    await inspect('adms-reception')
    await inspect('device-commands')
    await desktop()
    phase = 'controller inventory'
    await page.getByText(/Desired revision 0/).waitFor()
    if (memberBranch !== deviceBranch) {
      await visit('members')
      await click('Add member')
      await page.locator('main select[name=branch]').selectOption(deviceBranch)
      await field('name').fill('Studio Fixture')
      await field('phone').fill('+923001234568')
      await field('adult').check()
      await click('Review changes')
      await click('Confirm member change')
      await page.getByText('Activity and status history').waitFor()
      await visit('devices')
      await branchPicker.selectOption(deviceBranch)
    }
    phase='logical door'
    const center=page.getByRole('region',{name:'Access Control Center'})
    await center.getByText('Configure logical door').click()
    await center.getByLabel('Door number').fill('1')
    await center.getByLabel('Door label').fill('Reception')
    await center.getByLabel('Access area',{exact:true}).fill('Main entrance')
    await center.getByLabel('Entry reader').fill('1')
    await center.getByLabel('Exit reader').fill('2')
    await inspect('access-door')
    await desktop()
    await inspect('hikvision-door')
    await desktop()
    await click('Save logical door')
    await center.getByText(/Desired revision 1/).waitFor()
    const findPerson=async () => {
      await center.getByLabel('Find access member').fill(memberBranch===deviceBranch?'Alex':'Studio')
      const person=center.locator('select[name=person]:visible')
      await person.locator('option').nth(1).waitFor({state:'attached'})
      await person.selectOption({index:1})
    }
    phase='desired access group'
    await center.getByText('Assign access group').click()
    await findPerson()
    await center.getByLabel('Group name').fill('Studio mornings')
    await center.getByRole('checkbox',{name:/Reception/}).check()
    await center.getByLabel('Effective date').fill('2026-01-01')
    await center.getByLabel('Expiry date').fill('2027-12-31')
    await inspect('access-group')
    await desktop()
    await click('Save desired group')
    await center.getByText(/Desired revision 2/).waitFor()
    await center.getByText('Access event history').click()
    await inspect('access-center')
    await desktop()
    await inspect('hikvision-topology')
    await desktop()
    phase='access preview'
    await center.getByText('Access eligibility preview').click()
    await findPerson()
    await center.getByLabel('Evaluation time').fill('2026-12-27T10:00')
    await click('Evaluate access')
    await center.getByText(/Branch authorized/).waitFor()
    await inspect('access-preview')
    await desktop()
    phase = 'manual attendance'
    await branchPicker.selectOption(memberBranch)
    await visit('attendance')
    await page.getByLabel('Search name or number').fill('Alex')
    await page.locator('select[name=member] option').nth(1).waitFor({ state: 'attached' })
    await page.locator('select[name=member]').selectOption({ index: 1 })
    await field('reason').fill('Synthetic reception test')
    await inspect('manual-attendance')
    await desktop()
    await click('Submit in')
    await page.getByText('1 events', { exact: true }).waitFor()
    await inspect('live-attendance')
    await desktop()
    await inspect('attendance-dashboard')
    await desktop()
  }
  phase = 'logout'
  assert.equal(await page.evaluate(() => localStorage.length + sessionStorage.length), 0)
  await click('Profile menu')
  phase = 'profile sign out'
  await page.locator('.drop').getByRole('button', { name: 'Sign out' }).click()
  phase = 'confirm sign out'
  const signedOut = page.waitForResponse((response) => response.url().endsWith('/auth/logout'))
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
      control:
        phase.includes('sign out') || phase === 'organization' || phase.startsWith('branch ') ||
        ['Hikvision registration','controller inventory','logical door','desired access group','access preview'].includes(phase)
          ? error.message.split('\n')[0].slice(0, 120)
          : undefined,
    }),
  )
  process.exitCode = 1
} finally {
  await browser.close()
}
