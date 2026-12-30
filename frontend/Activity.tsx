import { useState, type FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import type { Session } from './client'
import { Button, Card, Skeleton } from './ui'
import profiles from './Catalog.json'

type Config = { name:string; model:string; vendor:string; address:string; port:number; zone:string; serial?:string; firmware?:string; variant?:string; masterController?:string; protocol:string }
type Review = { installation:string; device:string; operation:string; code:string; wallTime:string }
type Reception = { device:string; recorded:string; received:string; occurred?:string; wallTime:string }
type Summary = {selectedDay:string;checkIns:number;unique:number;checkOuts:number;visits:number;last?:string;hours:{hour:number;count:number}[]}
type Entry = {
  input: { operation: string; kind: string; code?: string; installation?: string; device?:string; enabled:boolean; configuration?: Config }
  at: string
  status: string
  decision?: string
  memberNumber?: string
}
type Props = { session: Session; branch: string; devices: boolean; permissions: string[]; profile?:string }

export default function Activity({ session, branch, devices, permissions, profile }: Props) {
  const client=useQueryClient()
  const [page, change] = useState(1)
  const [day, filter] = useState('')
  const [message, announce] = useState('')
  const [pending, busy] = useState(false)
  const [vendor, choose] = useState('ZKTeco')
  const [action, select] = useState(devices ? 'register' : 'in')
  const [member, lookup] = useState('')
  const [editing, edit] = useState<Entry['input']>()
  const [reviewId, review] = useState('')
  const [reviewPage, setReviewPage] = useState(1)
  const [reviewDay, setReviewDay] = useState('')
  const [reviewDevice, setReviewDevice] = useState('')
  const cfg = editing?.configuration
  const path = devices ? 'gym/devices' : 'gym/attendance'
  const params = new URLSearchParams({ branch, page: String(page), ...(profile && { member:profile }), ...(day && { day }) })
  if (devices) {
    params.set('reviewPage', String(reviewPage))
    if (reviewDay) params.set('reviewDay', reviewDay)
    if (reviewDevice) params.set('reviewDevice', reviewDevice)
  }
  const history = useQuery({
    queryKey: [path, branch, day, page, profile, reviewPage, reviewDay, reviewDevice],
    queryFn: ({ signal }) => session.organization<{items: Entry[]; total: number; summary?:Summary; simulated?:number; review?:Review[]; moreReview?:boolean; receptions?:Reception[]; probes?:{device:string;received:string;state:number;duration:number}[]}>(path + '?' + params, undefined, signal),
    enabled: !!branch,
    refetchInterval: devices ? false : 30000,
    retry: false,
  })
  const canWrite = permissions.includes(devices ? 'devices.configure' : 'attendance.create')
  const selected = action === 'map' ? history.data?.review?.find(x => x.operation === reviewId) : undefined
  const members = useQuery({
    queryKey: ['attendanceLookup', branch, member],
    queryFn: ({ signal }) => session.organization<{items: {id:string;name:string;number:string}[]}>(
      'gym/members?' + new URLSearchParams({ branch, search: member }), undefined, signal),
    enabled: !!branch && canWrite && permissions.includes('members.view') && member.length >= 2,
    retry: false,
  })
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    if (pending) return
    const form = e.currentTarget
    const fields = Object.fromEntries(new FormData(form))
    const { name, model, address, port, protocol, zone, serial, firmware, variant, masterController, ...input } = fields
    const configuration = action === 'register' || action === 'edit' ? { name, model, vendor, address, port: Number(port), protocol, zone, serial: serial || null, firmware: firmware || null, variant: variant || null, masterController: masterController || null } : undefined
    busy(true)
    try {
      const result = await session.organization<Entry>(path, { ...input, ...(editing && {expected:editing.operation,enabled:input.enabled === 'true'}), operation: crypto.randomUUID(), branch, kind: action, configuration })
      announce([result.status, result.decision].filter(Boolean).join(' · '))
      if (editing) { edit(undefined); select('register') }
      form.reset()
      review('')
      lookup('')
      change(1)
      await history.refetch()
      if(devices) await client.invalidateQueries({queryKey:['access',branch]})
    } catch {
      announce('Request not confirmed. Check history before retrying.')
    } finally { busy(false) }
  }
  if (!branch) return <p>Select an authorized branch.</p>
  return <Card>
    <h2>{devices ? 'Device directory' : 'Attendance history'}</h2>
    {!devices && history.data?.summary && <section aria-label="Attendance summary">
      <h3>{profile ? 'Member attendance' : 'Branch attendance'} · {history.data.summary.selectedDay}</h3>
      <p>{history.data.summary.checkIns} check-ins · {history.data.summary.unique} unique members · {history.data.summary.checkOuts} check-outs</p>
      <p>{history.data.summary.hours.map(h => h.hour + ':00 · ' + h.count).join(' / ')}</p>
      <p>{history.data.summary.visits} check-ins in selection · Last visit {history.data.summary.last ? new Date(history.data.summary.last).toLocaleString() : 'Unavailable'}</p>
      <p>Manual records only · Device connectivity and pending synchronization unavailable</p>
    </section>}
    {devices && canWrite && history.data?.receptions && <details>
      <summary>Simulator attendance reception</summary>
      <p>Latest 25 simulated events for this branch. Timing includes clock differences.</p>
      {!history.data.receptions.length && <p>No simulated attendance received</p>}
      {history.data.receptions.map((x,i) => <p key={i}>
        {x.device} · Device time {x.wallTime} · Local receipt {new Date(x.received).toLocaleString()}
        {x.occurred && <> · Ingestion {Date.parse(x.received)-Date.parse(x.occurred)} ms</>}
        {' · '}Cloud record {new Date(x.recorded).toLocaleString()} · Receipt to cloud {Date.parse(x.recorded)-Date.parse(x.received)} ms
      </p>)}
    </details>}
    {devices && history.data?.probes && <details>
      <summary>Simulator command history</summary>
      {!history.data.probes.length && <p>No simulator results reported</p>}
      {history.data.probes.map((p,i) => <p key={i}>{p.device} · {['Pending','Processing','Completed','Failed','Expired','Cancelled','Unsupported','Unknown outcome'][p.state]} · {p.duration.toFixed(2)} ms · Received {new Date(p.received).toLocaleString()}</p>)}
    </details>}
    {devices && canWrite && history.data?.review && <details>
      <summary>Unknown user review</summary>
      <div className="org-fields">
        <label>Scan date on device<input type="date" value={reviewDay} onChange={e => {
          setReviewDay(e.target.value); setReviewPage(1)
        }} /></label>
        <label>Review device ID<input placeholder="All devices" key={branch} onBlur={e => {
          const id = e.target.value.trim()
          if (!id || /^[\da-f]{8}(-[\da-f]{4}){3}-[\da-f]{12}$/i.test(id)) {
            setReviewDevice(id); setReviewPage(1); announce('')
          } else announce('Enter a valid registered device ID')
        }} /></label>
      </div>
      <Button disabled={reviewPage === 1} onClick={() => setReviewPage(reviewPage-1)}>Previous scans</Button>
      <span> Page {reviewPage} </span>
      <Button disabled={!history.data.moreReview} onClick={() => setReviewPage(reviewPage+1)}>Next scans</Button>
      <p>Simulator diagnostics · {history.data.simulated} scans originally unmatched. Mapping affects future events only.</p>
      {!history.data.review.length && <p>No pending simulator mappings</p>}
      {history.data.review.map(x => <p key={x.operation}>
        {x.code} · {x.wallTime} · Device {x.device} · Event {x.operation}
        <button type="button" disabled={pending} onClick={() => {
          edit(undefined); lookup(''); select('map'); review(x.operation)
        }}>Review mapping for {x.code}</button>
      </p>)}
    </details>}
    {!profile && canWrite && <form key={selected?.operation ?? editing?.operation ?? 'new'} onSubmit={submit}>
      <fieldset disabled={pending} className="org-fields">
        <legend>{devices ? 'Device management' : 'Manual attendance'}</legend>
        <label>Operation<select value={action} onChange={e => { select(e.target.value); edit(undefined); review('') }}>
          {(devices ? (editing ? ['edit','register'] : ['register','map','diagnose']) : ['in','out', ...(permissions.includes('attendance.update') ? ['correct'] : [])]).map(x => <option key={x}>{x}</option>)}
        </select></label>
        {devices && <label>Installation ID<input name="installation" defaultValue={selected?.installation ?? editing?.installation} readOnly={!!editing || !!selected} required /></label>}
        {devices && action !== 'register' && <label>Registered device ID<input name="device" defaultValue={selected?.device ?? editing?.device ?? editing?.operation} readOnly={!!editing || !!selected} required /></label>}
        {(action === 'register' || action === 'edit') && <>
          <label>Device name<input name="name" defaultValue={cfg?.name} required /></label>
          {editing ? <label>Enabled<select name="enabled" defaultValue={String(editing.enabled)}><option value="true">Enabled</option><option value="false">Disabled</option></select></label> : <label>Device code<input name="code" pattern="[A-Z0-9_\-]+" required /></label>}
          <label>Vendor<select id="registered-vendor" value={vendor} onChange={e => choose(e.target.value)}>
            {['ZKTeco','Hikvision','Dahua'].map(x => <option key={x}>{x}</option>)}
          </select></label>
          <label>Model<select name="model" defaultValue={cfg?.model}>{profiles.filter(x => x.vendor === vendor).map(x => <option key={x.model}>{x.model}</option>)}</select></label>
          <label>Proposed protocol<select name="protocol" defaultValue={cfg?.protocol}>{(vendor === 'ZKTeco' ? ['Standalone','TA Push','AC Push','Controller SDK'] : vendor === 'Dahua' ? ['HTTP','NetSDK'] : ['ISAPI','HCNetSDK']).map(x => <option key={x} value={x}>{x === 'TA Push' ? 'TA Push · ADMS candidate' : x}</option>)}</select></label>
          {vendor === 'Dahua' && <p>HTTP/CGI documentation pending. NetSDK unavailable. Register an ASC candidate for logical access planning only.</p>}
          {vendor === 'Hikvision' && <>
            <p>Plan ISAPI over HTTPS with a private address and trusted certificate. HCNetSDK is unavailable. Record the exact variant and firmware. Secrets stay on the local worker.</p>
            <label>Optional master controller ID for DS-K27M modules<input name="masterController" defaultValue={cfg?.masterController ?? ''} readOnly={action==='edit'} /></label>
          </>}
          {vendor === 'ZKTeco' && <p>For access panels choose Controller SDK. TA Push requires the expected serial and firmware. Enter the planned private address, port and device time zone. Registration reserves inventory only.</p>}
          {['variant','serial','firmware','address','port','zone'].map(x => <label key={x}>{x}<input name={x} type={x === 'port' ? 'number' : 'text'} defaultValue={cfg?.[x as keyof Config] ?? (x === 'zone' ? 'Asia/Karachi' : '')} required={['address','port','zone'].includes(x)} /></label>)}
          <p>Inventory only. No physical connections, credentials or enrollment.</p>
        </>}
        {action === 'map' && <label>Device user ID<input name="code" defaultValue={selected?.code} readOnly={!!selected} required /></label>}
        {selected && <label><input type="checkbox" required />Confirm this identity for future scans only</label>}
        {(!devices || action === 'map') && <>
          <label>Search name or number<input value={member} onChange={e => lookup(e.target.value)} /></label>
          <label>Member<select name="member" required><option value="">Select member</option>
            {members.data?.items.map(x => <option key={x.id} value={x.id}>{x.number} · {x.name}</option>)}
          </select></label>
        </>}
        {!devices && <label>Reason<input name="reason" required maxLength={200} /></label>}
        {action === 'correct' && <label>Attendance ID to void<input name="target" required /></label>}
        <Button type="submit">{pending ? 'Submitting…' : 'Submit ' + action}</Button>
      </fieldset>
    </form>}
    <p role="status">{message}</p>
    <label>Business date<input type="date" value={day} onChange={e => { filter(e.target.value); change(1) }} /></label>
    {history.isError ? <p>History unavailable</p> : !history.data ? <Skeleton /> : <>
      <p>{history.data.total} events</p>
      {history.data.items.map(x => <details key={x.input.operation}>
        <summary>{new Date(x.at).toLocaleString()} · {x.input.kind} · {x.input.configuration?.name ?? x.memberNumber} · {x.status}</summary>
        <p>{x.input.configuration?.model} {x.input.code} {x.decision}</p>
        {x.input.configuration && canWrite && <Button onClick={() => {edit(x.input); select('edit'); choose(x.input.configuration!.vendor)}}>Edit configuration</Button>}
        <p>ID {x.input.operation}</p><p>{x.input.installation}</p>
      </details>)}
      <Button disabled={page === 1} onClick={() => change(page - 1)}>Previous</Button>
      <Button disabled={page * 25 >= history.data.total} onClick={() => change(page + 1)}>Next</Button>
    </>}
  </Card>
}
