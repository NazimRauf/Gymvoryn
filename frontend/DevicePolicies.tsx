import {useState, type FormEvent} from 'react'
import {useQuery, useQueryClient} from '@tanstack/react-query'
import type {Session} from './client'
import {Button,Card} from './ui'

type Props={session:Session;branch:string;owner:boolean}
type Device={id:string;name:string;model:string;vendor:string;zone:string;enabled:boolean;desired?:number;
  evidence:Record<string,string>;hardwareEvidence?:string;lastSyntheticReceipt?:string}
type Mapping={mapping:string;code:string;name:string;model:string;enabled:boolean;status:string;
  revision:number;methods:number;syntheticMethods:number;card?:string}
type Limits={daily:number|null;weekly:number|null;monthly:number|null;reentryMinutes:number;minimumMinutes:number}
const root='gym/access/enrollment'
const words=(s:string)=>s.replace(/([a-z])([A-Z])/g,'$1 $2')
const factors=['Fingerprint','Face','RFID card','PIN']
const labels:Record<string,string>={WithoutInternet:'Without internet',WithoutBrowser:'Without Gym Web',
  WithoutLocalService:'Without local service',WithoutComputer:'Without host computer',HistoryRetrieval:'Stored event recovery',
  DailyIntervals:'Local time slots',LocalExpiry:'Local expiry enforcement',LocalVisitLimits:'Local visit limits'}

export default function DevicePolicies({session,branch,owner}:Props) {
  const [page,setPage]=useState(1)
  const [search,find]=useState('')
  const [member,select]=useState('')
  const readiness=useQuery({queryKey:['readiness',branch,page],retry:false,enabled:!!branch,
    queryFn:({signal})=>session.organization<{rows:Device[];more:boolean}>(root+'/readiness?branch='+branch+'&page='+page,undefined,signal)})
  const members=useQuery({queryKey:['policy-members',branch,search],retry:false,enabled:owner && !!branch && search.trim().length>=2,
    queryFn:({signal})=>session.organization<{items:{id:string;number:string;name:string}[]}>('gym/members?'+new URLSearchParams({branch,search}),undefined,signal)})
  if(!branch)return null
  return <section className="org" aria-label="Device policy settings"><Card>
    <h2>Device Capability Center</h2>
    <p>Offline access readiness depends on power, enrollment, storage, clock accuracy and deployed permissions. A disconnected device cannot receive new revocations.</p>
    {readiness.isError?<p>Readiness unavailable</p>:!readiness.data?<p>Loading registrations...</p>:
      !readiness.data.rows.length?<p>No devices registered for this branch.</p>:readiness.data.rows.map(d=><details key={d.id}>
        <summary>{d.name} · {d.vendor} {d.model} · {d.enabled?'Registered':'Disabled'}</summary>
        <h3>Offline Access Readiness</h3>
        <p>{d.hardwareEvidence}</p>
        <dl>{Object.entries(d.evidence).map(([key,value])=><div key={key}><dt>{labels[key]??words(key)}</dt><dd>{words(value)}</dd></div>)}</dl>
        <h3>Permission Synchronization</h3>
        <p>Desired revision {d.desired??'unassigned'} · Applied revision and readback unknown. Physical deployment blocked pending capacity and protocol verification.</p>
        <h3>Attendance Recovery Diagnostics</h3>
        <p>Device zone {d.zone} · Clock drift and last physical contact unknown.</p>
        <p>Last synthetic receipt {d.lastSyntheticReceipt?new Date(d.lastSyntheticReceipt).toLocaleString(undefined,{timeZone:d.zone}):'unavailable'} · Storage rollover unverified</p>
      </details>)}
    <Button disabled={page===1} onClick={()=>setPage(page-1)}>Previous devices</Button>
    <Button disabled={!readiness.data?.more} onClick={()=>setPage(page+1)}>Next devices</Button>
  </Card>
  {owner && <Card>
    <h2>Universal Enrollment Center</h2>
    <p>Use Device management to map a user ID first. Each device requires independent enrollment. No PIN, card number or biometric data is collected.</p>
    <label>Find member for device access<input type="search" value={search} onChange={e=>{find(e.target.value);select('')}}/></label>
    <label>Member access configuration<select value={member} onChange={e=>select(e.target.value)}>
      <option value="">Choose a member</option>
      {members.data?.items.map(m=><option value={m.id} key={m.id}>{m.number} · {m.name}</option>)}
    </select></label>
    {member && <Assignments key={member} session={session} branch={branch} member={member}/>}
  </Card>}
  </section>
}

function Assignments({session,branch,member}:Omit<Props,'owner'> & {member:string}) {
  const client=useQueryClient()
  const [page,setPage]=useState(1)
  const [message,notify]=useState('')
  const [busy,setBusy]=useState(false)
  const params=new URLSearchParams({branch,member})
  const key=['device-settings',branch,member]
  const maps=useQuery({queryKey:[...key,'maps',page],retry:false,queryFn:({signal})=>
    session.organization<{rows:Mapping[];more:boolean}>(root+'?'+params+'&page='+page,undefined,signal)})
  const visits=useQuery({queryKey:[...key,'visits'],retry:false,queryFn:({signal})=>
    session.organization<{version:number;limits:Limits}>('gym/access/visits?'+params,undefined,signal)})
  async function save(path:string,data:object) {
    if(busy)return
    setBusy(true)
    try {
      await session.organization(path,{...data,branch,operation:crypto.randomUUID()})
      await client.invalidateQueries({queryKey:key})
      notify('Revision saved. Physical deployment unavailable.')
    } catch {notify('Request failed. Check the current revision and installation authorization.')}
    finally {setBusy(false)}
  }
  function limits(e:FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const values=Object.fromEntries(new FormData(e.currentTarget))
    void save('gym/access/visits',{member,expected:visits.data?.version,
      limits:Object.fromEntries(Object.entries(values).map(([k,v])=>[k,v===''?null:Number(v)]))})
  }
  return <>
    {message && <p role="status">{message}</p>}
    {maps.isError && <p>Mappings unavailable</p>}
    {maps.data?.rows.length===0 && <p>No mapped devices for this member.</p>}
    {maps.data?.rows.map(m=>{
      const change=(action:string,methods=m.methods,card=m.card)=>save(root,{action,methods,card,mapping:m.mapping,expected:m.revision})
      return <details key={m.mapping}>
        <summary>{m.name} · {m.model} · {words(m.status)}</summary>
        <p>Device user {m.code} · Revision {m.revision} · Synthetic only</p>
        {m.methods>0 && <p>{factors.filter((_,i)=>m.methods & (1<<i)).join(' + ')}</p>}
        {['NotEnrolled','Failed','Unsupported'].includes(m.status) && <form onSubmit={e=>{
          e.preventDefault()
          const methods=new FormData(e.currentTarget).getAll('factor').reduce<number>((n,f)=>n|Number(f),0)
          if(!methods){notify('Choose a method.');return}
          void change('request',methods,methods&4?crypto.randomUUID():undefined)
        }}><fieldset disabled={busy||!m.enabled}><legend>Choose synthetic factors</legend>
          {factors.map((name,i)=><label key={name}><input type="checkbox" name="factor" value={1<<i} disabled={!(m.syntheticMethods & (1<<i))}/>{name}</label>)}
          <Button type="submit">Request synthetic enrollment</Button>
        </fieldset></form>}
        {m.status==='PendingEnrollment' && <Button disabled={busy||!m.enabled} onClick={()=>change('simulate')}>Run synthetic enrollment</Button>}
        {m.status==='SyntheticEnrollment' && m.card && <Button disabled={busy||!m.enabled} onClick={()=>change('replace',m.methods,crypto.randomUUID())}>Replace synthetic card</Button>}
        {['PendingEnrollment','SyntheticEnrollment'].includes(m.status) && <Button disabled={busy} onClick={()=>change('revoke')}>Request revocation</Button>}
        {m.status==='RevocationPending' && <p>Pending revocation · No verified device acknowledgement</p>}
      </details>
    })}
    <Button disabled={page===1} onClick={()=>setPage(page-1)}>Previous mappings</Button>
    <Button disabled={!maps.data?.more} onClick={()=>setPage(page+1)}>Next mappings</Button>
    {visits.isError && <p>Visit settings unavailable</p>}
    {visits.data && <form key={visits.data.version} onSubmit={limits}><fieldset className="org-fields" disabled={busy}>
      <legend>Branch visit limits · Leave limits blank for unlimited visits</legend>
      {(['daily','weekly','monthly'] as const).map(k=><label key={k}>Maximum {k} visits<input type="number" min="1" name={k} defaultValue={visits.data.limits[k]??''}/></label>)}
      <label>Re-entry grace (minutes)<input required name="reentryMinutes" type="number" min="0" max="1440" defaultValue={visits.data.limits.reentryMinutes}/></label>
      <label>Minimum interval (minutes)<input required name="minimumMinutes" type="number" min="0" max="10080" defaultValue={visits.data.limits.minimumMinutes}/></label>
      <Button type="submit">Save visit limits</Button>
    </fieldset></form>}
  </>
}
