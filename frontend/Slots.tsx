import {useState, type FormEvent} from 'react'
import {Button} from './ui'

export type Slot = {id:string;name:string;description:string;start:number;end:number;days:number[];
  from:string;until:string|null;active:boolean;fullDay:boolean;holidays:string[];grace:number}
const week=['Sun','Mon','Tue','Wed','Thu','Fri','Sat']
const minutes=(value:string)=>Number(value.slice(0,2))*60+Number(value.slice(3))
const clock=(n:number)=>String(Math.floor(n/60)).padStart(2,'0')+':'+String(n%60).padStart(2,'0')

export default function Slots({slots,save,busy}:{slots:Slot[];save:(slots:Slot[])=>void;busy:boolean}) {
  const [full,setFull]=useState(false)
  const [message,setMessage]=useState('')
  const [page,setPage]=useState(0)
  function create(e:FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const data=new FormData(e.currentTarget)
    const values=Object.fromEntries(data)
    const days=data.getAll('day').map(Number)
    const start=full?0:minutes(String(values.start))
    const end=full?1440:minutes(String(values.end))
    if(!days.length || start===end || (values.until && values.until<values.from)) {
      setMessage('Choose weekdays, distinct times or full-day access, and a valid date range.')
      return
    }
    setMessage('')
    save([...slots,{id:crypto.randomUUID(),name:String(values.name).trim(),description:String(values.description),
      days,start,end,from:String(values.from),until:values.until?String(values.until):null,active:true,
      fullDay:full,grace:full?0:Number(values.grace),holidays:String(values.holidays).split(',').map(s=>s.trim()).filter(Boolean)}])
  }
  return <details>
    <summary>Time Slot Management</summary>
    <p>Branch local time · Start included, end excluded. End before start crosses midnight. Holiday dates block access.</p>
    {slots.slice(page*10,page*10+10).map(s=><article key={s.id}>
      <h4>{s.name} · {s.fullDay?'24 hours':clock(s.start)+' – '+clock(s.end)+(s.start>s.end?' overnight':'')}</h4>
      <p>{s.description} · {s.from} – {s.until??'No end date'} · Closing grace {s.grace} min</p>
      <div className="slot-week">{week.map((d,i)=><span key={d} data-active={s.days.includes(i)}>{d} {s.days.includes(i)?'✓':'–'}</span>)}</div>
      <p>Holidays {s.holidays.join(', ')||'None'}</p>
      <Button disabled={busy} onClick={()=>save(slots.map(x=>x.id===s.id?{...x,active:!x.active}:x))}>{s.active?'Deactivate':'Activate'} {s.name}</Button>
    </article>)}
    {slots.length>10 && <><Button disabled={!page} onClick={()=>setPage(page-1)}>Previous slots</Button>
      <Button disabled={(page+1)*10>=slots.length} onClick={()=>setPage(page+1)}>Next slots</Button></>}
    <form onSubmit={create}><fieldset className="org-fields" disabled={busy}>
      <legend>New reusable slot for this controller</legend>
      <label>Slot name<input required name="name" maxLength={80}/></label>
      <label>Description<input name="description" maxLength={160}/></label>
      <label><input type="checkbox" checked={full} onChange={e=>setFull(e.target.checked)}/>24-hour access</label>
      {!full && <><label>Slot starts<input type="time" name="start" required/></label>
        <label>Slot ends<input type="time" name="end" required/></label>
        <label>Closing grace in minutes<input type="number" min="0" max="120" defaultValue="0" name="grace"/></label></>}
      {week.map((d,i)=><label key={d}><input type="checkbox" name="day" value={i}/>{d}</label>)}
      <label>Valid from<input type="date" required name="from"/></label>
      <label>Valid through<input type="date" name="until"/></label>
      <label>Excluded holidays<input name="holidays" placeholder="YYYY-MM-DD, YYYY-MM-DD"/></label>
      <Button type="submit">Save time slot</Button>
    </fieldset></form>
    {message && <p role="alert">{message}</p>}
  </details>
}
