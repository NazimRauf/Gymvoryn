import { useEffect, useRef, useState, type FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import AccessCenter from './AccessCenter'
import { motion } from 'motion/react'
import { ApiError, type Session } from './client'
import { Button, Card, Status, Dialog, Skeleton } from './ui'
import { useDebouncedValue } from './useDebouncedValue'

import Finance from './Finance'
import Activity from './Activity'
import Memberships from './Memberships'
const root = 'gym/members'
type Branch = { id: string; name: string }
type Contact = { phone: string; email?: string; emergencyName?: string; emergencyPhone?: string }
type Profile = {
  name: string
  preferred?: string
  birth?: string
  gender?: string
  occupation?: string
  referral?: string
  notes?: string
  adultConfirmed: boolean
  contact: Contact
  address?: { street?: string; city?: string; country?: string }
  guardian?: { name: string; phone: string; signed: string; reference: string }
}
type Member = {
  id: string
  number: string
  name: string
  profile?: Profile
  registered: string
  branch: string
  version: number
  status: number
}
type Detail = {
  member: Member
  history: {
    actor: string
    at: string
    action: string
    previous?: number
    status: number
    reason?: string
    version: number
  }[]
  files: { id: string; category: string; created: string }[]
  gym: string
}
type Count = { branch: string; total: number; active: number; inactive: number; recent: number }
const states = ['All statuses', 'Pending', 'Active', 'Inactive', 'Suspended', 'Archived']
const saveFile = (data: Blob, name: string) => {
  const link = document.createElement('a')
  link.href = URL.createObjectURL(data)
  link.download = name
  link.click()
  setTimeout(() => URL.revokeObjectURL(link.href), 1000)
}
export function MemberStats({ session, branches }: { session: Session; branches: Branch[] }) {
  const q = useQuery({
    queryKey: ['members', 'summary'],
    queryFn: ({ signal }) =>
      session.organization<{ counts: Count[]; recent: Member[] }>(root + '/summary', undefined, signal),
    retry: false,
  })
  if (!q.data) return q.isError ? <p>Member statistics unavailable</p> : <Skeleton />
  const { counts, recent } = q.data
  return (
    <section className="org">
      <Card>
        <div className="eyebrow">Member dashboard</div>
        <h2>Member accounts</h2>
        <div className="org-stats">
          {(['total', 'active', 'inactive', 'recent'] as const).map((k, i) => (
            <div key={k}>
              {['Registered', 'Active accounts', 'Inactive accounts', 'New · 30 days'][i]}
              <strong>{counts.reduce((sum, x) => sum + x[k], 0)}</strong>
            </div>
          ))}
        </div>
        <p>Account activity only. Paid membership and attendance statistics are unavailable.</p>
        <div className="row">
          {branches.map((b) => (
            <Status key={b.id}>
              {b.name} · {counts.find((x) => x.branch === b.id)?.total ?? 0}
            </Status>
          ))}
        </div>
        <h3>Recent registrations</h3>
        {recent.map((m) => (
          <a href="#/members" key={m.id}>
            {m.name} · {m.registered}
          </a>
        ))}
      </Card>
    </section>
  )
}
function rawPhoto(value: string) {
  const canvas = document.createElement('canvas')
  canvas.width = canvas.height = 256
  const ctx = canvas.getContext('2d')!
  const img = ctx.createImageData(256, 256),
    raw = atob(value)
  if (raw.length !== 256 * 256 * 3) throw Error()
  for (let i = 0; i < raw.length / 3; i++) {
    for (let k = 0; k < 3; k++) img.data[4 * i + k] = raw.charCodeAt(3 * i + k)
    img.data[4 * i + 3] = 255
  }
  ctx.putImageData(img, 0, 0)
  return canvas.toDataURL()
}
function Camera({ onPhoto }: { onPhoto: (data: string) => void }) {
  const ref = useRef<HTMLVideoElement>(null)
  const [active, start] = useState(false)
  const [failed, fail] = useState(false)
  useEffect(() => {
    if (!active) return
    let closed = false,
      stream: MediaStream | undefined
    const stop = () => stream?.getTracks().forEach((track) => track.stop())
    navigator.mediaDevices
      .getUserMedia({ video: true, audio: false })
      .then((result) => {
        stream = result
        if (closed || !ref.current) {
          stop()
          return
        }
        ref.current.srcObject = result
      })
      .catch(() => {
        if (!closed) {
          start(false)
          fail(true)
        }
      })
    return () => {
      closed = true
      stop()
    }
  }, [active])
  if (!navigator.mediaDevices?.getUserMedia) return null
  return active ? (
    <div>
      <video ref={ref} autoPlay playsInline muted width="220" aria-label="Camera preview" />
      <Button
        type="button"
        onClick={() => {
          const v = ref.current
          if (!v?.videoWidth) return
          const c = document.createElement('canvas')
          c.width = c.height = 256
          const size = Math.min(v.videoWidth, v.videoHeight)
          c.getContext('2d')!.drawImage(
            v,
            (v.videoWidth - size) / 2,
            (v.videoHeight - size) / 2,
            size,
            size,
            0,
            0,
            256,
            256,
          )
          start(false)
          c.toBlob(async (blob) => {
            if (blob) onPhoto(await pixels(new File([blob], 'capture.png', { type: 'image/png' })))
          })
        }}
      >
        Capture photo
      </Button>
      <Button type="button" onClick={() => start(false)}>
        Stop camera
      </Button>
    </div>
  ) : (
    <>
      <Button
        type="button"
        onClick={() => {
          fail(false)
          start(true)
        }}
      >
        Use camera
      </Button>
      {failed && <p role="alert">Camera unavailable. Choose a file instead.</p>}
    </>
  )
}
async function pixels(file: File) {
  if (!['image/jpeg', 'image/png', 'image/webp'].includes(file.type) || file.size > 4194304) throw Error()
  const image = await createImageBitmap(file)
  const canvas = document.createElement('canvas')
  canvas.width = canvas.height = 256
  const ctx = canvas.getContext('2d')!
  const size = Math.min(image.width, image.height)
  ctx.drawImage(image, (image.width - size) / 2, (image.height - size) / 2, size, size, 0, 0, 256, 256)
  image.close()
  const rgba = ctx.getImageData(0, 0, 256, 256).data
  let raw = ''
  for (let i = 0; i < rgba.length; i += 4) raw += String.fromCharCode(rgba[i], rgba[i + 1], rgba[i + 2])
  return btoa(raw)
}
async function textFile(file: File) {
  if (file.size > 262144 || !file.name.toLowerCase().endsWith('.txt')) throw Error()
  const bytes = new Uint8Array(await file.arrayBuffer())
  let raw = ''
  for (const byte of bytes) raw += String.fromCharCode(byte)
  return btoa(raw)
}
export default function Members({
  session,
  branches,
  permissions,
  selected,
}: {
  session: Session
  branches: Branch[]
  permissions: string[]
  selected: string
}) {
  const cache = useQueryClient()
  const can = (k: string) => permissions.includes('members.' + k)
  const [search, find] = useState(''),
    [branch, choose] = useState(''),
    [date, setDate] = useState(''),
    [status, filter] = useState(''),
    [page, go] = useState(1)
  const settledSearch = useDebouncedValue(search)
  const [id, open] = useState(''),
    [form, edit] = useState(false),
    [grid, cards] = useState(false),
    [message, say] = useState(''),
    [busy, wait] = useState(false)
  const [command, confirm] = useState<{ title: string; data: object }>(),
    [printing, print] = useState(false),
    [preview, photo] = useState('')
  const path = root + '/' + id
  const query =
    '?page=' +
    page +
    '&search=' +
    encodeURIComponent(settledSearch) +
    (branch ? '&branch=' + branch : '') +
    (date ? '&registered=' + date : '') +
    (status ? '&status=' + status : '')
  const list = useQuery({
    queryKey: ['members', 'list', query],
    queryFn: ({ signal }) =>
      session.organization<{ items: Member[]; total: number }>(root + query, undefined, signal),
    enabled: !id && !form,
    retry: false,
  })
  const info = useQuery({
    queryKey: ['members', 'profile', id],
    queryFn: ({ signal }) => session.organization<Detail>(path, undefined, signal),
    enabled: !!id,
    retry: false,
  })
  const detail = info.data,
    m = detail?.member,
    p = m?.profile
  const image = detail?.files.find((x) => x.category === 'photo')
  const portrait = useQuery({
    queryKey: ['members', 'photo', id, image?.id],
    queryFn: async ({ signal }) =>
      rawPhoto(
        (await session.organization<{ content: string }>(path + '/files/' + image?.id, undefined, signal))
          .content,
      ),
    enabled: !!image,
    retry: false,
  })
  const label = (id: string) => branches.find((b) => b.id === id)?.name ?? 'Assigned branch'
  const field = (title: string, name: string, value?: string, type = 'text', required = false) => (
    <label>
      {title}
      <input type={type} name={name} defaultValue={value} required={required} />
    </label>
  )
  const options = branches.map((b) => (
    <option key={b.id} value={b.id}>
      {b.name}
    </option>
  ))
  const back = () => {
    edit(false)
    open('')
    say('')
    photo('')
    print(false)
  }
  async function save() {
    if (!command || busy) return
    wait(true)
    try {
      const row = await session.organization<Member>(root, command.data)
      await cache.invalidateQueries({ queryKey: ['members'] })
      open(row.id)
      edit(false)
      say('Member record saved')
    } catch (e) {
      say(
        e instanceof ApiError && e.status === 409
          ? 'Possible duplicate or newer version. Review existing records before retrying.'
          : 'Change declined. Check the details, branch permissions and account limit.',
      )
    } finally {
      wait(false)
      confirm(undefined)
    }
  }
  function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const fd = new FormData(e.currentTarget)
    const v = (k: string) => String(fd.get(k) ?? '').trim() || null
    confirm({
      title: m ? 'Update profile' : 'Register member',
      data: {
        operation: crypto.randomUUID(),
        id: m?.id ?? crypto.randomUUID(),
        branch: m?.branch ?? v('branch'),
        expected: m?.version ?? 0,
        action: m ? 'edit' : 'create',
        status: m?.status ?? Number(v('status')),
        registered: m?.registered ?? v('registered'),
        reviewed: fd.has('reviewed'),
        profile: {
          name: v('name'),
          preferred: v('preferred'),
          birth: v('birth'),
          gender: v('gender'),
          occupation: v('occupation'),
          referral: v('referral'),
          notes: v('notes'),
          adultConfirmed: fd.has('adult'),
          contact: {
            phone: v('phone'),
            email: v('email'),
            emergencyName: v('emergencyName'),
            emergencyPhone: v('emergencyPhone'),
          },
          address: { street: v('street'), city: v('city'), country: v('country') },
          guardian: v('guardian')
            ? {
                name: v('guardian'),
                phone: v('guardianPhone'),
                signed: v('signed'),
                reference: v('reference'),
              }
            : null,
        },
      },
    })
  }
  async function upload(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const fd = new FormData(e.currentTarget)
    wait(true)
    try {
      const category = String(fd.get('category'))
      const data = category === 'photo' ? preview : await textFile(fd.get('file') as File)
      if (!data) throw Error()
      await session.organization(path + '/files', { id: crypto.randomUUID(), category, data })
      await info.refetch()
      photo('')
      say('Attachment saved')
    } catch {
      say('Attachment declined. Select a supported file and check its size.')
    } finally {
      wait(false)
    }
  }
  const fields = (
    <>
      <div className="org-fields">
        {field('Full name', 'name', p?.name, 'text', true)}
        {field('Preferred name', 'preferred', p?.preferred)}
        {field('Phone', 'phone', p?.contact.phone, 'tel', true)}
        {field('Email', 'email', p?.contact.email, 'email')}
        {!m && (
          <>
            <label>
              Home branch
              <select required name="branch" defaultValue={selected}>
                {options}
              </select>
            </label>
            {field('Registered on', 'registered', new Date().toISOString().slice(0, 10), 'date', true)}
            <label>
              Account status
              <select name="status">
                <option value="2">Active</option>
                <option value="1">Pending</option>
                <option value="3">Inactive</option>
              </select>
            </label>
          </>
        )}
        {field('Birth date', 'birth', p?.birth, 'date')}
        {field('Gender (optional)', 'gender', p?.gender)}
        <label>
          <input type="checkbox" name="adult" defaultChecked={p?.adultConfirmed} /> Adult confirmed if birth
          date omitted
        </label>
      </div>
      <details open={!!p?.guardian}>
        <summary>Guardian consent · required for minors</summary>
        <div className="org-fields">
          {field('Guardian name', 'guardian', p?.guardian?.name)}
          {field('Guardian phone', 'guardianPhone', p?.guardian?.phone)}
          {field('Consent date', 'signed', p?.guardian?.signed, 'date')}
          {field('Consent record reference', 'reference', p?.guardian?.reference)}
        </div>
      </details>
      <details>
        <summary>Address, emergency contact and notes</summary>
        <div className="org-fields">
          {field('Address', 'street', p?.address?.street)}
          {field('City', 'city', p?.address?.city)}
          {field('Country', 'country', p?.address?.country)}
          {field('Emergency name', 'emergencyName', p?.contact.emergencyName)}
          {field('Emergency phone', 'emergencyPhone', p?.contact.emergencyPhone)}
          {field('Occupation', 'occupation', p?.occupation)}
          {field('Referral source', 'referral', p?.referral)}
          {field('Notes', 'notes', p?.notes)}
        </div>
      </details>
      <label>
        <input type="checkbox" name="reviewed" /> I reviewed possible duplicates and confirmed this is a
        distinct record
      </label>
    </>
  )

  return (
    <motion.section className="org commercial" initial={{ opacity: 0 }} animate={{ opacity: 1 }}>
      {message && <p role="status">{message}</p>}
      {(form || id) && (
        <Button onClick={back} disabled={busy}>
          Member directory
        </Button>
      )}
      {form ? (
        <Card>
          <h2>{m ? 'Edit profile' : 'New member'}</h2>
          <form onSubmit={submit}>
            {fields}
            <Button type="submit">Review changes</Button>
          </form>
        </Card>
      ) : id ? (
        detail && m ? (
          <Card>
            <article className={printing ? 'bill printing' : 'bill'}>
              <strong>{detail.gym}</strong>
              {portrait.data && <img alt="Member" src={portrait.data} width={144} />}
              <h2>{m.name}</h2>
              <p style={{ overflowWrap: 'anywhere' }}>{m.number}</p>
            </article>
            <Button onClick={() => print(!printing)}>
              {printing ? 'Close card' : 'Identification card'}
            </Button>
            {printing ? (
              <Button onClick={() => window.print()}>Print card</Button>
            ) : (
              <>
                <p>
                  {label(m.branch)} · {states[m.status]} · Registered {m.registered}
                </p>
                {p && (
                  <>
                    <p>
                      {p.contact.phone} · {p.contact.email}
                    </p>
                    <p>
                      {[
                        p.preferred,
                        p.birth,
                        p.gender,
                        p.address?.street,
                        p.address?.city,
                        p.address?.country,
                        p.occupation,
                        p.notes,
                      ]
                        .filter(Boolean)
                        .join(' · ')}
                    </p>
                    {can('update') && m.status !== 5 && (
                      <>
                        <Button onClick={() => edit(true)}>Edit profile</Button>
                        <form
                          onSubmit={(e) => {
                            e.preventDefault()
                            const fd = new FormData(e.currentTarget)
                            const next = Number(fd.get('next'))
                            confirm({
                              title: 'Change status to ' + states[next],
                              data: {
                                id,
                                operation: crypto.randomUUID(),
                                expected: m.version,
                                branch: m.branch,
                                action: 'status',
                                status: next,
                                reason: fd.get('reason'),
                              },
                            })
                          }}
                        >
                          <label>
                            New status
                            <select name="next">
                              {states.map(
                                (s, i) =>
                                  i > 1 &&
                                  i !== m.status &&
                                  (i !== 5 || can('delete')) && (
                                    <option key={i} value={i}>
                                      {s}
                                    </option>
                                  ),
                              )}
                            </select>
                          </label>
                          {field('Reason', 'reason', '', 'text', true)}
                          <Button type="submit">Change status</Button>
                        </form>
                        <form onSubmit={upload}>
                          <input type="hidden" name="category" value="photo" />
                          <label>
                            Photograph · JPEG, PNG or WebP
                            <input
                              type="file"
                              accept="image/jpeg,image/png,image/webp"
                              onChange={async (e) => {
                                photo('')
                                try {
                                  photo(await pixels(e.target.files![0]))
                                } catch {
                                  say('Choose an image up to 4 MiB')
                                }
                              }}
                            />
                          </label>
                          <Camera onPhoto={photo} />
                          {preview && <img width="128" src={rawPhoto(preview)} alt="Photo preview" />}
                          <Button disabled={busy || !preview} type="submit">
                            Save photo
                          </Button>
                        </form>
                        <form onSubmit={upload}>
                          <label>
                            Document
                            <select name="category">
                              {['agreement', 'registration', 'guardian', 'consent'].map((c) => (
                                <option key={c}>{c}</option>
                              ))}
                            </select>
                          </label>
                          <label>
                            Plain text
                            <input name="file" type="file" accept=".txt" required />
                          </label>
                          <Button type="submit" disabled={busy}>
                            Attach document
                          </Button>
                        </form>
                      </>
                    )}
                    {detail.files
                      .filter((f) => f.category !== 'photo')
                      .map((f) => (
                        <Button
                          key={f.id}
                          onClick={async () => {
                            try {
                              const file = await session.organization<{ content: string }>(
                                path + '/files/' + f.id,
                              )
                              saveFile(
                                new Blob([Uint8Array.from(atob(file.content), (c) => c.charCodeAt(0))], {
                                  type: 'application/octet-stream',
                                }),
                                f.id + '.txt',
                              )
                            } catch {
                              say('Download unavailable')
                            }
                          }}
                        >
                          Download {f.category}
                        </Button>
                      ))}
                  </>
                )}
                <h3>Activity and status history</h3>
                {detail.history.map((h) => (
                  <p key={h.version}>
                    {h.at} · {h.action} · {states[h.status]} · {h.reason} · {h.actor}
                  </p>
                ))}
                {permissions.includes('memberships.view') && (
                  <Memberships
                    key={m.id}
                    session={session}
                    branch={m.branch}
                    permissions={permissions}
                    member={m.id}
                  />
                )}
                {permissions.includes('finance.view') && (
                  <Finance
                    session={session}
                    key={m.id}
                    branch={m.branch}
                    branchName={label(m.branch)}
                    member={m.id}
                    permissions={permissions}
                  />
                )}
                {permissions.includes('attendance.view') && !session.local && <Activity session={session} branch={m.branch} permissions={permissions} devices={false} profile={m.id} />}
                {permissions.includes('devices.configure') && !session.local && <AccessCenter session={session} branch={m.branch} profile={m.id} />}
                <p>Biometric enrollment unavailable.</p>
              </>
            )}
          </Card>
        ) : info.isError ? (
          <p>Profile unavailable</p>
        ) : (
          <Skeleton />
        )
      ) : (
        <Card>
          <h2>Member directory</h2>
          <div className="org-fields">
            <label>
              Search
              <input
                value={search}
                onChange={(e) => {
                  go(1)
                  find(e.target.value)
                }}
              />
            </label>
            <label>
              Branch
              <select
                value={branch}
                onChange={(e) => {
                  go(1)
                  choose(e.target.value)
                }}
              >
                <option value="">All authorized branches</option>
                {options}
              </select>
            </label>
            <label>
              Status
              <select
                value={status}
                onChange={(e) => {
                  go(1)
                  filter(e.target.value)
                }}
              >
                {states.map((s, i) => (
                  <option key={s} value={i || ''}>
                    {s}
                  </option>
                ))}
              </select>
            </label>
            <label>
              Registered
              <input
                type="date"
                value={date}
                onChange={(e) => {
                  go(1)
                  setDate(e.target.value)
                }}
              />
            </label>
          </div>
          {can('create') && <Button onClick={() => edit(true)}>Add member</Button>}
          <Button onClick={() => cards(!grid)}>{grid ? 'List view' : 'Card view'}</Button>
          {can('export') && (
            <Button
              onClick={async () => {
                if (!window.confirm('Export this page to a private device?')) return
                try {
                  saveFile(
                    new Blob([JSON.stringify(await session.organization(root + query + '&export=true'))]),
                    'members.json',
                  )
                } catch {
                  say('Export denied')
                }
              }}
            >
              Export page
            </Button>
          )}
          {list.data ? (
            <>
              <div className={grid ? 'org-fields' : ''}>
                {list.data.items.map((x) => (
                  <p key={x.id} style={{ overflowWrap: 'anywhere' }}>
                    <Button onClick={() => open(x.id)}>{x.name}</Button> {x.number} · {label(x.branch)} ·{' '}
                    {states[x.status]}
                  </p>
                ))}
              </div>
              {!list.data.total && <p>No matching members</p>}
              <Button disabled={page === 1} onClick={() => go(page - 1)}>
                Previous
              </Button>{' '}
              Page {page} · {list.data.total} records{' '}
              <Button disabled={page * 20 >= list.data.total} onClick={() => go(page + 1)}>
                Next
              </Button>
            </>
          ) : list.isError ? (
            <p>Directory unavailable</p>
          ) : (
            <Skeleton />
          )}
        </Card>
      )}
      {command && (
        <Dialog title={command.title} close={() => confirm(undefined)}>
          <p>Confirm this change to the member record?</p>
          <Button disabled={busy} onClick={save}>
            Confirm member change
          </Button>
        </Dialog>
      )}
    </motion.section>
  )
}
