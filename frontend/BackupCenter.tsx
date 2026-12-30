import {useState,type FormEvent} from 'react'
import {useQuery} from '@tanstack/react-query'
import {Archive, ShieldCheck} from 'lucide-react'
import type {Session} from './client'
import {Card,Button} from './ui'
import './backup.css'

type Policy={enabled:boolean;zone:string;hours:number;minute:number;weekday:number;destination:number;
  retryMinutes:number;retries:number;daily:number;weekly:number;monthly:number;minimum:number;
  localRpoHours:number;offsiteRpoHours:number;rtoHours:number;maxUsagePercent:number}
type Job={id:string;stage:string;at:string;bytes:number;durationMs:number;purpose:string;code?:string}
type Report={configured:false;reason:string}|{configured:true;policy:Policy;last?:string;verified?:string;
  next?:string;overdue:boolean;history:Job[];bytes:number;alerts:{at:string;code:string}[]}
type Plan={verified:boolean;records:number;requiredBytes:number;blockers:string[]}
const date=(s?:string)=>s?new Date(s).toLocaleString():'No report'
const size=(n:number)=>new Intl.NumberFormat(undefined,{maximumFractionDigits:2}).format(n/1048576)+' MiB'
const readable=(s:string)=>s.replaceAll('_',' ')
const fields=[
  ['daily','Daily copies',0,366],['weekly','Weekly copies',0,260],['monthly','Monthly copies',0,120],
  ['minimum','Minimum verified copies',1,100],['maxUsagePercent','Drive usage ceiling (%)',1,99],
  ['retryMinutes','Retry interval (minutes)',1,1440],['retries','Retry attempts',0,10],
  ['localRpoHours','Local RPO (hours)',1,8760],['offsiteRpoHours','Off-site RPO (hours)',1,8760],
  ['rtoHours','Recovery time target (hours)',1,8760],
] as const

export function BackupCenter({session,branch,permissions}:{session:Session;branch:string;permissions:string[]}) {
  const [busy,setBusy]=useState(false)
  const [message,notify]=useState('')
  const [selected,choose]=useState('')
  const [plan,show]=useState<Plan>()
  const report=useQuery({queryKey:['backup',branch],retry:false,refetchInterval:30000,
    enabled:!!branch && !session.local && permissions.includes('backup.view'),
    queryFn:({signal})=>session.organization<Report>('gym/backup?branch='+branch,undefined,signal)})
  const data=report.data
  if(!branch || session.local)return <Card>Choose an authorized cloud branch to manage recovery exports.</Card>
  if(!data)return <Card>{report.isError?'Backup status unavailable':'Checking backup configuration...'}</Card>
  const policy=data.configured?data.policy:undefined
  async function submit(action:string,extra:object={}) {
    if(busy)return
    setBusy(true);notify('');show(undefined)
    try {
      const result=await session.organization<Plan>('gym/backup',{branch,action,operation:crypto.randomUUID(),...extra})
      if(action==='plan' && result.verified)show(result)
      notify(action==='create'?'Export queued. Check history for completion.':action==='configure'?'Policy saved.':
        result.verified?'Integrity verified. Restore testing remains separate.':'Integrity verification failed. Keep other recovery points.')
      await report.refetch()
    } catch {notify('Request unconfirmed. Review history and check operator configuration before retrying.')}
    finally {setBusy(false)}
  }
  function save(e:FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const form=new FormData(e.currentTarget)
    const [h,m]=String(form.get('time')).split(':').map(Number)
    const numeric=Object.fromEntries([...fields.map(([k])=>k),'hours','weekday'].map(k=>[k,Number(form.get(k))]))
    void submit('configure',{policy:{...policy,...numeric,enabled:form.has('enabled'),zone:form.get('zone'),minute:h*60+m}})
  }
  return <div className="org recovery">
    <Card>
      <div className="eyebrow"><Archive size={16} aria-hidden/> Data protection</div>
      <h2>Backup and Recovery Center</h2>
      <p>Encrypted branch exports cover selected application records. A separate platform recovery plan is required.</p>
      <strong>{!data.configured?readable(data.reason):data.overdue?'Recovery point missing or overdue':'Within the configured creation target'}</strong>
      {data.configured && <div className="recovery-grid">
        <div>Last export<strong>{date(data.last)}</strong></div>
        <div>Integrity checked<strong>{date(data.verified)}</strong></div>
        <div>Next run<strong>{data.policy.enabled?date(data.next):'Disabled'}</strong></div>
        <div>Catalogued storage<strong>{size(data.bytes)}</strong></div>
        <div>Last restore test<strong>No qualified result</strong></div>
      </div>}
      <div className="row">
        <Button className="primary" disabled={busy||!data.configured||!permissions.includes('backup.create')} onClick={()=>submit('create')}>Create encrypted export</Button>
        <Button onClick={()=>report.refetch()}>Refresh status</Button>
      </div>
      <p role="status">{message}</p>
    </Card>
    <Card><h3><ShieldCheck size={18} aria-hidden/> Recovery readiness</h3>
      <p>Keep a separate recovery key with an authorized custodian. Never paste keys here. Losing both keys can make recovery impossible.</p>
      <p>Off-site storage is unconfigured. A powered-off host cannot run a local backup.</p>
      {!policy?<p>An operator must bind storage and a wrapped key before scheduling.</p>:
        <details><summary>Schedule, destination and retention</summary>
          <form onSubmit={save} key={JSON.stringify(policy)}><fieldset className="org-fields" disabled={busy||!permissions.includes('backup.configure')}>
            <legend>Planning targets are not guarantees</legend>
            <label>Approved destination<select disabled value={policy.destination}><option value={0}>Service host storage</option><option value={1}>Removable drive</option></select></label>
            <label><input name="enabled" type="checkbox" defaultChecked={policy.enabled}/>Enable automatic exports</label>
            <label>Frequency<select name="hours" defaultValue={policy.hours}>
              <option value={1}>Hourly</option><option value={6}>Every six hours</option><option value={24}>Daily</option><option value={168}>Weekly</option>
            </select></label>
            <label>Preferred time<input type="time" name="time" required defaultValue={String(Math.floor(policy.minute/60)).padStart(2,'0')+':'+String(policy.minute%60).padStart(2,'0')}/></label>
            <label>Weekly day<select name="weekday" defaultValue={policy.weekday}>{['Sun','Mon','Tue','Wed','Thu','Fri','Sat'].map((d,i)=><option value={i} key={d}>{d}</option>)}</select></label>
            <label>Time zone<input name="zone" defaultValue={policy.zone} required maxLength={100}/></label>
            {fields.map(([key,title,min,max])=><label key={key}>{title}<input type="number" name={key} min={min} max={max} required defaultValue={policy[key]}/></label>)}
            <Button type="submit">Save backup policy</Button>
          </fieldset></form>
          <p>Destination changes and automatic pruning require separate operator configuration.</p>
        </details>}
    </Card>
    {data.configured && <><Card><h3>Backup history</h3>
      {!data.history.length && <p>No export jobs recorded.</p>}
      {data.history.map(j=><article key={j.id}>
        <strong>{j.purpose} · {j.stage}</strong>
        <p>{date(j.at)} · {size(j.bytes)} · {j.durationMs.toLocaleString()} ms · {readable(j.code??'')}</p>
        {j.stage==='Completed' && <Button disabled={busy||!permissions.includes('backup.create')} onClick={()=>submit('verify',{id:j.id})}>Verify integrity</Button>}
      </article>)}
      <details><summary>Recent diagnostics</summary>{data.alerts.map((a,i)=><p key={i}>{date(a.at)} · {readable(a.code)}</p>)}</details>
    </Card>
    {permissions.includes('restore.approve') && <Card>
      <h3>Restore planning</h3>
      <label>1. Select a recovery point<select value={selected} onChange={e=>{choose(e.target.value);show(undefined)}} disabled={busy}>
        <option value="">Choose a completed export</option>
        {data.history.filter(j=>j.stage==='Completed').map(j=><option key={j.id} value={j.id}>{date(j.at)} · {j.id.slice(0,8)}</option>)}
      </select></label>
      <Button disabled={busy||!selected} onClick={()=>submit('plan',{id:selected})}>2. Check ownership, key and compatibility</Button>
      {plan && <div role="status"><h4>3. Review staging requirements</h4>
        <p>Records inspected {plan.records.toLocaleString()} ? No data imported</p>
        <p>Estimated free space {size(plan.requiredBytes)}</p>
        <ul>{plan.blockers.map(b=><li key={b}>{readable(b)}</li>)}</ul>
        <p>No branch importer is qualified. An authorized operator must arrange isolated recovery and reconciliation. Live cutover is disabled.</p>
      </div>}
    </Card>}</>}
  </div>
}

export function BackupMonitoring({session,tenant,back}:{session:Session;tenant:string;back:()=>void}) {
  const report=useQuery({queryKey:['backup-monitor',tenant],retry:false,queryFn:({signal})=>
    session.organization<{branches:number;reported:number;overdue:number;failed:number;last?:string}>('tenants/'+tenant+'/backup',undefined,signal)})
  const data=report.data
  return <div className="org"><Button onClick={back}>Choose another gym</Button><Card>
    <h2>Backup monitoring</h2>
    {!data?<p>{report.isError?'Monitoring unavailable':'Loading backup reports...'}</p>:<>
      <div className="org-stats">
        <div>Branch reports<strong>{data.reported} / {data.branches}</strong></div>
        <div>Overdue or missing<strong>{data.overdue}</strong></div>
        <div>Failed jobs<strong>{data.failed}</strong></div>
      </div>
      <p>Most recent branch export · {date(data.last)}</p>
      <p>Local installation telemetry, restore testing and off-site protection remain unverified.</p>
    </>}
  </Card></div>
}
