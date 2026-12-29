import { useState } from 'react'
import axios from 'axios'
import { motion } from 'motion/react'
import { Fingerprint, ShieldCheck } from 'lucide-react'
import { Button, Field, Notice } from './ui'

type Preview = { gym: string; branch: string; branchId: string; name: string; bound: boolean }
const reasons: Record<string, string> = {
  'invalid-code': 'Invalid invitation. Check the code with your administrator.',
  expired: 'This invitation expired. Request a new one.',
  used: 'This invitation has been used. Resume on the original PC or request replacement.',
  revoked: 'This installation has been revoked or replaced.',
  suspended: 'This installation is suspended.',
  'inactive-site': 'The gym or branch is suspended or closed.',
  'binding-conflict': 'This database already belongs to another installation. Existing data was preserved.',
  configuration: 'Local setup is not configured. Contact the installation operator.',
  unavailable: 'Cloud connection unavailable. Check your connection and retry on this PC.',
  incomplete: 'Provisioning incomplete. Check the operator code and retry on this PC.',
  scope: 'The returned installation does not match this request. Stop and contact support.',
}
export default function Activation() {
  const [open, show] = useState(false)
  const [operator, setOperator] = useState('')
  const [code, setCode] = useState('')
  const [preview, set] = useState<Preview>()
  const [busy, wait] = useState(false)
  const [error, fail] = useState('')
  function reset() {
    show(false)
    setOperator('')
    setCode('')
    set(undefined)
    fail('')
  }
  async function verify() {
    if (busy) return
    if (!/^[0-9a-f]{64}$/i.test(operator) || !/^([0-9a-f]{32}\.){2}[0-9a-f]{64}$/i.test(code))
      return fail('Check both codes before connecting.')
    wait(true)
    fail('')
    try {
      const { data } = await axios.post<Preview>(
        '/api/v1/setup/activation',
        { operatorCode: operator, invitation: code, confirmBranch: preview?.branchId },
        { timeout: 45000 },
      )
      set(data)
      if (data.bound) {
        setOperator('')
        setCode('')
      }
    } catch (e) {
      const reason = axios.isAxiosError(e) ? e.response?.data?.reason : undefined
      fail(
        typeof reason === 'string' && Object.hasOwn(reasons, reason) ? reasons[reason] : reasons.incomplete,
      )
    } finally {
      wait(false)
    }
  }
  const step = preview?.bound ? 6 : preview ? (busy ? 5 : 4) : busy ? 3 : open ? 2 : 1
  return (
    <motion.form
      key={step}
      initial={{ opacity: 0 }}
      animate={{ opacity: 1 }}
      onSubmit={(e) => {
        e.preventDefault()
        if (!open) show(true)
        else if (!preview?.bound) void verify()
      }}
    >
      <span className="eyebrow">
        <Fingerprint size={18} />
        Installation · {step} / 6
      </span>
      <h1>
        {
          [
            '',
            'Connect this PC',
            'Enter activation codes',
            'Verifying identity',
            'Confirm gym',
            'Provisioning',
            'Activation complete',
          ][step]
        }
      </h1>
      {!open && (
        <>
          <p>
            Connect to the cloud service configured by your operator. Use this computer only for its assigned
            gym.
          </p>
          <Button className="primary wide" type="submit">
            Start activation
          </Button>
        </>
      )}
      {open && !preview && (
        <>
          <Field
            id="operator-code"
            label="Local operator code"
            type="password"
            autoComplete="off"
            disabled={busy}
            value={operator}
            onChange={(e) => setOperator(e.target.value.trim())}
          />
          <Field
            id="activation-code"
            label="Installation invitation"
            type="password"
            autoComplete="off"
            disabled={busy}
            value={code}
            onChange={(e) => setCode(e.target.value.trim())}
          />
          <p>Verification registers this PC in the cloud. Confirm the gym before local setup.</p>
        </>
      )}
      {preview && (
        <>
          <div className="eyebrow">
            <ShieldCheck /> {preview.name}
          </div>
          <h2>{preview.gym}</h2>
          <p>{preview.branch}</p>
        </>
      )}
      {error && <p role="alert">{error}</p>}
      {open && !preview?.bound && (
        <Button type="submit" className="primary wide" busy={busy}>
          {preview ? 'Confirm and provision' : 'Verify installation'}
        </Button>
      )}
      {open && (
        <Button disabled={busy} onClick={reset}>
          {preview?.bound ? 'Done' : 'Cancel'}
        </Button>
      )}
      <Notice text="Offline sign-in is disabled until approved local account provisioning is available." />
    </motion.form>
  )
}
