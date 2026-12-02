import React, { useCallback, useEffect, useState } from 'react'
import { ApiError, type Client } from '../api'
import {
  currentFyStart,
  fyLabel,
  inr,
  npoAuditApi,
  shortDate,
  todayIso,
  type CaseStatus,
  type NpoAuditAssessment,
  type NpoAuditInput,
  type NpoAuditResult,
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

const blank = (): NpoAuditInput => ({
  taxYearStart: currentFyStart() - 1,
  totalIncomeBeforeExemption: 0,
  regularIncome: 0,
  foreignContribution: 0,
  incomeAppliedOutsideIndia: 0,
  incomeAppliedInIndia: 0,
  accumulatedOrDeemedApplied: 0,
  totalDonations: 0,
  anonymousDonations: 0,
  whollyReligious: false,
})

const STATUS: Record<CaseStatus, string> = { draft: 'Planned', tax_paid: 'Audit done', filed: 'Report uploaded' }

/**
 * Audit report of a registered trust / NPO: Form 10B or 10BB up to tax year 2025-26 (Rules 16CC / 17B),
 * Form 112 from 2026-27 (Income-tax Act 2025, s.348), due by 30 September after the year.
 */
export function NpoAuditTab({ clients, onError, onSuccess }: Props) {
  const [clientId, setClientId] = useState(clients[0]?.id ?? '')
  const [form, setForm] = useState<NpoAuditInput>(blank())
  const [result, setResult] = useState<NpoAuditResult | null>(null)
  const [rows, setRows] = useState<NpoAuditAssessment[]>([])
  const [ack, setAck] = useState<Record<string, string>>({})

  const load = useCallback(async () => {
    try { setRows(await npoAuditApi.list()) } catch (e) { onError(errorText(e, 'Could not load audit plans.')) }
  }, [onError])
  useEffect(() => { void load() }, [load])
  useEffect(() => { if (!clientId && clients[0]) setClientId(clients[0].id) }, [clients, clientId])

  const set = <K extends keyof NpoAuditInput>(k: K, v: NpoAuditInput[K]) => { setForm(p => ({ ...p, [k]: v })); setResult(null) }

  const evaluate = async () => {
    onError(null)
    try { setResult(await npoAuditApi.evaluate(form)) } catch (e) { onError(errorText(e, 'Could not evaluate.')) }
  }
  const save = async () => {
    onError(null)
    try { await npoAuditApi.save(clientId, form); onSuccess('Audit plan saved.'); await load() }
    catch (e) { onError(errorText(e, 'Could not save.')) }
  }
  const setStatus = async (r: NpoAuditAssessment, status: CaseStatus) => {
    onError(null)
    try {
      await npoAuditApi.updateStatus(r.id, { status, acknowledgementNo: ack[r.id] || r.acknowledgementNo, filedOn: status === 'filed' ? todayIso() : null })
      await load()
    } catch (e) { onError(errorText(e, 'Could not update.')) }
  }

  const years = (() => { const y = currentFyStart(); return [y, y - 1, y - 2, y - 3] })()
  const newAct = form.taxYearStart >= 2026
  const amounts: [keyof NpoAuditInput, string][] = [
    ['totalIncomeBeforeExemption', newAct ? 'Total income without Chapter XVII-B (₹)' : 'Total income without s.11/12 / 10(23C) (₹)'],
    ['regularIncome', newAct ? 'Regular income, s.335 (₹)' : 'Income available for application (₹)'],
    ['foreignContribution', 'Foreign contribution received (₹)'],
    ['incomeAppliedOutsideIndia', 'Income applied outside India (₹)'],
    ['incomeAppliedInIndia', 'Income applied in India (₹)'],
    ['accumulatedOrDeemedApplied', 'Accumulated / deemed applied (₹)'],
    ['totalDonations', 'Total donations received (₹)'],
    ['anonymousDonations', 'Anonymous donations (₹)'],
  ]

  return (
    <div>
      <div style={card}>
        <h2 style={{ margin: '0 0 6px', fontSize: '18px' }}>Trust / NPO audit report</h2>
        <p className="muted small" style={{ marginTop: 0 }}>
          Up to tax year 2025-26: Form 10B if total income exceeds ₹5 crore, any foreign contribution was received or any income was
          applied outside India; otherwise Form 10BB. From 2026-27: Form 112, "small" only if regular income is up to ₹5 crore and
          foreign contribution and income applied outside India are each up to ₹10 lakh. Due by 30 September after the year.
        </p>
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(220px, 1fr))', gap: '12px' }}>
          <div><label style={label}>Client</label>
            <select style={input} value={clientId} onChange={e => setClientId(e.target.value)}>
              {clients.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
            </select></div>
          <div><label style={label}>Year</label>
            <select style={input} value={form.taxYearStart} onChange={e => set('taxYearStart', Number(e.target.value))}>
              {years.map(y => <option key={y} value={y}>{y >= 2026 ? 'Tax year' : 'FY'} {fyLabel(y)}</option>)}
            </select></div>
          {amounts.map(([k, text]) => (
            <div key={k}><label style={label}>{text}</label>
              <input style={input} type="number" min={0} value={form[k] as number} onChange={e => set(k, Number(e.target.value) as never)} /></div>
          ))}
        </div>
        <label className="small" style={{ display: 'flex', gap: '6px', alignItems: 'center', marginTop: '10px' }}>
          <input type="checkbox" checked={form.whollyReligious} onChange={e => set('whollyReligious', e.target.checked)} />
          Established wholly for religious purposes (anonymous donations not taxed)
        </label>
        <div style={{ marginTop: '12px', display: 'flex', gap: '8px' }}>
          <button onClick={evaluate}>Work out the report</button>
          <button className="ghost" onClick={save} disabled={!clientId}>Save for client</button>
        </div>

        {result && (
          <div style={{ marginTop: '14px', padding: '12px', borderRadius: '6px', border: '1px solid var(--border)', background: 'var(--card-subtle)' }}>
            <div style={{ fontWeight: 600 }}>
              {result.auditRequired ? `Form ${result.form}${result.form === '112' ? ` (${result.size})` : ''}, due ${shortDate(result.dueDate)}` : 'No audit report required'}
            </div>
            <div className="small muted">{result.lawReference}</div>
            <table style={{ marginTop: '8px', fontSize: '13px' }}>
              <tbody>
                <tr><td>85% application required</td><td style={{ textAlign: 'right' }}>{inr(result.requiredApplication)}</td></tr>
                <tr><td>Applied in India</td><td style={{ textAlign: 'right' }}>{result.applicationPercent}%</td></tr>
                <tr><td>Shortfall</td><td style={{ textAlign: 'right' }}>{inr(result.applicationShortfall)}</td></tr>
                <tr><td>Anonymous donations taxable</td><td style={{ textAlign: 'right' }}>{inr(result.anonymousDonationsTaxable)}</td></tr>
                <tr><td>Tax on them at 30%</td><td style={{ textAlign: 'right' }}>{inr(result.taxOnAnonymousDonations)}</td></tr>
              </tbody>
            </table>
            {result.reasons.map(r => <div key={r} className="small">• {r}</div>)}
          </div>
        )}
      </div>

      <div style={{ ...card, padding: 0, overflowX: 'auto' }}>
        <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '13px' }}>
          <thead style={{ background: 'var(--card-subtle)' }}>
            <tr>{['Client', 'Year', 'Report', 'Due', 'Status', ''].map(h => <th key={h} style={{ padding: '10px', textAlign: 'left', color: 'var(--muted)' }}>{h}</th>)}</tr>
          </thead>
          <tbody>
            {rows.map(r => (
              <tr key={r.id}>
                <td style={td}>{r.clientName}</td>
                <td style={td}>{fyLabel(r.taxYearStart)}</td>
                <td style={td}>{r.result.auditRequired ? `Form ${r.result.form}${r.result.form === '112' ? ` · ${r.result.size}` : ''}` : 'Not required'}</td>
                <td style={td}>{shortDate(r.result.dueDate)}</td>
                <td style={td}>{STATUS[r.status]}{r.acknowledgementNo && <div className="small muted">Ack {r.acknowledgementNo}</div>}</td>
                <td style={td}>
                  {r.status === 'draft' && <button className="ghost" onClick={() => setStatus(r, 'tax_paid')}>Audit done</button>}
                  {r.status !== 'filed' && (
                    <span style={{ display: 'inline-flex', gap: '4px', marginLeft: '6px' }}>
                      <input style={{ ...input, width: '140px' }} placeholder="Acknowledgement no." value={ack[r.id] ?? ''} onChange={e => setAck(p => ({ ...p, [r.id]: e.target.value }))} />
                      <button className="ghost" onClick={() => setStatus(r, 'filed')} disabled={!(ack[r.id] ?? '').trim()}>Uploaded</button>
                    </span>
                  )}
                </td>
              </tr>
            ))}
            {rows.length === 0 && <tr><td style={td} colSpan={6} className="muted">No audit plans saved yet.</td></tr>}
          </tbody>
        </table>
      </div>
    </div>
  )
}
