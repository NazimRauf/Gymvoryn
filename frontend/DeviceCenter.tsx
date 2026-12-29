import { useState } from 'react'
import { motion, useReducedMotion } from 'motion/react'
import { Card } from './ui'
import profiles from './Catalog.json'

export default function DeviceCenter() {
  const [vendor, setVendor] = useState('')
  const [family, setFamily] = useState('')
  const [query, setQuery] = useState('')
  const [model, setModel] = useState('F18')
  const terminals = profiles.filter(p => p.vendor === 'ZKTeco' &&
    ['K','F','SpeedFace','SenseFace','MB','uFace'].includes(p.family))
  const selected = terminals.find(p => p.model === model)
  const reduce = useReducedMotion()
  const candidates = profiles.filter(p => !vendor || vendor === p.vendor)
  const results = candidates.filter(p => (!family || family === p.family) &&
    p.model.toLowerCase().includes(query.trim().toLowerCase()))
  return <motion.section initial={reduce ? false : { opacity: 0 }} animate={{ opacity: 1 }}>
    <Card>
      <details>
        <summary>ZKTeco Pull configuration</summary>
        <p role="status">SDK unavailable · No physical session</p>
        <div className="org-fields">
          <label>Terminal candidate<select value={model} onChange={e => setModel(e.target.value)}>
            {terminals.map(p => <option key={p.model}>{p.model}</option>)}
          </select></label>
          <label>Protocol<select disabled><option>Standalone</option></select></label>
        </div>
        <p>{selected?.sdk ?? 'SDK documentation pending'} · Firmware unverified</p>
        {selected?.source && <a href={selected.source} target="_blank" rel="noopener noreferrer">View terminal evidence</a>}
        <p>Save the private address, approved port, firmware and branch time zone in Device management. Credentials and automatic polling are unavailable.</p>
        <h3>Communication diagnostics</h3>
        <p>Last contact, clock drift and last download unavailable</p>
        <button type="button" disabled>Test connection</button>
        <button type="button" disabled>Retrieve attendance</button>
      </details>
    </Card>
    <Card>
      <div className="eyebrow">Universal Device Center</div>
      <h2>Model catalog</h2>
      <p>Planning only. Physical connections and enrollment are unavailable. Documentation applies only to listed variants.</p>
      <div className="org-fields">
        <label>Manufacturer<select value={vendor} onChange={e => { setVendor(e.target.value); setFamily('') }}>
          <option value="">All manufacturers</option>
          {[...new Set(profiles.map(p => p.vendor))].map(v => <option key={v}>{v}</option>)}
        </select></label>
        <label>Device family<select value={family} onChange={e => setFamily(e.target.value)}>
          <option value="">All families</option>
          {[...new Set(candidates.map(p => p.family))].map(f => <option key={f}>{f}</option>)}
        </select></label>
        <label>Find model<input type="search" value={query} onChange={e => setQuery(e.target.value)} /></label>
      </div>
      <p role="status">{results.length ? results.length + ' candidates' : 'No matching models'}</p>
      {results.map(p => <details key={p.vendor + p.model}>
        <summary>{p.vendor} · {p.model} — {p.source ? 'Documented features' : 'Unknown compatibility'}</summary>
        <p>{p.family} {p.variant} · {p.features?.join(', ') ?? 'Capabilities unconfirmed'}</p>
        <p>Firmware unknown · No hardware verification</p>
        {p.source && <a href={p.source} target="_blank" rel="noopener noreferrer">Manufacturer documentation</a>}
      </details>)}
    </Card>
  </motion.section>
}
