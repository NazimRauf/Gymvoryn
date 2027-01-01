import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { cleanup, render, screen, waitFor, fireEvent } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import '@testing-library/jest-dom/vitest'
import axios from 'axios'
import { formatAmount, formatDate } from './region'
import Portal from './Portal'
import { DahuaMonitoring } from './Dahua'
import DeviceCenter from './DeviceCenter'
import { BackupCenter } from './BackupCenter'
import BusinessReports from './BusinessReports'
import Slots from './Slots'
import DevicePolicies from './DevicePolicies'
import AccessCenter from './AccessCenter'
import {Totals} from './Organizations'
import {Commercial} from './Billing'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { Session, type PortalPath } from './client'
import { hasReadableThemeText, premiumThemes } from './theme'
import { animationModes, resolveMotionPolicy, setAnimationMode } from './motion'
import { Brand, Theme } from './ui'
import { accountAppearancePendingKey, syncPendingAccountAppearance, writePendingAccountAppearance } from './appearanceSync'

export function portalTests(path: PortalPath) {
  const platform = path.includes('platform')
  it('provides all ten named themes with readable semantic token contrast', () => {
    expect(premiumThemes.map((theme) => theme.name)).toEqual([
      'Midnight Gold', 'Ocean Blue', 'Emerald Fitness', 'Crimson Power', 'Royal Purple',
      'Cyber Neon', 'Arctic White', 'Luxury Rose', 'Titanium Gray', 'Sunset Orange',
    ])
    for (const theme of premiumThemes) expect(hasReadableThemeText(theme), theme.name).toBe(true)
  })
  it('uses bounded animation modes and lets reduced motion override Premium', () => {
    expect(animationModes).toEqual(['Disabled', 'Minimal', 'Smooth', 'Premium'])
    expect(resolveMotionPolicy('Disabled', false)).toEqual({ reducedMotion: 'always', transition: { duration: 0 } })
    expect(resolveMotionPolicy('Minimal', false).transition.duration).toBeLessThan(resolveMotionPolicy('Smooth', false).transition.duration)
    expect(resolveMotionPolicy('Premium', false).transition.duration).toBeGreaterThan(resolveMotionPolicy('Smooth', false).transition.duration)
    expect(resolveMotionPolicy('Premium', true)).toEqual({ reducedMotion: 'always', transition: { duration: 0 } })
  })
  it('replays pending appearance only for the matching authenticated account and matching server version', async () => {
    const owner = { realm: platform ? 'platform' as const : 'cloud' as const,
      tenantId: platform ? null : 'tenant-a', accountId: 'account-a' }
    const key = accountAppearancePendingKey(owner)
    const pending = { ...owner, themeId: 'ocean-blue', animationMode: 'Minimal', baseVersion: 4 }
    writePendingAccountAppearance(localStorage, key, pending)
    const save = vi.fn(async () => ({ version: 5 }))
    expect(await syncPendingAccountAppearance({ storage: localStorage, key,
      authenticated: { ...owner, accountId: 'account-b' }, serverVersion: 4, save })).toBe('identity-mismatch')
    expect(await syncPendingAccountAppearance({ storage: localStorage, key,
      authenticated: owner, serverVersion: 5, save })).toBe('conflict')
    expect(save).not.toHaveBeenCalled()
    expect(localStorage.getItem(key)).not.toBeNull()
    expect(await syncPendingAccountAppearance({ storage: localStorage, key,
      authenticated: owner, serverVersion: 4, save })).toBe('synced')
    expect(save).toHaveBeenCalledWith(pending)
    expect(localStorage.getItem(key)).toBeNull()
  })
  it('keeps a pending appearance when the authenticated update fails or is not confirmed', async () => {
    const identity = { realm: 'cloud' as const, tenantId: 'tenant-a', accountId: 'account-a' }
    const key = accountAppearancePendingKey(identity)
    writePendingAccountAppearance(localStorage, key, { ...identity, themeId: 'midnight-gold', animationMode: 'Smooth', baseVersion: 2 })
    expect(await syncPendingAccountAppearance({ storage: localStorage, key, authenticated: identity, serverVersion: 2,
      save: async () => { throw new Error('synthetic network failure') } })).toBe('failed')
    expect(localStorage.getItem(key)).not.toBeNull()
    expect(await syncPendingAccountAppearance({ storage: localStorage, key, authenticated: identity, serverVersion: 2,
      save: async () => ({ version: 2 }) })).toBe('failed')
    expect(localStorage.getItem(key)).not.toBeNull()
    localStorage.removeItem(key)
  })
  it('loads and persists account appearance through the authorized realm while caching only appearance values', async () => {
    const identity = { userId: crypto.randomUUID(), tenantId: platform ? null : crypto.randomUUID(), role: platform ? 'SupportOperator' : 'Trainer',
      name: 'Synthetic operator', permissions: ['dashboard.view'], branches: [], installationId: null }
    const appearance = vi.fn(async (_resource: string, data?: unknown) => data ? { version: 1 } : platform ? ({
      // Platform API intentionally returns account settings only; gym branding
      // fields belong to the tenant appearance API and must remain optional.
      effectiveTheme: 'midnight-gold', themeSource: 'account', accountTheme: null,
      accountVersion: 0, animationMode: 'Smooth',
    }) : ({
      effectiveTheme: 'midnight-gold', themeSource: 'tenant', accountTheme: null, branchTheme: null, tenantTheme: 'midnight-gold',
      brandColors: {}, brandSource: 'system', tenantColors: {}, branchColors: {}, accountVersion: 0, branchVersion: null,
      tenantVersion: 1, logoId: 'monogram', animationMode: 'Smooth',
    }))
    const session = { local: false, platform, appearance, snapshot: () => ({ user: identity }) } as unknown as Session
    const key = `gymvoryn-appearance-v1:${identity.tenantId ?? 'platform'}:${identity.userId}:${platform ? 'all' : 'branch-id'}`
    render(<><Brand/><Theme session={session} branch={platform ? undefined : 'branch-id'}/></>)
    await waitFor(() => expect(document.documentElement.dataset.theme).toBe('midnight-gold'))
    expect(document.documentElement.dataset.brandLogo).toBe('monogram')
    fireEvent.click(screen.getByRole('button', { name: 'Theme' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Ocean Blue' }))
    await waitFor(() => expect(appearance).toHaveBeenCalledWith(platform ? 'appearance/account' : 'gym/appearance/account',
      { themeId: 'ocean-blue', animationMode: 'Smooth', version: 0 }))
    fireEvent.click(screen.getByRole('button', { name: 'Theme' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Premium' }))
    await waitFor(() => expect(appearance).toHaveBeenCalledWith(platform ? 'appearance/account' : 'gym/appearance/account',
      { themeId: 'ocean-blue', animationMode: 'Premium', version: 1 }))
    fireEvent.click(screen.getByRole('button', { name: 'Theme' }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Premium' })).toHaveAttribute('aria-pressed', 'true'))
    expect(document.documentElement.dataset.theme).toBe('ocean-blue')
    const cached = JSON.parse(localStorage.getItem(key) ?? '{}')
    expect(cached.effectiveTheme).toBe('ocean-blue')
    expect(cached.logoId).toBe(platform ? undefined : 'monogram')
    expect(cached.animationMode).toBe('Premium')
    expect(JSON.stringify(cached)).not.toContain('accessToken')
    localStorage.removeItem(key)
  })
  it('uses account-scoped cached appearance while offline without sending a request', async () => {
    const identity = { userId: crypto.randomUUID(), tenantId: crypto.randomUUID(), role: 'Trainer',
      name: 'Synthetic operator', permissions: [], branches: [], installationId: null }
    const key = `gymvoryn-appearance-v1:${identity.tenantId}:${identity.userId}:branch-id`
    localStorage.setItem(key, JSON.stringify({ effectiveTheme: 'emerald-fitness', brandColors: { brand: '#118844' }, logoId: 'strength', animationMode: 'Minimal' }))
    const appearance = vi.fn()
    const session = { local: true, platform: false, appearance, snapshot: () => ({ user: identity }) } as unknown as Session
    render(<><Brand/><Theme session={session} branch="branch-id"/></>)
    fireEvent.click(screen.getByRole('button', { name: 'Theme' }))
    expect(await screen.findByRole('button', { name: 'Emerald Fitness' })).toHaveAttribute('aria-pressed', 'true')
    expect(document.documentElement.dataset.brandLogo).toBe('strength')
    expect(screen.getByRole('button', { name: 'Minimal' })).toHaveAttribute('aria-pressed', 'true')
    expect(appearance).not.toHaveBeenCalled()
    fireEvent.click(await screen.findByRole('button', { name: 'Ocean Blue' }))
    expect(localStorage.getItem(accountAppearancePendingKey({ realm: 'cloud', tenantId: identity.tenantId,
      accountId: identity.userId }))).toBeNull()
    localStorage.removeItem(key)
  })
  it('clears a previous tenant appearance before loading an account with no cached record', async () => {
    const identity = { userId: crypto.randomUUID(), tenantId: crypto.randomUUID(), role: 'Trainer',
      name: 'Synthetic operator', permissions: [], branches: [], installationId: null }
    const session = { local: true, platform: false, appearance: vi.fn(), snapshot: () => ({ user: identity }) } as unknown as Session
    document.documentElement.dataset.theme = 'sunset-orange'
    document.documentElement.dataset.brandLogo = 'strength'
    document.documentElement.style.setProperty('--brand', '#FF5500')
    render(<Theme session={session} branch="branch-id" />)
    await waitFor(() => expect(document.documentElement.dataset.theme).toBe('system'))
    expect(document.documentElement.dataset.brandLogo).toBe('monogram')
    expect(document.documentElement.style.getPropertyValue('--brand')).toBe('')
  })
  if (!platform) it('requests enrollment only for an existing mapping and never submits a PIN', async () => {
    const organization=vi.fn(async (route:string,body?:unknown) => {
      if(body)return {}
      if(route.startsWith('gym/members?'))return {items:[{id:'member',number:'001',name:'Fixture'}]}
      if(route.includes('/readiness'))return {rows:[{id:'one',name:'Desk',model:'ASA1222E',vendor:'Dahua',
        enabled:true,evidence:{LocalExpiry:'Unknown'}}]}
      if(route.includes('/visits'))return {version:1,limits:{daily:1,reentryMinutes:0,minimumMinutes:0}}
      return {rows:[{mapping:'bound',name:'Desk',model:'ASA1222E',code:'123',enabled:true,status:'NotEnrolled',
        revision:0,methods:0,syntheticMethods:15}]}
    })
    render(<QueryClientProvider client={new QueryClient()}>
      <DevicePolicies session={{organization} as unknown as Session} branch="branch" owner/>
    </QueryClientProvider>)
    expect(await screen.findByText('Local expiry enforcement')).toBeInTheDocument()
    fireEvent.change(screen.getByLabelText('Find member for device access'),{target:{value:'Fi'}})
    await screen.findByText(/001 .* Fixture/)
    fireEvent.change(screen.getByLabelText('Member access configuration'),{target:{value:'member'}})
    fireEvent.click(await screen.findByText(/Desk .* Not Enrolled/))
    fireEvent.click(screen.getByLabelText('PIN'))
    fireEvent.click(screen.getByText('Request synthetic enrollment'))
    await waitFor(()=>expect(organization.mock.calls.filter(c=>c[1])).toEqual([
      ['gym/access/enrollment',{action:'request',branch:'branch',mapping:'bound',methods:8,
        expected:0,card:undefined,operation:expect.any(String)}]
    ]))
    expect(screen.getByLabelText('Maximum daily visits')).toHaveValue(1)
  })
  if (!platform) it('saves explicit full-day slots with selected opening weekdays', () => {
    const save=vi.fn()
    render(<Slots busy={false} slots={[]} save={save}/>)
    fireEvent.click(screen.getByText('Time Slot Management'))
    fireEvent.change(screen.getByLabelText('Slot name'),{target:{value:'All day'}})
    fireEvent.change(screen.getByLabelText('Valid from'),{target:{value:'2026-01-01'}})
    fireEvent.click(screen.getByLabelText('24-hour access'))
    fireEvent.click(screen.getByLabelText('Mon'))
    fireEvent.click(screen.getByText('Save time slot'))
    expect(save).toHaveBeenCalledWith([expect.objectContaining({days:[1],start:0,end:1440,fullDay:true})])
  })
  if (!platform) it('separates Dahua variants from exact model evidence', () => {
    render(<DeviceCenter />)
    fireEvent.click(screen.getByText('Dahua Device Center'))
    const choice = screen.getByLabelText('Dahua candidate') as HTMLSelectElement
    expect(choice.options).toHaveLength(17)
    fireEvent.change(choice,{target:{value:'ASC1202B'}})
    expect(screen.getByText('Exact model evidence pending')).toBeVisible()
    expect(screen.getByText(/Fixture limits/)).toBeVisible()
    fireEvent.change(choice,{target:{value:'ASC1202B-S'}})
    expect(screen.getByRole('link',{name:/Manufacturer evidence available.*ASC1202B-S/})).toBeVisible()
    expect(screen.getByText(/HTTP\/CGI documentation pending.*NetSDK is unavailable/)).toBeVisible()
  })
  if (platform) it('isolates Dahua aggregates and unavailable inventory', () => {
    const view = render(<DahuaMonitoring />)
    expect(screen.getByText('Dahua inventory unavailable')).toBeVisible()
    const row = {vendor:'Dahua',model:'ASC3202B',count:2,controllers:2,doors:3}
    view.rerender(<DahuaMonitoring rows={[row,{...row,vendor:'Hikvision'}]} />)
    expect(screen.getByText(/2 registrations.*2 controllers.*3 logical doors/)).toBeVisible()
    expect(screen.getByText(/Production adapter disabled/)).toBeVisible()
  })
  if (platform) it('withholds backup monitoring without tenants.configure',async()=>{
    location.hash='#/backup'
    ui()
    await signIn()
    expect(screen.queryByText(/Backup monitoring/)).toBeNull()
    expect(calls.some(c=>c.includes('/backup'))).toBe(false)
  })
  if (!platform) it('saves branch scheduling without requesting a recovery secret',async()=>{
    const organization=vi.fn(async (_path:string,body?:unknown)=>body?{}:{
      configured:true,policy:{enabled:false,zone:'Asia/Karachi',minute:120,hours:24,weekday:1,destination:0,
        daily:7,weekly:4,monthly:12,minimum:2,retryMinutes:15,retries:3,localRpoHours:1,offsiteRpoHours:24,rtoHours:4,maxUsagePercent:90},
      history:[],alerts:[],bytes:0,overdue:true})
    render(<QueryClientProvider client={new QueryClient()}>
      <BackupCenter session={{organization} as unknown as Session} branch="branch" permissions={['backup.view','backup.configure']}/>
    </QueryClientProvider>)
    fireEvent.click(await screen.findByText('Schedule, destination and retention'))
    fireEvent.change(screen.getByLabelText('Frequency'),{target:{value:'6'}})
    fireEvent.click(screen.getByLabelText('Enable automatic exports'))
    expect(screen.getByText('Create encrypted export')).toBeDisabled()
    expect(screen.queryByText('Restore planning')).toBeNull()
    fireEvent.click(screen.getByText('Save backup policy'))
    expect(await screen.findByText('Policy saved.')).toBeVisible()
    expect(organization.mock.calls.find(c=>c[1])?.[1]).toEqual(expect.objectContaining({
      action:'configure',branch:'branch',policy:expect.objectContaining({hours:6,enabled:true})}))
  })
  if (!platform) it('shows actual branch analytics and separates collections from income and invoice charges',async()=>{
    const organizationBlob=vi.fn(async ()=>new Blob(['PK']))
    const organization=vi.fn(async (route:string)=>route.startsWith('gym/reports/branches?')?{
      from:'2026-12-01',to:'2026-12-02',currency:'PKR',attribution:'Home and visit branch attribution.',attendanceAvailable:true,financeAvailable:true,sourceLimit:100000,rows:[
        {branch:'branch',branchName:'Branch One',timeZoneId:'Asia/Karachi',from:'2026-12-01',to:'2026-12-02',registered:20,active:17,newMembers:2,recordedEligibleEntries:8,uniqueVisitMembers:6,
          collections:1000,invoicedCharges:900,otherIncome:850,operatingExpenses:200,managementOperatingResult:1550},
        {branch:'branch-2',branchName:'Branch Two',timeZoneId:'America/Los_Angeles',from:'2026-12-01',to:'2026-12-02',registered:8,active:6,newMembers:1,recordedEligibleEntries:3,uniqueVisitMembers:2,
          collections:300,invoicedCharges:400,otherIncome:20,operatingExpenses:100,managementOperatingResult:320}]
    }:{from:'2026-12-01',to:'2026-12-02',currency:'PKR',comparison:{available:true,mode:'previous-equivalent',
      currentFrom:'2026-12-01',currentTo:'2026-12-02',previousFrom:'2026-11-29',previousTo:'2026-11-30',
      currentDays:2,previousDays:2,equalDuration:true,reason:null,
      metrics:{'finance.netCollections':{current:1000,previous:800,absoluteChange:200,percentageChange:25,
        currentDailyAverage:500,previousDailyAverage:400,dailyAverageAbsoluteChange:100,dailyAveragePercentageChange:25}}},
      members:{registered:20,active:17,newMembers:2},attendance:{confirmedEntries:8,uniqueVisitors:6,peakHour:18,
        byHour:[{hour:18,recordedEntries:5,uniqueMembers:4}],byWeekday:[{isoDay:2,recordedEntries:8,uniqueMembers:6}],
        byWeekdayHour:[{isoDay:2,hour:18,recordedEntries:5,uniqueMembers:4}]},
      timeSlots:{available:true,unavailableReason:null,attributedObservations:3,slots:[{slot:'slot-1',name:'Morning',fullDay:false,
        assignedMembers:5,entryObservations:3,uniqueMembers:2}]},
      memberships:{active:10,frozen:1,suspended:1,expired:2,scheduled:1,cancelled:1,assignments:2,renewals:1,
        expiringWithin7Days:1,expiringWithin15Days:2,expiringWithin30Days:4,activeByPlan:{BASIC:8,PLUS:2},
        activeByPackageVersion:{'BASIC@v1':6,'BASIC@v2':2,'PLUS@v1':2},
        retentionEligibleMembers:6,retainedWithin30Days:4,notRenewedWithin30Days:2,retentionRateWithin30Days:66.67},
      finance:{cashReceived:1000,refunds:0,collections:1000,invoicedCharges:900,otherIncome:850,expenses:200,
        managementOperatingResult:1550,cashInflow:1000,cashOutflow:200,netCashMovement:800,
        accountMovements:[{account:'Collections',externalDebit:1000,externalCredit:0,openingBalanceNet:0,internalTransferNet:0}],paymentMethods:[],
        paymentsAvailable:true,payments:{paid:{invoiceCount:4,invoiced:400,paid:400,credited:0,outstanding:0},
          partiallyPaid:{invoiceCount:1,invoiced:100,paid:40,credited:0,outstanding:60},
          unpaid:{invoiceCount:2,invoiced:180,paid:0,credited:0,outstanding:180},
          overdue:{invoiceCount:1,invoiced:80,paid:0,credited:0,outstanding:80},
          credited:{invoiceCount:1,invoiced:20,paid:0,credited:20,outstanding:0},
          verifiedPayments:3,pendingPayments:1,rejectedPayments:0,refundedPayments:0,reversedPayments:0,
          verifiedPaymentAmount:440,pendingPaymentAmount:25,refundAmount:0,advanceBalance:10},
        packagePerformanceAvailable:true,packagePerformance:[{packageVersion:'BASIC@v1',invoiceCount:4,
          invoiced:400,allocatedPayments:360,credits:0,outstanding:40}],
        forecastAvailable:true,forecast:{asOf:'2026-12-31',through:'2027-01-30',eligibleRenewals:2,
          potentialRenewalAtStoredPlanPrice:250,scheduledInvoices:3,scheduledInvoiceBalance:180,ambiguousMemberships:0},
        receivables:{available:true,current:{invoiceCount:1,outstanding:100},days1To30:{invoiceCount:1,outstanding:50},
          days31To60:{invoiceCount:0,outstanding:0},days61To90:{invoiceCount:0,outstanding:0},
          over90:{invoiceCount:0,outstanding:0},missingDueDate:{invoiceCount:0,outstanding:0}}},daily:[{day:'2026-12-01',newMembers:2,
        confirmedEntries:8,uniqueMembers:6,collections:1000,income:850,expenses:200}]})
    render(<QueryClientProvider client={new QueryClient()}><BusinessReports
      session={{organization,organizationBlob} as unknown as Session} branch="branch" locale="en-PK"
      branches={[{id:'branch',name:'Main'},{id:'branch-2',name:'Second'}]}
      permissions={['reports.view','reports.export','finance.reports','members.view','attendance.view']}/></QueryClientProvider>)
    await screen.findByText('Financial activity')
    fireEvent.change(screen.getByLabelText('Report period comparison'),{target:{value:'previous-equivalent'}})
    expect(await screen.findByRole('table',{name:'Metric changes for selected periods'})).toBeVisible()
    expect(screen.getAllByText('25.00%')).toHaveLength(2)
    expect(screen.getByText('Invoice status and payment reconciliation')).toBeTruthy()
    expect(screen.getByText('Invoices with outstanding balance')).toBeTruthy()
    expect(screen.getByText('Historical package invoice performance')).toBeTruthy()
    expect(screen.getByText('30-day business exposure')).toBeTruthy()
    expect(screen.getByText('Renewal exposure assumes each eligible member renews once at the stored package version price; it excludes joining fees and is not guaranteed revenue. Scheduled invoice balance uses actual due dates and current ledger allocations. 0 members with ambiguous active terms were excluded.')).toBeTruthy()
    expect(screen.getAllByText('BASIC@v1')).toHaveLength(2)
    fireEvent.click(screen.getByLabelText('Second'))
    expect(await screen.findByRole('table',{name:/Branch business comparison/})).toBeVisible()
    expect(screen.getAllByText('Second')).toHaveLength(2)
    expect(organization).toHaveBeenCalledWith(expect.stringContaining('branches=branch&branches=branch-2'),undefined,expect.anything())
    expect(await screen.findAllByText('Collections')).toHaveLength(3)
    expect(screen.getAllByText('Income')).toHaveLength(1)
    expect(screen.getAllByText('Other income')).toHaveLength(2)
    expect(screen.getByText('Invoiced charges')).toBeVisible()
    expect(screen.getByRole('table',{name:'Journal movement by financial account for the selected period'})).toBeVisible()
    expect(screen.getByRole('table',{name:/Receivable aging/})).toBeVisible()
    expect(screen.getByText('Membership activity')).toBeVisible()
    expect(screen.getByText('Expiring within 30 days')).toBeVisible()
    expect(screen.getByText('30-day retention rate')).toBeVisible()
    expect(screen.getByRole('table',{name:'Active memberships by historical package version'})).toBeVisible()
    expect(screen.getByText('Attendance observations by local hour and weekday')).toBeVisible()
    expect(screen.getByRole('table',{name:'Attendance heatmap by weekday and local hour (recorded observations)'})).toBeVisible()
    expect(screen.getByRole('table',{name:'Current direct-member assignments and period observations by logical slot'})).toBeVisible()
    expect(screen.getByText(/Peak recorded observation hour/)).toBeVisible()
    expect(screen.getByText(/Recorded entries are software observations/)).toBeVisible()
    expect(screen.getByRole('button',{name:'Export CSV'})).toBeVisible()
    expect(screen.getByRole('button',{name:'Export XLSX'})).toBeVisible()
    expect(screen.getByRole('button',{name:'Export PDF'})).toBeVisible()
    expect(organization).toHaveBeenCalledWith(expect.stringContaining('gym/reports?branch=branch&currency=PKR'),undefined,expect.anything())
  })
  if (!platform) it('creates account-scoped saved report preferences without storing report data',async()=>{
    const organization=vi.fn(async (route:string) => {
      if(route==='gym/reports/saved')return {total:0,items:[]}
      if(route.startsWith('gym/reports?branch='))return {from:'2026-12-01',to:'2026-12-30',currency:'PKR',
        members:null,attendance:null,memberships:null,finance:null,daily:[]}
      return {id:'saved-1',version:1}
    })
    render(<QueryClientProvider client={new QueryClient()}><BusinessReports
      session={{organization} as unknown as Session} branch="branch" locale="en-PK" permissions={['reports.view','reports.export']}/></QueryClientProvider>)
    await screen.findByText('Daily activity')
    fireEvent.change(screen.getByLabelText('Saved report name'),{target:{value:'Month close'}})
    fireEvent.change(screen.getByLabelText('Preferred date range'),{target:{value:'last-month'}})
    fireEvent.change(screen.getByLabelText('Comparison preference'),{target:{value:'previous-year'}})
    fireEvent.change(screen.getByLabelText('Saved export format'),{target:{value:'pdf'}})
    fireEvent.click(screen.getByRole('button',{name:'Save current report'}))
    await waitFor(()=>expect(organization).toHaveBeenCalledWith('gym/reports/saved',expect.objectContaining({
      name:'Month close',type:'business',branches:['branch'],dateRange:'last-month',comparison:'previous-year',
      currency:'PKR',format:'pdf',parameters:{},version:0})))
    expect(JSON.stringify(organization.mock.calls)).not.toContain('memberName')
  })
  if (!platform) it('shows persisted schedule configuration without implying an execution has occurred',async()=>{
    const report={id:'saved-1',account:'owner',name:'Month close',type:'business',branches:['branch'],dateRange:'last-month',
      from:null,to:null,comparison:'none',currency:'PKR',format:'csv',parameters:'{}',version:1,created:'2026-12-01',updated:'2026-12-01'}
    const organization=vi.fn(async (route:string,body?:unknown) => {
      if(route==='gym/reports/saved')return {total:1,items:[report]}
      if(route.startsWith('gym/reports?branch='))return {from:'2026-12-01',to:'2026-12-30',currency:'PKR',members:null,attendance:null,memberships:null,finance:null,daily:[]}
      if(route.endsWith('/schedule'))return {schedule:null,automaticDelivery:false,execution:'hosted-worker'}
      if(route.endsWith('/runs'))return {page:1,pageSize:50,hasMore:false,items:[]}
      if(body)return {id:'schedule-1',version:1,next:'2027-01-04T04:00:00Z'}
      return {}
    })
    render(<QueryClientProvider client={new QueryClient()}><BusinessReports
      session={{organization} as unknown as Session} branch="branch" locale="en-PK" permissions={['reports.view','reports.export']}/></QueryClientProvider>)
    await screen.findByText('Month close')
    fireEvent.click(screen.getByRole('button',{name:'Edit'}))
    expect(await screen.findByText(/Schedule settings control hosted report generation/)).toBeVisible()
    expect(await screen.findByText('No scheduled reports have run yet.')).toBeVisible()
    fireEvent.click(await screen.findByRole('button',{name:'Save and enable schedule'}))
    await waitFor(()=>expect(organization).toHaveBeenCalledWith('gym/reports/saved/saved-1/schedule',expect.objectContaining({
      cadence:'weekly',localTime:'09:00',timeZone:'Asia/Karachi',weekday:1,enabled:true,version:0})))
    expect(await screen.findByRole('status')).toHaveTextContent('Hosted execution is enabled')
  })
  if (!platform) it('loads the saved schedule values without resetting them after the query resolves',async()=>{
    const report={id:'saved-2',account:'owner',name:'Quarter close',type:'business',branches:['branch'],dateRange:'last-month',
      from:null,to:null,comparison:'none',currency:'PKR',format:'xlsx',parameters:'{}',version:2,created:'2026-12-01',updated:'2026-12-01'}
    const schedule={id:'schedule-2',reportId:'saved-2',cadence:'monthly',localTime:'17:45:00',timeZone:'Europe/London',
      weekday:null,monthDay:12,enabled:true,next:'2027-01-12T17:45:00Z',last:null,status:'queued',failure:null,
      attempts:0,maxAttempts:3,retryMinutes:5,version:3}
    const organization=vi.fn(async(route:string)=>{
      if(route==='gym/reports/saved') return {total:1,items:[report]}
      if(route.startsWith('gym/reports?branch=')) return {from:'2026-12-01',to:'2026-12-30',currency:'PKR',members:null,attendance:null,memberships:null,finance:null,daily:[]}
      if(route.endsWith('/schedule')) return {schedule,automaticDelivery:false,execution:'hosted-worker'}
      if(route.endsWith('/runs')) return {page:1,pageSize:50,hasMore:false,serverNow:'2026-12-31T10:00:00Z',items:[]}
      return {}
    })
    render(<QueryClientProvider client={new QueryClient()}><BusinessReports
      session={{organization} as unknown as Session} branch="branch" locale="en-PK" permissions={['reports.view','reports.export']}/></QueryClientProvider>)
    await screen.findByText('Quarter close')
    fireEvent.click(screen.getByRole('button',{name:'Edit'}))
    expect(await screen.findByLabelText('Report schedule frequency')).toHaveValue('monthly')
    expect(screen.getByLabelText('Report schedule time')).toHaveValue('17:45')
    expect(screen.getByLabelText('Report schedule timezone')).toHaveValue('Europe/London')
    expect(screen.getByLabelText('Report schedule month day')).toHaveValue(12)
  })
  if (!platform) it('withholds financial report metrics without finance.reports',async()=>{
    const organization=vi.fn(async ()=>({from:'2026-12-01',to:'2026-12-01',currency:'PKR',
      members:null,attendance:null,
      memberships:null,finance:null,daily:[{day:'2026-12-01',newMembers:0,confirmedEntries:0,uniqueMembers:0,
        collections:null,income:null,expenses:null}]}))
    render(<QueryClientProvider client={new QueryClient()}><BusinessReports
      session={{organization} as unknown as Session} branch="branch" locale="en-PK" permissions={['reports.view']}/></QueryClientProvider>)
    expect(await screen.findByText('Daily activity')).toBeVisible()
    expect(screen.queryByText('Financial activity')).toBeNull()
    expect(screen.queryByText('Collections')).toBeNull()
    expect(screen.queryByText('Registered member accounts')).toBeNull()
    expect(screen.queryByRole('button',{name:'Export CSV'})).toBeNull()
  })
  if (platform) it('does not request inventory without installations.view', async () => {
    location.hash = '#/installations'
    ui()
    await signIn()
    expect(screen.queryByText('Dahua monitoring')).toBeNull()
    expect(calls.some(c=>c.includes('/inventory'))).toBe(false)
  })
  if (!platform) it('previews a saved door without issuing a command', async () => {
    const organization=vi.fn(async (route:string) => {
      if(route.startsWith('gym/members?'))return {items:[{id:'member',number:'001',name:'Fixture'}]}
      if(route==='gym/access/preview')return {result:'Denied',reason:'no_membership',membership:'None',access:'eligible',payment:'Unknown',version:2}
      return {panels:[{controller:'panel',name:'Studio',model:'C3-100',enabled:true,
        plan:{version:2,doors:[{number:1,name:'Desk',entry:1,area:'Main'}],groups:[]}}],events:[]}
    })
    render(<QueryClientProvider client={new QueryClient()}>
      <AccessCenter session={{organization} as unknown as Session} branch="fixture" owner/>
    </QueryClientProvider>)
    fireEvent.click(await screen.findByText('Access eligibility preview'))
    fireEvent.change(screen.getByLabelText('Find access member'),{target:{value:'Fi'}})
    await screen.findAllByText(/001 · Fixture/)
    fireEvent.change(screen.getAllByRole('combobox',{name:'Existing member'})[1],{target:{value:'member'}})
    fireEvent.change(screen.getByLabelText('Evaluation time'),{target:{value:'2026-01-01T08:00'}})
    fireEvent.click(screen.getByRole('button',{name:'Evaluate access'}))
    expect(await screen.findByText('Denied · no_membership')).toBeVisible()
    expect(organization.mock.calls.map(x=>x[0]).filter(x=>!x.includes('?'))).toEqual(['gym/access/preview'])
  })
  if (!platform) it('keeps Hikvision history unavailable across all planning candidates', () => {
    render(<DeviceCenter />)
    fireEvent.click(screen.getByText('Hikvision Device Center'))
    const choice = screen.getByLabelText('Hikvision candidate') as HTMLSelectElement
    expect(choice.options).toHaveLength(21)
    fireEvent.change(choice,{target:{value:'DS-K27M02'}})
    expect(screen.getByText(/HCNetSDK is unavailable/)).toBeVisible()
    expect(screen.getByText('Read Hikvision history')).toBeDisabled()
  })
  if (!platform) it('separates ADMS evidence from physical service availability', () => {
    render(<DeviceCenter />)
    fireEvent.click(screen.getByText('ADMS Device Center'))
    expect(screen.getByText(/Physical Push receiver disabled/)).toBeVisible()
    expect(screen.getByRole('link', {name:'F22'})).toBeVisible()
    expect(screen.getByText('Incoming device approval')).toBeVisible()
  })
  if (!platform) it('keeps all terminal candidates offline regardless of SDK listing', () => {
    render(<DeviceCenter />)
    fireEvent.click(screen.getByText('ZKTeco Pull configuration'))
    const model = screen.getByLabelText('Terminal candidate') as HTMLSelectElement
    expect(model.options).toHaveLength(20)
    expect(screen.getByText(/SDK unavailable/)).toBeVisible()
    expect(screen.getByRole('button', {name:'Retrieve attendance'})).toBeDisabled()
    fireEvent.change(model, {target:{value:'K40'}})
    expect(screen.getByText(/SDK documentation pending/)).toBeVisible()
    fireEvent.change(model, {target:{value:'F22'}})
    expect(screen.getByText(/Standalone SDK \(model listing only\)/)).toBeVisible()
    expect(screen.getByRole('button', {name:'Test connection'})).toBeDisabled()
  })
  const tenantId = platform ? null : crypto.randomUUID()
  const user = {
    userId: crypto.randomUUID(),
    tenantId,
    role: platform ? 'SupportOperator' : 'Trainer',
    name: 'Example',
    permissions: ['dashboard.view'],
    branches: [] as string[],
    installationId: null,
  }
  const body = { tenantId, loginName: 'synthetic', password: crypto.randomUUID(), code: '123456' }
  const old = axios.defaults.adapter
  let renewed = 0,
    revoked = false,
    failed = false,
    health = true
  const calls: string[] = []
  beforeEach(() => {
    user.branches = []
    user.permissions = ['dashboard.view']
    renewed = 0
    revoked = false
    failed = false
    health = true
    calls.length = 0
    vi.stubGlobal('matchMedia', (query: string) => ({
      media: query,
      matches: query.includes('reduced-motion'),
      addListener: vi.fn(),
      removeListener: vi.fn(),
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
    }))
    vi.stubGlobal('scrollTo', vi.fn())
    vi.stubGlobal(
      'IntersectionObserver',
      class {
        observe() {}
        unobserve() {}
        disconnect() {}
      },
    )
    axios.defaults.adapter = async (config) => {
      const url = config.url!
      calls.push(url)
      let data: unknown = ''
      const reject = (status: number) =>
        Promise.reject({
          isAxiosError: true,
          response: { status, data: { message: 'hidden internal detail' } },
        })
      if (url.startsWith('/health/')) {
        if (!health) return reject(503)
      } else if (url === path + '/login' || url === path + '/refresh') {
        if (failed) return reject(401)
        if (url.endsWith('refresh')) renewed++
        data = {
          accessToken: crypto.randomUUID(),
          expiresUtc: new Date(Date.now() + 900000).toISOString(),
        }
      } else if (url === path + '/enroll') data = 'TESTKEY'
      else if (url === path + '/activate') data = ['saved-first-code']
      else if (revoked) return reject(401)
      else if (url.endsWith('/me')) data = user
      else if (url.endsWith('/permissions')) data = user.permissions
      else if (url.endsWith('/history')) data = []
      else if (url.includes('/appearance')) data = config.data ? { version: 1 } : platform ? {
        effectiveTheme: 'midnight-gold', themeSource: 'account', accountTheme: null, accountVersion: 0, animationMode: 'Smooth',
      } : {
        effectiveTheme: 'midnight-gold', themeSource: 'tenant', accountTheme: null, branchTheme: null, tenantTheme: 'midnight-gold',
        brandColors: {}, brandSource: 'system', tenantColors: {}, branchColors: {}, accountVersion: 0, branchVersion: null,
        tenantVersion: 1, logoId: 'monogram', animationMode: 'Smooth',
      }
      else if (url.endsWith('/tenants/statistics')) data = {total:2,active:1,pending:0,suspended:1,branches:3,
        growth:[{month:'2026-12-01',tenants:2}],recent:[]}
      else if (url.includes('/analytics/operations?')) data = {
        available:true, refreshedAt:'2026-12-31T10:00:00Z',
        scope:{tenantCount:2,from:'2026-10-01',to:'2026-12-31',page:1,pageSize:25},
        installations:{totalRegistered:4,active:2,inactive:1,revoked:1,replaced:0,
          quota:{used:3,limit:8,utilizationPercent:37.5},growth:[{month:'2026-12-01',count:2}]},
        devices:{registered:2,enabled:1,disabled:1,stateUnknown:0,totalModels:1,
          byModel:[{vendor:'ZKTeco',model:'DemoModel',family:'Demo',evidence:'Synthetic',registered:2,enabled:1,disabled:1,stateUnknown:0}],
          byManufacturer:[{vendor:'ZKTeco',registered:2,enabled:1,disabled:1,stateUnknown:0}],
          quota:{used:2,limit:6,utilizationPercent:33.3},growth:[{month:'2026-12-01',count:2}],
          synthetic:{available:false,reason:'unknown'},configuredPhysical:{available:false,reason:'unknown'},
          physicallyVerified:{available:false,reason:'unknown'},connectivity:{available:false,reason:'unknown'}},
        licensing:{active:2,expired:1,revoked:1,expiringWithin7Days:0,expiringWithin15Days:1,
          expiringWithin30Days:1,expiringWithin90Days:2,growth:[{month:'2026-12-01',count:3}]},
        synchronization:{checkpoints:2,pending:1,failed:0,staleInstallations:0,
          lastReportedSuccessfulSync:'2026-12-31T09:00:00Z',readiness:'pending'},
        backup:{branchCount:2,configured:1,reported:1,failed:0,overdue:0,policyCoveragePercent:50,
          lastSuccessfulBackup:'2026-12-31T08:00:00Z'},
        tenants:[{tenant:'tenant-id',status:1,registeredDevices:2,totalInstallations:4,activeInstallations:2,
          revokedInstallations:1,activeLicenses:2,expiredLicenses:1,pendingSync:1,failedSync:0,staleSync:0,
          configuredBackups:1,failedBackups:0,overdueBackups:0}],totalTenantRows:1,
      }
      else if (url.includes('/tenants?')) data = { items: [], total: 0 }
      else if (url.endsWith('/billing/summary')) data = {gyms:2,active:1,trials:0,monthly:1,yearly:0,expiring:0,overdue:0,cancelled:1,
        planDistribution:[{code:'STANDARD',version:2,name:'Standard',total:1,active:1,trial:0}],currencies:[{currency:'PKR',mrr:100,arr:1200,collected:100,outstanding:0}]}
      else if (url.endsWith('/billing/plans')) data = []
      else if (url.includes('/gym/finance/operations?'))
        data = {
          today: '2026-12-29',
          version: 0,
          accounts: [],
          categories: [],
          registers: [],
          missing: [],
          items: [],
          total: 0,
        }
      else if (url.includes('/gym/finance?'))
        data = { people: [], invoices: [], payments: [], history: [], metrics: [], more: false, version: 0 }
      else if (url.includes('/gym/memberships?'))
        data = {
          today: '2026-12-29',
          plans: [],
          history: [],
          version: 0,
          total: 0,
          counts: {},
          packages: {},
          periods: [],
          renewals: 0,
          lastDay: 0,
          week: 0,
          month: 0,
        }
      else if (url.includes('/gym/members?')) data = { items: [], total: 0 }
      else if (url.endsWith('/gym/branches') || url.endsWith('/gym/sync')) data = []
      else if (url.endsWith('/users')) return reject(403)
      else if (!url.endsWith('/logout')) throw Error('Unexpected route')
      return { data, config, status: 200, statusText: 'OK', headers: {} }
    }
  })
  afterEach(() => {
    cleanup()
    localStorage.clear()
    sessionStorage.clear()
    setAnimationMode('Smooth')
    axios.defaults.adapter = old
    vi.useRealTimers()
    vi.unstubAllGlobals()
    history.replaceState({}, '', '/')
    delete document.documentElement.dataset.theme
  })
  const ui = () => render(<Portal path={path} local={false} />)
  const enter = (label: string, value: string) =>
    fireEvent.change(screen.getByLabelText(label), { target: { value } })
  const click = (name: string) => fireEvent.click(screen.getByRole('button', { name }))
  function credentials() {
    if (tenantId) enter('Gym ID', tenantId)
    enter('Email or username', body.loginName)
    enter('Password', body.password)
    click('Continue')
  }
  async function signIn() {
    credentials()
    enter('Authenticator code', '123456')
    click('Sign in')
    await screen.findByLabelText('Primary', {}, { timeout: 4000 })
  }
  it('keeps protected content hidden and validates credentials before any login', async () => {
    location.hash = '#/users'
    ui()
    click('Continue')
    expect(await screen.findByRole('alert')).toBeVisible()
    expect(screen.queryByLabelText('Primary')).toBeNull()
    expect(calls).not.toContain(path + '/login')
  })
  it('keeps registration and branch mutations hidden for read-only users', async () => {
    user.permissions.push(platform ? 'tenants.view' : 'branches.view')
    location.hash = platform ? '#/tenants' : '#/branches'
    ui()
    await signIn()
    await screen.findByText(platform ? 'No gyms match this selection.' : 'No matching branches')
    expect(screen.queryByRole('button', { name: platform ? 'Register gym' : 'Add branch' })).toBeNull()
  })
  if (platform)
    it('shows authorized tenant growth and SaaS subscription plan analytics', async () => {
      const organization=vi.fn(async(route:string)=>route.includes('analytics/operations')?{
        available:true,refreshedAt:'2026-12-31T10:00:00Z',scope:{tenantCount:2,from:'2026-10-01',to:'2026-12-31',page:1,pageSize:25},
        installations:{totalRegistered:4,active:2,inactive:1,revoked:1,replaced:0,quota:{used:3,limit:8,utilizationPercent:37.5},growth:[{month:'2026-12-01',count:2}]},
        devices:{registered:2,enabled:1,disabled:1,stateUnknown:0,totalModels:1,
          byModel:[{vendor:'ZKTeco',model:'DemoModel',family:'Demo',evidence:'Synthetic',registered:2,enabled:1,disabled:1,stateUnknown:0}],
          byManufacturer:[{vendor:'ZKTeco',registered:2,enabled:1,disabled:1,stateUnknown:0}],quota:{used:2,limit:6,utilizationPercent:33.3},
          growth:[{month:'2026-12-01',count:2}],synthetic:{available:false,reason:'unknown'},
          configuredPhysical:{available:false,reason:'unknown'},physicallyVerified:{available:false,reason:'unknown'},connectivity:{available:false,reason:'unknown'}},
        licensing:{active:2,expired:1,revoked:1,expiringWithin7Days:0,expiringWithin15Days:1,expiringWithin30Days:1,
          expiringWithin90Days:2,growth:[{month:'2026-12-01',count:3}]},
        synchronization:{checkpoints:2,pending:1,failed:0,staleInstallations:0,lastReportedSuccessfulSync:'2026-12-31T09:00:00Z',readiness:'pending'},
        backup:{branchCount:2,configured:1,reported:1,failed:0,overdue:0,policyCoveragePercent:50,lastSuccessfulBackup:'2026-12-31T08:00:00Z'},
        tenants:[],totalTenantRows:0,
      }:route==='billing/summary'?{
        gyms:2,active:1,trials:0,monthly:1,yearly:0,expiring:0,overdue:0,cancelled:1,
        planDistribution:[{code:'STANDARD',version:2,name:'Standard',total:1,active:1,trial:0}],
        currencies:[{currency:'PKR',mrr:100,arr:1200,collected:100,outstanding:0}],
      }:{total:2,active:1,pending:0,suspended:1,branches:3,growth:[{month:'2026-12-01',tenants:2}],recent:[]})
      render(<QueryClientProvider client={new QueryClient()}>
        <Commercial session={{organization} as unknown as Session}/>
        <Totals session={{organization} as unknown as Session}/>
      </QueryClientProvider>)
      expect(await screen.findByText('Subscription plan distribution')).toBeVisible()
      expect(screen.getByText(/Standard.*STANDARD@v2/)).toBeVisible()
      const growth=await screen.findByRole('table',{name:'Tenant registrations by month'})
      expect(growth.textContent).toContain('2')
      expect(await screen.findByRole('heading',{name:'Operational analytics'})).toBeVisible()
      expect(screen.getByText('Inactive installations')).toBeVisible()
      expect(screen.getByRole('img',{name:/License events by month bar chart/})).toBeVisible()
      expect(screen.getByRole('table',{name:'License events by month exact values'}).textContent).toContain('3')
      expect(screen.getByText(/physically verified devices unavailable/i)).toBeVisible()
    })
  if (platform)
    it('retains wizard values and applies regional defaults before submission', async () => {
      user.permissions.push('tenants.view', 'tenants.create')
      location.hash = '#/tenants'
      ui()
      await signIn()
      click('Register gym')
      enter('Gym name', 'Test Club')
      enter('Gym code', 'TEST')
      click('Continue')
      expect(screen.getByLabelText('Currency')).toHaveValue('PKR')
      expect(screen.getByLabelText('Time zone')).toHaveValue('Asia/Karachi')
      click('Back')
      expect(screen.getByLabelText('Gym name')).toHaveValue('Test Club')
      expect(calls).not.toContain('/api/v1/platform/tenants')
    })
  it('accepts keyboard input and exposes the password visibility control', async () => {
    ui()
    const keyboard = userEvent.setup()
    await keyboard.click(screen.getByLabelText('Password'))
    await keyboard.tab()
    await keyboard.keyboard('{Enter}')
    expect(screen.getByLabelText('Password')).toHaveAttribute('type', 'text')
  })
  it('offers recovery verification and hides server errors', async () => {
    failed = true
    ui()
    credentials()
    click('Use recovery code')
    enter('Recovery code', 'a'.repeat(64))
    click('Sign in')
    expect(await screen.findByRole('alert')).toHaveTextContent('could not verify')
    expect(document.body).not.toHaveTextContent('hidden internal detail')
  })
  it('requires a valid invitation and displays recovery codes only after activation', async () => {
    ui()
    click('Activate account')
    if (tenantId) enter('Gym ID', tenantId)
    enter('User ID', crypto.randomUUID())
    enter('Invitation token', 'a'.repeat(64))
    click('Continue')
    await screen.findByText('TESTKEY')
    enter('New password', crypto.randomUUID())
    enter('Authenticator code', '123456')
    click('Activate account')
    await screen.findByText('saved-first-code')
    click('I saved my codes')
    expect(screen.queryByText('saved-first-code')).toBeNull()
  })
  it('loads real paths for the realm and denies an unauthorized deep link', async () => {
    location.hash = '#/users'
    ui()
    await signIn()
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Access denied')
    expect(screen.queryByRole('link', { name: /Staff|User administration/ })).toBeNull()
    expect(calls).toContain(path + '/permissions')
    expect(calls).toContain(path + '/me')
  })
  it('selects themes and reports failed health checks', async () => {
    health = false
    ui()
    await screen.findByText('Cloud API unavailable')
    click('Theme')
    for (const theme of premiumThemes) {
      expect(screen.getByRole('button', { name: theme.name })).toHaveAttribute('aria-pressed', 'false')
    }
    const midnight = screen.getByRole('button', { name: 'Midnight Gold' })
    fireEvent.pointerEnter(midnight)
    expect(document.documentElement.dataset.theme).toBe('midnight-gold')
    expect(screen.getByLabelText('Midnight Gold theme preview')).toBeVisible()
    fireEvent.click(midnight)
    expect(document.documentElement.dataset.theme).toBe('midnight-gold')
    click('Theme')
    click('light')
    expect(document.documentElement.dataset.theme).toBe('light')
    click('Theme')
    click('system')
    expect(document.documentElement.dataset.theme).toBe('system')
    click('Theme')
    click('Disabled')
    expect(document.documentElement.dataset.motionMode).toBe('disabled')
  })
  it('offers a dedicated accessible appearance page with all selectable themes', async () => {
    user.permissions.push('settings.view')
    location.hash = '#/appearance'
    ui()
    await signIn()
    expect(await screen.findByRole('heading', { name: 'Appearance & personalization' })).toBeVisible()
    for (const theme of premiumThemes) expect(screen.getByRole('button', { name: theme.name })).toBeVisible()
    expect(screen.getByRole('button', { name: 'Reset account to inherited appearance' })).toBeVisible()
    expect(document.querySelector('a[href="#/appearance"]')).toHaveAttribute('aria-current', 'page')
  })
  it('does not persist tokens and clears private cache on logout', async () => {
    const api = new Session(path, false)
    await api.login(body)
    api.query.setQueryData(['secret'], user)
    await api.logout()
    expect(api.query.getQueryData(['secret'])).toBeUndefined()
    expect(api.snapshot().user).toBeUndefined()
    expect(calls).toContain(path + '/logout')
    expect(localStorage.length + sessionStorage.length).toBe(0)
  })
  it('serializes concurrent refresh calls and clears revoked sessions', async () => {
    const api = new Session(path, false)
    await api.login(body)
    await Promise.all([api.refresh(), api.refresh(), api.refresh()])
    expect(renewed).toBe(1)
    await expect(api.read('users', new AbortController().signal)).rejects.toMatchObject({ status: 403 })
    expect(api.snapshot().user).toEqual(user)
    revoked = true
    await api.check()
    expect(api.snapshot().reason).toBe('expired')
  })
  it('expires rather than keeping private data after a failed renewal', async () => {
    vi.useFakeTimers()
    const api = new Session(path, false)
    await api.login(body)
    failed = true
    await vi.advanceTimersByTimeAsync(840000)
    expect(api.snapshot().reason).toBe('expired')
  })
  it('formats PKR and local times for English and Urdu without inventing tenant data', () => {
    expect(formatAmount(100, 'en-PK')).toContain('100')
    expect(formatAmount(100, 'ur-PK')).toMatch(/Rs|PKR|روپے/)
    expect(formatDate('2026-01-01T20:00:00Z', 'en-PK')).toMatch(/02|2 Jan/)
  })
  if (!platform)
    it('rejects malformed installation credentials before any setup request', async () => {
      render(<Portal path="/api/v1/auth" local />)
      click('Start activation')
      enter('Local operator code', 'invalid')
      enter('Installation invitation', 'bad')
      click('Verify installation')
      expect(await screen.findByText('Check both codes before connecting.')).toBeVisible()
      expect(calls).not.toContain('/api/v1/setup/activation')
    })
  if (!platform)
    it('shows an honest empty Sync Center and no fictional counts', async () => {
      user.permissions.push('sync.view')
      location.hash = '#/sync'
      ui()
      await signIn()
      expect(await screen.findByText('No registered installations')).toBeVisible()
      expect(screen.queryByText('Sync now')).toBeNull()
    })
  if (!platform)
    it('limits the member directory to assigned permissions', async () => {
      user.permissions.push('members.view')
      location.hash = '#/members'
      ui()
      await signIn()
      expect(await screen.findByText('No matching members')).toBeVisible()
      expect(screen.queryByText('Add member')).toBeNull()
    })
  if (!platform)
    it('shows a branch membership overview without owner controls', async () => {
      user.permissions.push('memberships.view')
      user.branches = [crypto.randomUUID()]
      location.hash = '#/memberships'
      ui()
      await signIn()
      expect(await screen.findByText('No packages at this branch')).toBeVisible()
      expect(screen.queryByText('Review package')).toBeNull()
      expect(calls.some((c) => c.includes('branch=' + user.branches[0]))).toBe(true)
    })
  if (!platform)
    it('scopes finance to the selected branch without unauthorized exports', async () => {
      user.permissions.push('finance.view')
      user.branches = [crypto.randomUUID()]
      location.hash = '#/finance'
      ui()
      await signIn()
      expect(await screen.findByText('No financial entries')).toBeVisible()
      expect(screen.queryByText('Export finance page')).toBeNull()
      expect(calls.some((c) => c.includes('finance?branch=' + user.branches[0]))).toBe(true)
    })
  if (!platform)
    it('filters the device catalog without claiming enrollment', async () => {
      user.permissions.push('devices.view')
      location.hash = '#/devices'
      ui()
      await signIn()
      const search = await screen.findByLabelText('Find model', {}, { timeout: 4000 })
      fireEvent.change(search, { target: { value: 'ASA1222E' } })
      expect(screen.getByText(/Dahua · ASA1222E/)).toBeVisible()
      expect(screen.queryByText(/Hikvision · DS-K1T804/)).toBeNull()
    })
  if (!platform)
    it('limits expense readers to the assigned activity without posting or exports', async () => {
      user.permissions.push('expenses.view')
      user.branches = [crypto.randomUUID()]
      location.hash = '#/expenses'
      ui()
      await signIn()
      expect(await screen.findByText('No matching activity on this page', {}, { timeout: 4000 })).toBeVisible()
      expect(screen.queryByText('Save expense draft')).toBeNull()
      expect(screen.queryByText('Export ledger CSV')).toBeNull()
    })
  it('restricts license management to authorized roles', async () => {
    location.hash = '#/licenses'
    ui()
    await signIn()
    expect(document.querySelector('a[href="#/licenses"]')).toBeNull()
    expect(screen.queryByText('Approve issuance')).toBeNull()
  })
  it('restricts commercial plan administration', async () => {
    if (platform) user.permissions.push('billing.view')
    location.hash = platform ? '#/plans' : '#/subscription'
    ui()
    await signIn()
    if (platform) expect(await screen.findByText('No plans published')).toBeVisible()
    else expect(document.querySelector('a[href="#/subscription"]')).toBeNull()
    expect(screen.queryByRole('button', { name: 'Create plan' })).toBeNull()
  })
  it('never offers offline production authentication', async () => {
    render(<Portal path="/api/v1/auth" local />)
    await waitFor(() => expect(screen.getByText(/Offline sign-in is disabled/)).toBeVisible())
    expect(screen.queryByLabelText('Password')).toBeNull()
  })
}
