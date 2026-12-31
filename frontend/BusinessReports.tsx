import {useState,type FormEvent} from 'react'
import {useQuery} from '@tanstack/react-query'
import type {Session} from './client'
import {formatAmount,type Locale} from './region'
import {Button,Card} from './ui'
import './business-reports.css'

type Report={from:string;to:string;currency:string;
  members:{registered:number;active:number;newMembers:number}|null;
  memberships:{active:number;frozen:number;suspended:number;expired:number;scheduled:number;cancelled:number;
    assignments:number;renewals:number;expiringWithin7Days:number;expiringWithin15Days:number;
    expiringWithin30Days:number;activeByPlan:Record<string,number>;activeByPackageVersion:Record<string,number>;
    retentionEligibleMembers:number;retainedWithin30Days:number;notRenewedWithin30Days:number;
    retentionRateWithin30Days:number|null}|null;
  attendance:{confirmedEntries:number;uniqueVisitors:number;peakHour:number|null;
    byHour:{hour:number;recordedEntries:number;uniqueMembers:number}[];
    byWeekday:{isoDay:number;recordedEntries:number;uniqueMembers:number}[];
    byWeekdayHour:{isoDay:number;hour:number;recordedEntries:number;uniqueMembers:number}[]}|null;
  timeSlots:{available:boolean;unavailableReason:string|null;attributedObservations:number;
    slots:{slot:string;name:string;fullDay:boolean;assignedMembers:number;entryObservations:number;uniqueMembers:number}[]};
  finance:{cashReceived:number;refunds:number;collections:number;invoicedCharges:number;otherIncome:number;
    expenses:number;managementOperatingResult:number;cashInflow:number;cashOutflow:number;netCashMovement:number;
    accountMovements:{account:string;externalDebit:number;externalCredit:number;openingBalanceNet:number;internalTransferNet:number}[];
    paymentMethods:{method:string;collections:number;refunds:number;netCollections:number}[];
    payments:PaymentAnalytics|null;
    paymentsAvailable:boolean;
    packagePerformance:{packageVersion:string;invoiceCount:number;invoiced:number;allocatedPayments:number;credits:number;outstanding:number}[];
    packagePerformanceAvailable:boolean;
    forecastAvailable:boolean;forecast:{asOf:string;through:string;eligibleRenewals:number;potentialRenewalAtStoredPlanPrice:number;
      scheduledInvoices:number;scheduledInvoiceBalance:number;ambiguousMemberships:number}|null;
    receivables:{available:boolean;current:AgingBucket|null;days1To30:AgingBucket|null;days31To60:AgingBucket|null;
      days61To90:AgingBucket|null;over90:AgingBucket|null;missingDueDate:AgingBucket|null}}|null;
  daily:{day:string;newMembers:number|null;confirmedEntries:number|null;uniqueMembers:number|null;
    collections:number|null;income:number|null;expenses:number|null}[]}
type Range={from:string;to:string}
type AgingBucket={invoiceCount:number;outstanding:number}
type InvoiceMetric={invoiceCount:number;invoiced:number;paid:number;credited:number;outstanding:number}
type PaymentAnalytics={paid:InvoiceMetric;partiallyPaid:InvoiceMetric;unpaid:InvoiceMetric;overdue:InvoiceMetric;credited:InvoiceMetric;
  verifiedPayments:number;pendingPayments:number;rejectedPayments:number;refundedPayments:number;reversedPayments:number;
  verifiedPaymentAmount:number;pendingPaymentAmount:number;refundAmount:number;advanceBalance:number}
type BranchChoice={id:string;name:string}
type BranchComparison={branch:string;registered:number|null;active:number|null;newMembers:number|null;confirmedEntries:number|null;
  uniqueVisitMembers:number|null;collections:number|null;invoicedCharges:number|null;otherIncome:number|null;operatingExpenses:number|null;managementOperatingResult:number|null}
const date=(value:string)=>new Intl.DateTimeFormat(undefined,{dateStyle:'medium',timeZone:'UTC'}).format(new Date(value+'T12:00:00Z'))
const amount=(value:number,currency:string,locale:Locale)=>formatAmount(value,locale,currency)
const count=(value:number|null)=>value==null?'Unavailable':value.toLocaleString()

export default function BusinessReports({session,branch,branches=[],permissions,locale}:{session:Session;branch:string;
  branches?:BranchChoice[];permissions:string[];locale:Locale}) {
  const [range,choose]=useState<Range>({from:'',to:''})
  const [applied,setApplied]=useState<Range>({from:'',to:''})
  const [comparisonBranches,setComparisonBranches]=useState<string[]>(branch?[branch]:[])
  const [message,notify]=useState('')
  const canFinance=permissions.includes('finance.reports')
  const canExport=permissions.includes('reports.export')
  const report=useQuery({queryKey:['business-report',branch,applied,canFinance],retry:false,
    enabled:!!branch && !session.local && permissions.includes('reports.view'),
    queryFn:({signal})=>session.organization<Report>(`gym/reports?branch=${encodeURIComponent(branch)}&currency=PKR${
      applied.from&&applied.to?`&from=${applied.from}&to=${applied.to}`:''}`,undefined,signal)})
  const data=report.data
  const comparison=useQuery({queryKey:['business-report-branches',comparisonBranches,applied],retry:false,
    enabled:!session.local && permissions.includes('reports.view') && comparisonBranches.length>=2,
    queryFn:({signal})=>{
      const query=new URLSearchParams({currency:'PKR'})
      comparisonBranches.forEach(id=>query.append('branches',id))
      if(applied.from&&applied.to) {query.set('from',applied.from);query.set('to',applied.to)}
      return session.organization<{rows:BranchComparison[];attribution:string;attendanceAvailable:boolean;financeAvailable:boolean;sourceLimit:number}>(`gym/reports/branches?${query}`,undefined,signal)
    }})
  const peak=Math.max(1,...(data?.daily??[]).map(x=>x.confirmedEntries??0))
  function submit(event:FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if(!range.from || !range.to || range.from>range.to) {notify('Choose a valid start and end date.');return}
    const days=(Date.parse(range.to+'T00:00:00Z')-Date.parse(range.from+'T00:00:00Z'))/86400000+1
    if(days>366) {notify('Choose a period of 366 days or less.');return}
    notify('');setApplied(range)
  }
  async function exportCsv() {
    try {
      const query=`gym/reports?branch=${encodeURIComponent(branch)}&currency=PKR${
        applied.from&&applied.to?`&from=${applied.from}&to=${applied.to}`:''}&export=true`
      const csv=await session.organization<string>(query)
      const url=URL.createObjectURL(new Blob([csv],{type:'text/csv;charset=utf-8'}))
      const link=document.createElement('a');link.href=url;link.download='business-report.csv';link.click()
      setTimeout(()=>URL.revokeObjectURL(url),1000)
      notify('Report CSV downloaded.')
    } catch {notify('Export denied or unavailable.')}
  }
  async function exportXlsx() {
    try {
      const query=`gym/reports?branch=${encodeURIComponent(branch)}&currency=PKR&export=true&format=xlsx${
        applied.from&&applied.to?`&from=${applied.from}&to=${applied.to}`:''}`
      const blob=await session.organizationBlob(query)
      const url=URL.createObjectURL(blob)
      const link=document.createElement('a');link.href=url;link.download='business-report.xlsx';link.click()
      setTimeout(()=>URL.revokeObjectURL(url),1000)
      notify('Report XLSX downloaded.')
    } catch {notify('XLSX export denied or unavailable.')}
  }
  if(!branch || session.local)return <Card>Select an authorized cloud branch to view business reports.</Card>
  if(!data)return <Card><h2>Business reports</h2><p>{report.isError?'Report data is unavailable. Check access and try again.':'Loading branch report…'}</p></Card>
  return <section className="org">
    {branches.length>1&&<Card><h3>Compare authorized branches</h3>
      <p>Choose two or more branches. The server checks access to every selected branch. Member account counts use home branch; attendance uses visit branch. A person visiting multiple branches appears once in each branch row.</p>
      <fieldset><legend>Branches (up to 32)</legend>{branches.slice(0,32).map(item=><label key={item.id}>
        <input type="checkbox" checked={comparisonBranches.includes(item.id)} disabled={!comparisonBranches.includes(item.id)&&comparisonBranches.length>=32}
          onChange={event=>setComparisonBranches(current=>event.target.checked?[...current,item.id]:current.filter(id=>id!==item.id))}/>{item.name}</label>)}</fieldset>
      {comparisonBranches.length>=2&&<div className="table-scroll">{comparison.isError?<p role="status">Branch comparison is unavailable or not authorized.</p>:comparison.data?<>
        <table><caption>Branch business comparison for {date(comparison.data.rows.length?applied.from||data.from:data.from)} â€“ {date(applied.to||data.to)}</caption>
          <thead><tr><th scope="col">Branch</th><th scope="col">Home-branch members</th><th scope="col">Active</th><th scope="col">New</th>
            <th scope="col">Visit-branch entries</th><th scope="col">Unique visiting members</th>{canFinance&&<>
            <th scope="col">Net collections</th><th scope="col">Invoice charges</th><th scope="col">Other income</th><th scope="col">Operating expenses</th><th scope="col">Management result</th></>}</tr></thead>
          <tbody>{comparison.data.rows.map(row=><tr key={row.branch}><th scope="row">{branches.find(item=>item.id===row.branch)?.name??row.branch}
            </th><td>{count(row.registered)}</td><td>{count(row.active)}</td><td>{count(row.newMembers)}</td>
            <td>{count(row.confirmedEntries)}</td><td>{count(row.uniqueVisitMembers)}</td>{canFinance&&<>
            <td>{row.collections==null?'Unavailable':amount(row.collections,data.currency,locale)}</td><td>{row.invoicedCharges==null?'Unavailable':amount(row.invoicedCharges,data.currency,locale)}</td>
            <td>{row.otherIncome==null?'Unavailable':amount(row.otherIncome,data.currency,locale)}</td><td>{row.operatingExpenses==null?'Unavailable':amount(row.operatingExpenses,data.currency,locale)}</td>
            <td>{row.managementOperatingResult==null?'Unavailable':amount(row.managementOperatingResult,data.currency,locale)}</td></>}</tr>)}</tbody>
        </table><p>{comparison.data.attribution} Finance totals use journal branch and the existing management reporting basis.</p>
        {(!comparison.data.attendanceAvailable||!comparison.data.financeAvailable)&&<p role="status">Some branch metrics are unavailable because permission is missing or the bounded {comparison.data.sourceLimit.toLocaleString()}-event source limit was exceeded.</p>}
      </>:<p role="status">Loading authorized branch comparisonâ€¦</p>}</div>}
    </Card>}
    <Card>
      <div className="eyebrow">Branch analytics · {data.currency}</div>
      <h2>Business reports</h2>
      <form className="row" onSubmit={submit}>
        <label>From<input aria-label="Report from" type="date" required value={range.from||data.from} onChange={e=>choose({...range,from:e.target.value})}/></label>
        <label>To<input aria-label="Report to" type="date" required value={range.to||data.to} onChange={e=>choose({...range,to:e.target.value})}/></label>
        <Button type="submit">Apply date range</Button>
        {canExport&&<><Button type="button" onClick={exportCsv}>Export CSV</Button>
          <Button type="button" onClick={exportXlsx}>Export XLSX</Button></>}
      </form>
      <p role="status">{message}</p>
      <p>{date(data.from)} – {date(data.to)}. Figures use branch records for this inclusive business-date range.</p>
      {(data.members||data.attendance)&&<div className="org-stats">
        {data.members&&<><div>Registered member accounts<strong>{data.members.registered.toLocaleString()}</strong></div>
          <div>Current active accounts<strong>{data.members.active.toLocaleString()}</strong></div>
          <div>New registrations<strong>{data.members.newMembers.toLocaleString()}</strong></div></>}
        {data.attendance&&<><div>Recorded eligible entries<strong>{data.attendance.confirmedEntries.toLocaleString()}</strong></div>
          <div>Unique members with entries<strong>{data.attendance.uniqueVisitors.toLocaleString()}</strong></div></>}
      </div>}
      {data.attendance&&<p>Recorded entries are software observations. They do not verify physical entry.</p>}
      {data.attendance&&<p>Peak recorded observation hour: {data.attendance.peakHour==null?'Unavailable':
        `${String(data.attendance.peakHour).padStart(2,'0')}:00–${String((data.attendance.peakHour+1)%24).padStart(2,'0')}:00`}</p>}
    </Card>
    {data.attendance&&<Card><h3>Attendance observations by local hour and weekday</h3>
      <p>Hourly values use tenant timezone. Counts are observations and do not represent occupancy.</p>
      <div className="table-scroll"><table><caption>Recorded eligible entries by local hour</caption>
        <thead><tr><th scope="col">Hour</th><th scope="col">Recorded entries</th><th scope="col">Unique members</th></tr></thead>
        <tbody>{data.attendance.byHour.map(row=><tr key={row.hour}><th scope="row">{String(row.hour).padStart(2,'0')}:00</th>
          <td>{row.recordedEntries.toLocaleString()}</td><td>{row.uniqueMembers.toLocaleString()}</td></tr>)}</tbody>
      </table></div>
      <div className="table-scroll"><table><caption>Recorded eligible entries by ISO weekday</caption>
        <thead><tr><th scope="col">Weekday number (Monday = 1)</th><th scope="col">Recorded entries</th><th scope="col">Unique members</th></tr></thead>
        <tbody>{data.attendance.byWeekday.map(row=><tr key={row.isoDay}><th scope="row">{row.isoDay}</th>
          <td>{row.recordedEntries.toLocaleString()}</td><td>{row.uniqueMembers.toLocaleString()}</td></tr>)}</tbody>
      </table></div>
      <div className="table-scroll"><table><caption>Attendance heatmap by weekday and local hour (recorded observations)</caption>
        <thead><tr><th scope="col">Weekday</th>{Array.from({length:24},(_,hour)=><th scope="col" key={hour}>{String(hour).padStart(2,'0')}</th>)}</tr></thead>
        <tbody>{Array.from({length:7},(_,day)=>day+1).map(day=><tr key={day}><th scope="row">{day}</th>
          {Array.from({length:24},(_,hour)=>{
            const count=data.attendance!.byWeekdayHour.find(cell=>cell.isoDay===day&&cell.hour===hour)?.recordedEntries??0
            return <td key={hour} aria-label={`${count} recorded observations`}>{count.toLocaleString()}</td>
          })}</tr>)}</tbody>
      </table><p>Monday is 1, Sunday is 7. Cells count observations in tenant-local time; they do not estimate occupancy.</p></div>
    </Card>}
    {data.attendance&&<Card><h3>Logical time-slot utilization</h3>
      {data.timeSlots.available?<><p>{data.timeSlots.attributedObservations.toLocaleString()} entry observations were attributed to one matching direct-member logical slot. The overlap rule assigns an observation to the shortest open interval, then the lowest slot ID. This is a desired-policy correlation, not evidence that a physical device enforced the schedule or that a member entered.</p>
        <div className="table-scroll"><table><caption>Current direct-member assignments and period observations by logical slot</caption>
          <thead><tr><th scope="col">Time slot</th><th scope="col">Schedule</th><th scope="col">Assigned members at period end</th>
            <th scope="col">Entry observations attributed</th><th scope="col">Unique members observed</th></tr></thead>
          <tbody>{data.timeSlots.slots.map(row=><tr key={row.slot}><th scope="row">{row.name}</th>
            <td>{row.fullDay?'24-hour access':'Configured weekly logical schedule'}</td>
            <td>{row.assignedMembers.toLocaleString()}</td><td>{row.entryObservations.toLocaleString()}</td><td>{row.uniqueMembers.toLocaleString()}</td></tr>)}</tbody>
        </table><p>Exact package and version assignments are included when membership history and the matching policy snapshot are available. Ambiguous overrides, incomplete membership history, door-specific policies without door observations, and policy history beyond the bounded read remain unavailable. Counts correlate authorized schedules with recorded observations; they do not verify physical entry.</p></div>
      </>:<p role="status">Logical time-slot analytics are unavailable: {data.timeSlots.unavailableReason??'policy evidence is incomplete'}.</p>}
    </Card>}
    {canFinance&&data.finance&&<Card>
      <h3>Financial activity</h3>
      <p>Collections, invoice charges, other income and expenses are separate journal measures. The management result uses invoice charges plus other income less operating expenses; it is not statutory accounting advice.</p>
      <div className="org-stats">
        <div>Collections<strong>{amount(data.finance.collections,data.currency,locale)}</strong></div>
        <div>Cash received<strong>{amount(data.finance.cashReceived,data.currency,locale)}</strong></div>
        <div>Refunds and reversals<strong>{amount(data.finance.refunds,data.currency,locale)}</strong></div>
        <div>Invoiced charges<strong>{amount(data.finance.invoicedCharges,data.currency,locale)}</strong></div>
        <div>Other income<strong>{amount(data.finance.otherIncome,data.currency,locale)}</strong></div>
        <div>Expenses<strong>{amount(data.finance.expenses,data.currency,locale)}</strong></div>
        <div>Management operating result<strong>{amount(data.finance.managementOperatingResult,data.currency,locale)}</strong></div>
        <div>Net cash movement<strong>{amount(data.finance.netCashMovement,data.currency,locale)}</strong></div>
      </div>
      <div className="table-scroll"><table><caption>Journal movement by financial account for the selected period</caption>
        <thead><tr><th scope="col">Account</th><th scope="col">External debits</th><th scope="col">External credits</th>
          <th scope="col">Opening balance movement</th><th scope="col">Internal transfer net</th></tr></thead>
        <tbody>{data.finance.accountMovements.map(row=><tr key={row.account}><th scope="row">{row.account}</th>
          <td>{amount(row.externalDebit,data.currency,locale)}</td><td>{amount(row.externalCredit,data.currency,locale)}</td>
          <td>{amount(row.openingBalanceNet,data.currency,locale)}</td><td>{amount(row.internalTransferNet,data.currency,locale)}</td></tr>)}</tbody>
      </table><p>Account journal movements are not closing account balances. Opening entries and transfers are shown separately from external movement.</p></div>
      {!!data.finance.paymentMethods.length&&<div className="table-scroll"><table><caption>Verified collections by recorded payment method</caption>
        <thead><tr><th scope="col">Recorded method</th><th scope="col">Collections</th><th scope="col">Refunds and reversals</th><th scope="col">Net collections</th></tr></thead>
        <tbody>{data.finance.paymentMethods.map(row=><tr key={row.method}><th scope="row">{row.method}</th>
          <td>{amount(row.collections,data.currency,locale)}</td><td>{amount(row.refunds,data.currency,locale)}</td>
          <td>{amount(row.netCollections,data.currency,locale)}</td></tr>)}</tbody>
      </table><p>Only verified journal events with a recorded method are included; unclassified events are not assigned a method.</p></div>}
      <h4>Outstanding receivables by actual invoice due date</h4>
      {data.finance.receivables.available?<div className="table-scroll"><table><caption>Receivable aging as of {date(data.to)}</caption>
        <thead><tr><th scope="col">Aging bucket</th><th scope="col">Outstanding invoices</th><th scope="col">Balance</th></tr></thead>
        <tbody>{([['Current',data.finance.receivables.current],['1–30 days overdue',data.finance.receivables.days1To30],
          ['31–60 days overdue',data.finance.receivables.days31To60],['61–90 days overdue',data.finance.receivables.days61To90],
          ['Over 90 days overdue',data.finance.receivables.over90],['Missing due date',data.finance.receivables.missingDueDate]] as const)
          .map(([label,bucket])=><tr key={label}><th scope="row">{label}</th>
            <td>{bucket?.invoiceCount.toLocaleString()??'Unavailable'}</td>
            <td>{bucket?amount(bucket.outstanding,data.currency,locale):'Unavailable'}</td></tr>)}</tbody>
      </table></div>:<p role="status">Receivable aging is unavailable because the bounded history limit was exceeded.</p>}
      {data.finance.paymentsAvailable&&data.finance.payments&&<><h4>Invoice status and payment reconciliation</h4><div className="table-scroll"><table>
        <caption>Invoice and payment totals through {date(data.to)}</caption>
        <thead><tr><th scope="col">Invoice status</th><th scope="col">Invoices</th><th scope="col">Invoiced</th>
          <th scope="col">Paid</th><th scope="col">Credited</th><th scope="col">Outstanding</th></tr></thead>
        <tbody>{([['Paid',data.finance.payments.paid],['Partially paid',data.finance.payments.partiallyPaid],
          ['Invoices with outstanding balance',data.finance.payments.unpaid],['Overdue subset',data.finance.payments.overdue],
          ['Credited',data.finance.payments.credited]] as const).map(([label,row])=><tr key={label}>
          <th scope="row">{label}</th><td>{row.invoiceCount.toLocaleString()}</td><td>{amount(row.invoiced,data.currency,locale)}</td>
          <td>{amount(row.paid,data.currency,locale)}</td><td>{amount(row.credited,data.currency,locale)}</td>
          <td>{amount(row.outstanding,data.currency,locale)}</td></tr>)}</tbody></table></div>
        <div className="table-scroll"><table><caption>Payment and advance status through {date(data.to)}</caption>
          <thead><tr><th scope="col">Measure</th><th scope="col">Count</th><th scope="col">Amount</th></tr></thead>
          <tbody><tr><th scope="row">Posted payments</th><td>{data.finance.payments.verifiedPayments.toLocaleString()}</td><td>{amount(data.finance.payments.verifiedPaymentAmount,data.currency,locale)}</td></tr>
            <tr><th scope="row">Pending payments</th><td>{data.finance.payments.pendingPayments.toLocaleString()}</td><td>{amount(data.finance.payments.pendingPaymentAmount,data.currency,locale)}</td></tr>
            <tr><th scope="row">Rejected payments</th><td>{data.finance.payments.rejectedPayments.toLocaleString()}</td><td>—</td></tr>
            <tr><th scope="row">Fully refunded payments</th><td>{data.finance.payments.refundedPayments.toLocaleString()}</td><td>—</td></tr>
            <tr><th scope="row">Reversed payments</th><td>{data.finance.payments.reversedPayments.toLocaleString()}</td><td>—</td></tr>
            <tr><th scope="row">Refunds and reversals</th><td>—</td><td>{amount(data.finance.payments.refundAmount,data.currency,locale)}</td></tr>
            <tr><th scope="row">Unapplied advance balance</th><td>—</td><td>{amount(data.finance.payments.advanceBalance,data.currency,locale)}</td></tr>
          </tbody></table><p>Invoice statuses use existing ledger allocations and actual due dates. Payment totals use per-member ledger status; pending amounts are not cash receipts.</p></div></>}
      {!data.finance.paymentsAvailable&&<p role="status">Invoice and payment status analytics are unavailable because the bounded finance history limit was exceeded.</p>}
      <h4>Historical package invoice performance</h4>
      {data.finance.packagePerformanceAvailable?<div className="table-scroll"><table>
        <caption>Invoice amounts attributed to stored membership package versions through {date(data.to)}</caption>
        <thead><tr><th scope="col">Historical package version</th><th scope="col">Invoices</th><th scope="col">Invoiced</th>
          <th scope="col">Allocated payments</th><th scope="col">Credits</th><th scope="col">Outstanding</th></tr></thead>
        <tbody>{data.finance.packagePerformance.map(row=><tr key={row.packageVersion}>
          <th scope="row">{row.packageVersion}</th><td>{row.invoiceCount.toLocaleString()}</td>
          <td>{amount(row.invoiced,data.currency,locale)}</td><td>{amount(row.allocatedPayments,data.currency,locale)}</td>
          <td>{amount(row.credits,data.currency,locale)}</td><td>{amount(row.outstanding,data.currency,locale)}</td></tr>)}</tbody>
      </table><p>Historical invoice versions use the stored membership period reference. Allocated payments are ledger allocations, not package price or package profit.</p></div>
        :<p role="status">Historical package invoice comparison is unavailable without membership permission and complete bounded finance history.</p>}
      <h4>30-day business exposure</h4>
      {data.finance.forecastAvailable&&data.finance.forecast?<><div className="org-stats">
        <div>Eligible renewable memberships<strong>{data.finance.forecast.eligibleRenewals.toLocaleString()}</strong></div>
        <div>Potential renewal at stored package price<strong>{amount(data.finance.forecast.potentialRenewalAtStoredPlanPrice,data.currency,locale)}</strong></div>
        <div>Invoices due in next 30 days<strong>{data.finance.forecast.scheduledInvoices.toLocaleString()}</strong></div>
        <div>Outstanding balance due in next 30 days<strong>{amount(data.finance.forecast.scheduledInvoiceBalance,data.currency,locale)}</strong></div>
      </div><p>Renewal exposure assumes each eligible member renews once at the stored package version price; it excludes joining fees and is not guaranteed revenue. Scheduled invoice balance uses actual due dates and current ledger allocations. {data.finance.forecast.ambiguousMemberships.toLocaleString()} members with ambiguous active terms were excluded.</p></>
        :<p role="status">Forecast indicators are unavailable because membership and complete bounded finance history are required.</p>}
    </Card>}
    {data.memberships&&<Card><h3>Membership activity</h3>
      <div className="org-stats">
        <div>Active memberships<strong>{data.memberships.active.toLocaleString()}</strong></div>
        <div>Frozen<strong>{data.memberships.frozen.toLocaleString()}</strong></div>
        <div>Suspended<strong>{data.memberships.suspended.toLocaleString()}</strong></div>
        <div>Expired<strong>{data.memberships.expired.toLocaleString()}</strong></div>
        <div>Scheduled<strong>{data.memberships.scheduled.toLocaleString()}</strong></div>
        <div>Cancelled<strong>{data.memberships.cancelled.toLocaleString()}</strong></div>
        <div>Assignments in period<strong>{data.memberships.assignments.toLocaleString()}</strong></div>
        <div>Renewals in period<strong>{data.memberships.renewals.toLocaleString()}</strong></div>
        <div>Expiring within 7 days<strong>{data.memberships.expiringWithin7Days.toLocaleString()}</strong></div>
        <div>Expiring within 15 days<strong>{data.memberships.expiringWithin15Days.toLocaleString()}</strong></div>
        <div>Expiring within 30 days<strong>{data.memberships.expiringWithin30Days.toLocaleString()}</strong></div>
        <div>Members with complete 30-day retention window<strong>{data.memberships.retentionEligibleMembers.toLocaleString()}</strong></div>
        <div>Renewed within 30 days<strong>{data.memberships.retainedWithin30Days.toLocaleString()}</strong></div>
        <div>Not renewed in complete 30-day window<strong>{data.memberships.notRenewedWithin30Days.toLocaleString()}</strong></div>
        <div>30-day retention rate<strong>{data.memberships.retentionRateWithin30Days==null?'Unavailable':`${data.memberships.retentionRateWithin30Days.toFixed(2)}%`}</strong></div>
      </div>
      <p>The non-renewal count measures members without a recorded renewal during a complete 30-day observation window. It is not a confirmed churn measure.</p>
      {!!Object.keys(data.memberships.activeByPlan).length&&<ul aria-label="Active memberships by package">
        {Object.entries(data.memberships.activeByPlan).sort(([a],[b])=>a.localeCompare(b)).map(([plan,count])=><li key={plan}>{plan} · {count.toLocaleString()}</li>)}
      </ul>}
      {!!Object.keys(data.memberships.activeByPackageVersion).length&&<div className="table-scroll"><table><caption>Active memberships by historical package version</caption>
        <thead><tr><th scope="col">Package version</th><th scope="col">Active memberships</th></tr></thead>
        <tbody>{Object.entries(data.memberships.activeByPackageVersion).sort(([a],[b])=>a.localeCompare(b)).map(([plan,count])=><tr key={plan}>
          <th scope="row">{plan}</th><td>{count.toLocaleString()}</td></tr>)}</tbody>
      </table><p>Version counts use stored membership terms. Invoice totals and collections are reported separately.</p></div>}
    </Card>}
    <Card><h3>Daily activity</h3>
      {data.attendance&&<div className="report-trend-scroll"><div className="report-trend" role="img"
        aria-label="Bar chart of recorded eligible entries. Detailed dates and counts are in the table below."
        style={{gridTemplateColumns:`repeat(${data.daily.length},minmax(3px,1fr))`}}>
        {data.daily.map(row=><span key={row.day} title={`${date(row.day)} · ${row.confirmedEntries??0}`}
          style={{height:row.confirmedEntries?`${Math.max(2,row.confirmedEntries/peak*100)}%`:'0%'}} aria-hidden="true"/>)}
      </div></div>}
      <div className="table-scroll"><table><caption>Branch activity by business date</caption>
        <thead><tr><th scope="col">Date</th>{data.members&&<th scope="col">New members</th>}{data.attendance&&<>
          <th scope="col">Recorded entries</th><th scope="col">Unique members</th></>}{canFinance&&<>
          <th scope="col">Collections</th><th scope="col">Income</th><th scope="col">Expenses</th></>}</tr></thead>
        <tbody>{data.daily.map(row=><tr key={row.day}><th scope="row">{date(row.day)}</th>
          {data.members&&<td>{row.newMembers?.toLocaleString()??'—'}</td>}{data.attendance&&<>
            <td>{row.confirmedEntries?.toLocaleString()??'—'}</td><td>{row.uniqueMembers?.toLocaleString()??'—'}</td></>}
          {canFinance&&<><td>{row.collections==null?'—':amount(row.collections,data.currency,locale)}</td>
            <td>{row.income==null?'—':amount(row.income,data.currency,locale)}</td><td>{row.expenses==null?'—':amount(row.expenses,data.currency,locale)}</td></>}</tr>)}</tbody>
      </table></div>
    </Card>
  </section>
}
