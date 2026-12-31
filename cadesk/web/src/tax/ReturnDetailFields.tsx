import type { CSSProperties } from 'react'
import { CBDT_STATES } from './cbdtStates'

type Details = { dob?: string | null; stateCode?: string | null }

type Props = {
  value: Details
  onChange: (patch: Details) => void
  /** Individuals and HUFs need a date of birth or formation in the return; firms, companies and trusts do not. */
  showDob?: boolean
}

const labelStyle: CSSProperties = { display: 'flex', flexDirection: 'column', gap: '3px', fontSize: '11px', color: 'var(--muted)' }
const inputStyle: CSSProperties = {
  padding: '6px 8px',
  borderRadius: '4px',
  border: '1px solid var(--border)',
  background: 'var(--card)',
  color: 'var(--text)',
  fontSize: '12px',
}

/** State and date of birth for an income-tax return file. The export lists either one as missing if left blank. */
export function ReturnDetailFields({ value, onChange, showDob = false }: Props) {
  return (
    <>
      <label style={labelStyle}>
        State (as in the return)
        <select value={value.stateCode || ''} onChange={e => onChange({ stateCode: e.target.value })} style={inputStyle}>
          <option value="">From client GSTIN</option>
          {CBDT_STATES.map(s => <option key={s.code} value={s.code}>{s.name}</option>)}
        </select>
      </label>
      {showDob && (
        <label style={labelStyle}>
          Date of birth
          <input type="date" value={value.dob || ''} onChange={e => onChange({ dob: e.target.value })} style={inputStyle} />
        </label>
      )}
    </>
  )
}
