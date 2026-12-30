import { useState } from 'react'
import catalog from './Catalog.json'

const models = catalog.filter(p => p.vendor === 'Dahua')
const category = (model: string) => model.startsWith('ASC') ? 'Controller' :
  model.startsWith('ASI') ? 'Access terminal' : 'Attendance terminal'

function Availability() {
  return <>
    <p>HTTP/CGI documentation pending · NetSDK is unavailable · Physical verification pending</p>
    <p>Production adapter disabled. Synthetic verification available for attendance, face access and controller fixtures only.</p>
  </>
}

export function DahuaCenter() {
  const [model, select] = useState(models[0].model)
  const item = models.find(p => p.model === model)!
  return <details>
    <summary>Dahua Device Center</summary>
    <label>Dahua candidate<select value={model} onChange={e => select(e.target.value)}>
      {models.map(p => <option key={p.model}>{p.model}</option>)}
    </select></label>
    <div aria-live="polite">
      <h3>{category(model)} · {item.family} · Catalog candidate</h3>
      {item.source ? <a href={item.source} target="_blank" rel="noopener noreferrer">
        Manufacturer evidence available · {item.evidenceModel}
      </a> : <p>Exact model evidence pending</p>}
      <p>{item.hardwareEvidence}</p>
      <p>{item.relatedVariantEvidence} {item.evidenceLimitations}</p>
      {model.startsWith('ASC') && <p>Use Access Control Center for door and reader mappings, schedules, eligibility previews and synthetic event history. Fixture limits are four doors and eight readers.</p>}
    </div>
    <Availability />
    <p>Contact, device time and physical health unavailable. Review reported scans in branch diagnostics.</p>
  </details>
}

type Row = {vendor:string;model:string;count:number;controllers:number;doors:number}
export function DahuaMonitoring({rows}:{rows?:Row[]}) {
  const devices = rows?.filter(r => r.vendor === 'Dahua')
  return <section aria-label="Dahua monitoring">
    <h4>Dahua monitoring</h4>
    {devices ? <>
      <p>{devices.reduce((n,r)=>n+r.count,0)} registrations · {devices.reduce((n,r)=>n+r.controllers,0)} controllers · {devices.reduce((n,r)=>n+r.doors,0)} logical doors</p>
      {models.map(p => {
        const count = devices.filter(r=>r.model===p.model).reduce((n,r)=>n+r.count,0)
        return count > 0 && <p key={p.model}>{category(p.model)} · {p.model} × {count} · {p.source ? 'Manufacturer evidence available' : 'Exact model evidence pending'}</p>
      })}
    </> : <p>Dahua inventory unavailable</p>}
    <Availability />
    <p>Qualification requires official protocol contracts, licensed SDK testing and physical safety checks. No live health or deployment report.</p>
  </section>
}
