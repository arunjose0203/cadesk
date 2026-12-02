import React, { useCallback, useEffect, useState } from 'react'
import { ApiError, type Client } from '../api'
import {
  currentFyStart,
  fyLabel,
  inr,
  shortDate,
  todayIso,
  updatedReturnApi,
  type CaseStatus,
  type UpdatedReturnCase,
  type UpdatedReturnInput,
  type UpdatedReturnResult,
} from '../compliance/complianceApi'

type Props = {
  clients: Client[]
  onError: (msg: string | null) => void
  onSuccess: (msg: string | null) => void
}

const input: React.CSSProperties = {
  width: '100%', padding: '7px 8px', borderRadius: '6px', border: '1px solid var(--border)',
  background: 'var(--card)', color: 'var(--text)', fontSize: '13px',
}
const label: React.CSSProperties = { fontSize: '12px', fontWeight: 600, color: 'var(--text-secondary)', display: 'block', marginBottom: '4px' }
const card: React.CSSProperties = { background: 'var(--card)', border: '1px solid var(--border)', borderRadius: '8px', padding: '16px', marginBottom: '16px' }
const td: React.CSSProperties = { padding: '10px', borderTop: '1px solid var(--border)', verticalAlign: 'top' }

function errorText(e: unknown, fallback: string) {
  if (e instanceof ApiError) return e.errors ? Object.values(e.errors).flat().join(' ') : e.message
  return fallback
}

const blank = (): UpdatedReturnInput => ({
  assessmentYearStart: currentFyStart(),
  filingDate: todayIso(),
  originalReturnFiled: true,
  taxOnUpdatedIncome: 0,
  interestOnUpdatedReturn: 0,
  interestPaidEarlier: 0,
  taxesPaid: 0,
  refundIssued: 0,
  lateFee234F: 0,
  updatedReturnIsLoss: false,
  originalLossReturnWithinDueDate: false,
  inResponseToReassessmentNotice: false,
  searchOrSurveyOrRequisition: false,
  assessmentPendingOrCompleted: false,
  updatedReturnAlreadyFiled: false,
  prosecutionOrOtherBar: false,
  showCauseNoticeAfter36Months: false,
})

const STATUS: Record<CaseStatus, string> = { draft: 'Draft', tax_paid: 'Tax paid', filed: 'Filed' }

/**
 * Updated return (ITR-U): within 48 months of the end of the assessment year, with additional tax of 25%, 50%, 60%
 * or 70% of tax and interest (Finance Act 2025), plus 10% if filed after a reassessment notice (Finance Act 2026).
 */
export function UpdatedReturnTab({ clients, onError, onSuccess }: Props) {
  const [clientId, setClientId] = useState(clients[0]?.id ?? '')
  const [form, setForm] = useState<UpdatedReturnInput>(blank())
  const [result, setResult] = useState<UpdatedReturnResult | null>(null)
  const [cases, setCases] = useState<UpdatedReturnCase[]>([])
  const [ack, setAck] = useState<Record<string, string>>({})

  const load = useCallback(async () => {
    try { setCases(await updatedReturnApi.list()) } catch (e) { onError(errorText(e, 'Could not load updated returns.')) }
  }, [onError])
  useEffect(() => { void load() }, [load])
  useEffect(() => { if (!clientId && clients[0]) setClientId(clients[0].id) }, [clients, clientId])

  const set = <K extends keyof UpdatedReturnInput>(k: K, v: UpdatedReturnInput[K]) => { setForm(p => ({ ...p, [k]: v })); setResult(null) }
  const num = (k: keyof UpdatedReturnInput, text: string) => set(k, Number(text) as never)

  const calculate = async () => {
    onError(null)
    try { setResult(await updatedReturnApi.calculate(form)) } catch (e) { onError(errorText(e, 'Could not calculate.')) }
  }
  const save = async () => {
    onError(null)
    try {
      await updatedReturnApi.save(clientId, form)
      onSuccess('Updated return saved.')
      await load()
    } catch (e) { onError(errorText(e, 'Could not save.')) }
  }
  const setStatus = async (c: UpdatedReturnCase, status: CaseStatus) => {
    onError(null)
    try {
      await updatedReturnApi.updateStatus(c.id, { status, acknowledgementNo: ack[c.id] || c.acknowledgementNo, filedOn: status === 'filed' ? todayIso() : null })
      await load()
    } catch (e) { onError(errorText(e, 'Could not update.')) }
  }

  const ays = (() => { const y = currentFyStart(); return [y + 1, y, y - 1, y - 2, y - 3, y - 4] })()
  const amounts: [keyof UpdatedReturnInput, string][] = [
    ['taxOnUpdatedIncome', 'Tax on updated income incl. surcharge & cess (₹)'],
    ['interestOnUpdatedReturn', 'Interest u/s 234A/B/C on updated return (₹)'],
    ['interestPaidEarlier', 'Interest already paid with original return (₹)'],
    ['taxesPaid', 'TDS, TCS, advance & self-assessment tax paid (₹)'],
    ['refundIssued', 'Refund already received (₹)'],
    ['lateFee234F', 'Fee u/s 234F (₹)'],
  ]
  const flags: [keyof UpdatedReturnInput, string][] = [
    ['originalReturnFiled', 'An original return was filed'],
    ['updatedReturnIsLoss', 'Updated return shows a loss'],
    ['originalLossReturnWithinDueDate', 'Original loss return was filed by the due date'],
    ['inResponseToReassessmentNotice', 'Filed in response to a reassessment notice (within its time)'],
    ['searchOrSurveyOrRequisition', 'Search, survey or requisition initiated'],
    ['assessmentPendingOrCompleted', 'Assessment / reassessment pending or completed'],
    ['showCauseNoticeAfter36Months', 'Show-cause notice u/s 148A issued after 36 months'],
    ['updatedReturnAlreadyFiled', 'An updated return was already filed for this year'],
    ['prosecutionOrOtherBar', 'Prosecution initiated / other statutory bar'],
  ]

  return (
    <div>
      <div style={card}>
        <h2 style={{ margin: '0 0 6px', fontSize: '18px' }}>Updated return (ITR-U)</h2>
        <p className="muted small" style={{ marginTop: 0 }}>
          Up to 48 months after the end of the assessment year. Additional tax: 25% (within 12 months), 50% (24), 60% (36),
          70% (48) of the tax and interest payable, plus 10% if filed after a reassessment notice. Pay everything before filing.
        </p>
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(220px, 1fr))', gap: '12px' }}>
          <div><label style={label}>Client</label>
            <select style={input} value={clientId} onChange={e => setClientId(e.target.value)}>
              {clients.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
            </select></div>
          <div><label style={label}>Assessment year</label>
            <select style={input} value={form.assessmentYearStart} onChange={e => set('assessmentYearStart', Number(e.target.value))}>
              {ays.map(y => <option key={y} value={y}>AY {fyLabel(y)}</option>)}
            </select></div>
          <div><label style={label}>Planned filing date</label>
            <input style={input} type="date" value={form.filingDate} onChange={e => set('filingDate', e.target.value)} /></div>
          {amounts.map(([k, text]) => (
            <div key={k}><label style={label}>{text}</label>
              <input style={input} type="number" min={0} value={form[k] as number} onChange={e => num(k, e.target.value)} /></div>
          ))}
        </div>
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(320px, 1fr))', gap: '6px', marginTop: '12px' }}>
          {flags.map(([k, text]) => (
            <label key={k} className="small" style={{ display: 'flex', gap: '6px', alignItems: 'center' }}>
              <input type="checkbox" checked={form[k] as boolean} onChange={e => set(k, e.target.checked as never)} /> {text}
            </label>
          ))}
        </div>
        <div style={{ marginTop: '12px', display: 'flex', gap: '8px' }}>
          <button onClick={calculate}>Calculate</button>
          <button className="ghost" onClick={save} disabled={!clientId}>Save for client</button>
        </div>

        {result && (
          <div style={{ marginTop: '14px', padding: '12px', borderRadius: '6px', border: '1px solid var(--border)', background: 'var(--card-subtle)' }}>
            <div style={{ fontWeight: 600 }}>{result.canFile ? 'Can be filed' : 'Cannot be filed as entered'} · {result.bandLabel}</div>
            <div className="small muted">{result.lawReference}</div>
            <table style={{ marginTop: '8px', fontSize: '13px' }}>
              <tbody>
                <tr><td>Tax and interest payable</td><td style={{ textAlign: 'right' }}>{inr(result.aggregateTaxAndInterest)}</td></tr>
                <tr><td>Additional tax ({((result.additionalTaxRate + result.reassessmentSurchargeRate) * 100).toFixed(0)}%)</td><td style={{ textAlign: 'right' }}>{inr(result.additionalIncomeTax)}</td></tr>
                <tr><td><strong>Total to pay (incl. 234F fee)</strong></td><td style={{ textAlign: 'right' }}><strong>{inr(result.totalPayable)}</strong></td></tr>
                <tr><td>This rate applies until</td><td style={{ textAlign: 'right' }}>{shortDate(result.currentBandEndsOn)}</td></tr>
                <tr><td>Last date to file</td><td style={{ textAlign: 'right' }}>{shortDate(result.lastDateToFile)}</td></tr>
              </tbody>
            </table>
            {result.blockers.map(b => <div key={b} className="small" style={{ color: 'var(--danger, #dc2626)' }}>✗ {b}</div>)}
            {result.notes.map(n => <div key={n} className="small muted">• {n}</div>)}
          </div>
        )}
      </div>

      <div style={{ ...card, padding: 0, overflowX: 'auto' }}>
        <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '13px' }}>
          <thead style={{ background: 'var(--card-subtle)' }}>
            <tr>{['Client', 'AY', 'Filing date', 'Rate', 'Total payable', 'Status', ''].map(h => <th key={h} style={{ padding: '10px', textAlign: 'left', color: 'var(--muted)' }}>{h}</th>)}</tr>
          </thead>
          <tbody>
            {cases.map(c => (
              <tr key={c.id}>
                <td style={td}>{c.clientName}</td>
                <td style={td}>AY {fyLabel(c.assessmentYearStart)}</td>
                <td style={td}>{shortDate(c.plannedFilingDate)}{!c.result.canFile && <div className="small" style={{ color: 'var(--danger, #dc2626)' }}>blocked</div>}</td>
                <td style={td}>{((c.result.additionalTaxRate + c.result.reassessmentSurchargeRate) * 100).toFixed(0)}%</td>
                <td style={td}>{inr(c.result.totalPayable)}</td>
                <td style={td}>{STATUS[c.status]}{c.acknowledgementNo && <div className="small muted">Ack {c.acknowledgementNo}</div>}</td>
                <td style={td}>
                  {c.status === 'draft' && <button className="ghost" onClick={() => setStatus(c, 'tax_paid')}>Tax paid</button>}
                  {c.status !== 'filed' && (
                    <span style={{ display: 'inline-flex', gap: '4px', marginLeft: '6px' }}>
                      <input style={{ ...input, width: '140px' }} placeholder="Acknowledgement no." value={ack[c.id] ?? ''} onChange={e => setAck(p => ({ ...p, [c.id]: e.target.value }))} />
                      <button className="ghost" onClick={() => setStatus(c, 'filed')} disabled={!(ack[c.id] ?? '').trim()}>Filed</button>
                    </span>
                  )}
                </td>
              </tr>
            ))}
            {cases.length === 0 && <tr><td style={td} colSpan={7} className="muted">No updated returns saved yet.</td></tr>}
          </tbody>
        </table>
      </div>
    </div>
  )
}
