import { useState, type FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { motion, useReducedMotion } from 'motion/react'
import type { Session } from './client'
import { Button, Card } from './ui'
import Slots, {type Slot} from './Slots'
import catalog from './Catalog.json'

type Door = {number:number; name:string; area:string; entry:number; exit:number|null; attendance:boolean}
type Range = {day:number;start:number;end:number}
type Group = {name:string;description:string;doors:number[];member:string|null;package:string|null;role:string|null;
  from:string;until:string;enabled:boolean;revoked:boolean;windows:Range[];holidays:string[];slotIds?:string[];mode?:string;packageVersion?:number|null}
type Panel = {controller:string;installation:string;name:string;model:string;enabled:boolean;
  plan?:{version:number;doors:Door[];groups:Group[];slots?:Slot[]}}
type Observation = {original:{controller:string;door:number;reader:number;wall:string;signal:number;eventId:string};member?:string;review:string;received:string}
type Directory = {panels:Panel[];events:Observation[];more:boolean}
type Preview = {version:number;result:string;reason:string;membership:string;payment:string;access:string;zone:string;deployment?:{blockers:string[];until:string}}
type Props = {session:Session;branch:string;owner?:boolean;profile?:string}
const days=['Sun','Mon','Tue','Wed','Thu','Fri','Sat']
const signals=['Unknown','Granted','Denied','Entry','Exit','Opened','Closed','Held open','Controller failure','Reader failure','Unknown credential','Unsupported']
const minute = (t:string) => Number(t.slice(0,2))*60+Number(t.slice(3))
const time = (n:number) => String(Math.floor(n/60)).padStart(2,'0')+':'+String(n%60).padStart(2,'0')
const schedule = (g:Group) => g.windows.map(w=>days[w.day]+' '+time(w.start)+'–'+time(w.end)).join(', ')

export default function AccessCenter({session,branch,owner,profile}:Props) {
  const [page,setPage]=useState(1)
  const [selected,select]=useState('')
  const reduced=useReducedMotion()
  const directory=useQuery({
    queryKey:['access',branch,page],
    queryFn:({signal})=>session.organization<Directory>('gym/access?branch='+branch+'&page='+page,undefined,signal),
    enabled:!!branch,retry:false,
  })
  const data=directory.data
  const panel=data?.panels.find(p=>p.controller===selected) ?? data?.panels[0]
  if(!branch) return null
  if(profile) return <details>
    <summary>Desired controller permissions</summary>
    <p>Direct assignments only · Physical deployment unverified</p>
    {data?.panels.map(p=>p.plan?.groups.filter(g=>g.member===profile).map(g=>
      <p key={p.controller+g.name}>{p.name} · {g.name} · {g.revoked?'Revoked':g.enabled?'Desired':'Disabled'} · {g.from} – {g.until} · {schedule(g)} · {p.plan?.doors.filter(d=>g.doors.includes(d.number)).map(d=>d.area).join(', ')}</p>))}
    {data?.events.filter(e=>e.member===profile).map(e=><p key={e.original.controller+e.original.eventId}>Synthetic · {e.original.wall} · {signals[e.original.signal]}</p>)}
    {!data && <p>Permissions unavailable</p>}
  </details>
  return <motion.section className="org" initial={reduced?false:{opacity:0}} animate={{opacity:1}} aria-label="Access Control Center">
    <Card>
      <div className="eyebrow">Logical access · No physical commands</div>
      <h2>Access Control Center</h2>
      {directory.isError ? <p>Controller inventory unavailable</p> : !data ? <p>Loading controllers…</p> : !panel ?
        <p>Register a ZKTeco, Hikvision or Dahua ASC panel in Device management. No controllers in this branch.</p> : <>
        <label>Controller directory<select value={panel.controller} onChange={e=>select(e.target.value)}>
          {data.panels.map(p=><option key={p.controller} value={p.controller}>{p.name} · {p.model}</option>)}
        </select></label>
        <div className="org-stats">
          <div>Logical doors<strong>{panel.plan?.doors.length ?? 0}</strong></div>
          <div>Readers<strong>{panel.plan?.doors.reduce((n,d)=>n+(d.exit?2:1),0) ?? 0}</strong></div>
          <div>Areas<strong>{new Set(panel.plan?.doors.map(d=>d.area)).size}</strong></div>
          <div>Access groups<strong>{panel.plan?.groups.length ?? 0}</strong></div>
        </div>
        <h3>Controller diagnostics</h3>
        <p>{panel.enabled?'Registered':'Disabled'} · Physical connection and door state unknown · No verified SDK</p>
        <p>Desired revision {panel.plan?.version ?? 0} · Permission deployment unsupported</p>
        {catalog.filter(c=>c.model===panel.model).map(c=><p key={c.model}>
          {c.features?.join(' · ')} {c.doors && ' · '+c.doors+' access points'} {c.readers && ' · '+c.readers+' readers'} {c.source && <a href={c.source} target="_blank" rel="noopener noreferrer">Manufacturer evidence</a>}</p>)}
        {panel.model.startsWith('ASC') && <p>Synthetic planning only. Four logical doors and eight readers maximum. A grant does not confirm entry.</p>}
        <Editor key={panel.controller+'-'+panel.plan?.version} panel={panel} branch={branch} session={session} owner={owner}/>
      </>}
      <details>
        <summary>Access event history</summary>
        <p>Branch-wide synthetic observations only · No business attendance</p>
        {data && !data.events.length && <p>No controller events reported</p>}
        {data?.events.map(e=><p key={e.original.controller+e.original.eventId}>{data.panels.find(p=>p.controller===e.original.controller)?.name ?? 'Controller'} · {signals[e.original.signal]} · Door {e.original.door} / reader {e.original.reader} · {e.original.wall} · {e.review}</p>)}
        <Button disabled={page===1} onClick={()=>setPage(page-1)}>Previous events</Button>
        <Button disabled={!data?.more} onClick={()=>setPage(page+1)}>More events</Button>
      </details>
    </Card>
  </motion.section>
}

function Editor({session,branch,owner,panel}:Props & {panel:Panel}) {
  const fixture = catalog.some(p=>p.vendor==='Dahua' && p.model===panel.model)
  const client=useQueryClient()
  const [message,notify]=useState('')
  const [busy,setBusy]=useState(false)
  const [search,setSearch]=useState('')
  const [target,setTarget]=useState('member')
  const [preview,setPreview]=useState<Preview>()
  const [windows,setWindows]=useState<Range[]>([])
  const doors=panel.plan?.doors ?? []
  const groups=panel.plan?.groups ?? []
  const members=useQuery({
    queryKey:['access-members',branch,search],
    queryFn:({signal})=>session.organization<{items:{id:string;name:string;number:string}[]}>('gym/members?'+new URLSearchParams({branch,search}),undefined,signal),
    enabled:!!owner && search.trim().length>=2,retry:false,
  })
  const slots=panel.plan?.slots??[]
  const [useSlots,chooseSlots]=useState(false)
  const packages=useQuery({
    queryKey:['access-packages',branch],enabled:!!owner && target==='package',retry:false,
    queryFn:({signal})=>session.organization<{plans:{plan:{code:string;version:number;name:string}}[]}>(
      'gym/memberships?branch='+branch,undefined,signal),
  })
  async function save(nextDoors:Door[],nextGroups:Group[],nextSlots=slots) {
    if(busy) return
    setBusy(true)
    try {
      await session.organization('gym/access',{branch,operation:crypto.randomUUID(),controller:panel.controller,
        installation:panel.installation,version:(panel.plan?.version ?? 0)+1,doors:nextDoors,groups:nextGroups,slots:nextSlots})
      await client.invalidateQueries({queryKey:['access',branch]})
    } catch {notify('Plan not confirmed. Check capacities, unique readers, member and latest revision.')}
    finally {setBusy(false)}
  }
  function door(e:FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const d=Object.fromEntries(new FormData(e.currentTarget))
    const item={number:Number(d.number),name:String(d.label),area:String(d.area),entry:Number(d.entry),
      exit:d.exit?Number(d.exit):null,attendance:!!d.attendance}
    void save([...doors.filter(x=>x.number!==item.number),item],groups)
  }
  function group(e:FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const form=new FormData(e.currentTarget)
    const d=Object.fromEntries(form)
    const selectedPlan=packages.data?.plans.find(x=>x.plan.code+':'+x.plan.version===d.plan)?.plan
    const item:Group={name:String(d.group),description:String(d.description),doors:form.getAll('doors').map(Number),
      member:target==='member'?String(d.person):null,package:target==='package'?selectedPlan?.code??null:null,
      role:target==='role'?String(d.role):null,from:String(d.from),until:String(d.until),enabled:true,revoked:false,
      holidays:String(d.holidays).split(',').map(x=>x.trim()).filter(Boolean),
      packageVersion:target==='package'?selectedPlan?.version??null:null,
      mode:target==='member'?String(d.mode):'add',
      slotIds:useSlots?form.getAll('slot').map(String):[],
      windows:useSlots?[]:[...windows,{day:Number(d.weekday),start:minute(String(d.start)),end:minute(String(d.end))}]}
    if(useSlots && !item.slotIds?.length && item.mode!=='inherit'){notify('Choose at least one slot.');return}
    if(!item.doors.length || groups.some(g=>g.name.toLowerCase()===item.name.toLowerCase())) {
      notify('Choose a door and an unused group name.');return
    }
    void save(doors,[...groups,item])
  }
  async function evaluate(e:FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const d=Object.fromEntries(new FormData(e.currentTarget))
    const chosen=doors.find(x=>x.number===Number(d.door))
    setBusy(true);setPreview(undefined)
    try {
      setPreview(await session.organization<Preview>('gym/access/preview',{branch,controller:panel.controller,
        door:chosen?.number,area:chosen?.area,member:d.person,at:d.at}))
    } catch {notify('Preview unavailable. Verify the member, local time and branch.')}
    finally {setBusy(false)}
  }
  const person=<label>Existing member<select name="person" required defaultValue="">
    <option value="">Choose a member</option>
    {members.data?.items.map(m=><option key={m.id} value={m.id}>{m.number} · {m.name}</option>)}
  </select></label>
  const edit=owner && panel.enabled
  return <>
    <h3>Doors, readers and access areas</h3>
    {doors.map(d=><p key={d.number}>Door {d.number} · {d.name} · {d.area} · Entry {d.entry} · Exit {d.exit ?? 'Unassigned'} {d.attendance?'· Attendance candidate':''}</p>)}
    {edit && <details><summary>Configure logical door</summary>
      <form onSubmit={door}><fieldset disabled={busy} className="org-fields">
        <legend>Existing numbers replace their logical mapping</legend>
        <label>Door number<input name="number" type="number" min="1" max={fixture?4:32} required/></label>
        <label>Door label<input name="label" maxLength={80} required/></label>
        <label>Access area<input name="area" maxLength={80} required/></label>
        <label>Entry reader<input name="entry" type="number" min="1" max={fixture?8:64} required/></label>
        <label>Exit reader<input name="exit" type="number" min="1" max={fixture?8:64}/></label>
        <label><input type="checkbox" name="attendance"/>Classify mapped entry for attendance review</label>
        <Button type="submit">Save logical door</Button>
      </fieldset></form>
    </details>}
    {edit && doors.length>0 && <Slots slots={slots} busy={busy} save={next=>save(doors,groups,next)}/>}
    <h3>Access groups and schedules</h3>
    {groups.map(g=><div key={g.name}>
      <p>{g.name} · {g.package ?? g.role ?? 'Individual member'} · Doors {g.doors.join(', ')} · {g.from} – {g.until} · {g.revoked?'Revoked':g.enabled?'Desired':'Disabled'}</p>
      <p>{g.packageVersion && 'Package version '+g.packageVersion} {g.mode} {slots.filter(s=>g.slotIds?.includes(s.id)).map(s=>s.name).join(', ')}</p>
      <p>{schedule(g)} · Exceptions {g.holidays.join(', ')||'None'}</p>
      {edit && !g.revoked && <><Button disabled={busy} onClick={()=>save(doors,groups.map(x=>x===g?{...x,enabled:!x.enabled}:x))}>{g.enabled?'Disable':'Enable'} {g.name}</Button>
      <Button disabled={busy} onClick={()=>save(doors,groups.map(x=>x===g?{...x,revoked:true}:x))}>Revoke {g.name}</Button></>}
    </div>)}
    {edit && doors.length>0 && <>
      <label>Find access member<input type="search" value={search} placeholder="At least two characters" onChange={e=>{setSearch(e.target.value);setPreview(undefined)}}/></label>
      <details><summary>Assign access group</summary>
        <form onSubmit={group}><fieldset className="org-fields" disabled={busy}>
          <legend>Desired permission only</legend>
          <label>Group name<input name="group" maxLength={80} required/></label>
          <label>Description<input name="description" maxLength={160}/></label>
          <label>Assignment<select value={target} onChange={e=>setTarget(e.target.value)}>
            <option value="member">Member</option><option value="package">Membership package</option><option value="role">Staff role plan</option>
          </select></label>
          {target==='member'?person:target==='package'?<label>Package access settings<select name="plan" defaultValue="" required>
            <option value="">Choose package and version</option>
            {packages.data?.plans.map(({plan})=><option key={plan.code+':'+plan.version} value={plan.code+':'+plan.version}>{plan.name} ({plan.code}) v{plan.version}</option>)}
          </select></label>:
            <label>Role<select name="role"><option>Trainer</option><option>Receptionist</option><option>Manager</option></select></label>}
          {target==='package' && packages.isError && <p>Package versions unavailable</p>}
          {target==='member' && <label>Member schedule<select name="mode" defaultValue="add">
            <option value="inherit">Inherit package</option><option value="replace">Replace package</option>
            <option value="add">Add to package</option><option value="restrict">Restrict package</option>
          </select></label>}
          {doors.map(d=><label key={d.number}><input name="doors" value={d.number} type="checkbox"/>{d.name} · {d.area}</label>)}
          <label>Effective date<input name="from" type="date" required/></label>
          <label>Expiry date<input name="until" type="date" required/></label>
          <label>Holiday exclusions<input name="holidays" placeholder="YYYY-MM-DD, YYYY-MM-DD"/></label>
          {slots.length>0 && <label><input type="checkbox" checked={useSlots} onChange={e=>chooseSlots(e.target.checked)}/>Use reusable time slots</label>}
          {useSlots?slots.map(s=><label key={s.id}><input type="checkbox" name="slot" value={s.id}/>{s.name} {s.active?'':'(inactive)'}</label>):<>
          <label>Weekday<select name="weekday">{days.map((d,i)=><option key={d} value={i}>{d}</option>)}</select></label>
          <label>Starts at<input type="time" name="start" defaultValue="06:00" required/></label>
          <label>Ends at<input type="time" name="end" defaultValue="22:00" required/></label>
          <Button type="button" onClick={e=>{
            const form=e.currentTarget.closest('form')
            if(!form || windows.length>=63)return
            const d=Object.fromEntries(new FormData(form))
            if(d.start && d.end && d.start!==d.end)setWindows([...windows,{day:Number(d.weekday),start:minute(String(d.start)),end:minute(String(d.end))}])
          }}>Keep interval and add another</Button>
          {windows.map((w,i)=><Button key={i} type="button" onClick={()=>setWindows(windows.filter((_,j)=>i!==j))}>Remove {days[w.day]} {time(w.start)}–{time(w.end)}</Button>)}
          </>}
          <Button type="submit">Save desired group</Button>
        </fieldset></form>
      </details>
      <details><summary>Access eligibility preview</summary>
        <form onSubmit={evaluate} onChange={()=>setPreview(undefined)}><fieldset className="org-fields" disabled={busy}>
          <legend>Branch local time · No entry or visit recorded</legend>
          {person}
          <label>Requested door and area<select name="door">{doors.map(d=><option value={d.number} key={d.number}>{d.name} · {d.area}</option>)}</select></label>
          <label>Evaluation time<input name="at" type="datetime-local" required/></label>
          <Button type="submit">Evaluate access</Button>
        </fieldset></form>
        {preview && <div role="status"><h3>{preview.result} · {preview.reason}</h3>
          <p>Membership {preview.membership} · Payment {preview.payment} · Branch authorized</p>
          <p>Group and schedule {preview.access} · Revision {preview.version} · {preview.zone}</p>
          {preview.deployment && <p>Physical deployment blocked. {preview.deployment.blockers.map(b=>b.replaceAll('_',' ')).join(', ')}</p>}</div>}
      </details>
    </>}
    <p role="status">{message}</p>
  </>
}
