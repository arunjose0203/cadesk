import React, { useState } from 'react'
import { ApiError, type CompanyMasterDto } from '../api'
import { currentFyStart, fyLabel, inr, llpApi, shortDate, type LlpAnnualFilingsResult } from '../compliance/complianceApi'

type Props = {
  companies: CompanyMasterDto[]
  onChanged: () => void
  onError: (msg: string | null) => void
  onSuccess: (msg: string | null) => void
}

const input: React.CSSProperties = {
  width: '100%', padding: '8px', borderRadius: '6px', border: '1px solid var(--border-subtle)',
  background: 'var(--card)', color: 'var(--text)', fontSize: '13px',
}
const label: React.CSSProperties = { fontSize: '12px', fontWeight: 600, color: 'var(--text-secondary)', display: 'block', marginBottom: '4px' }
const card: React.CSSProperties = { background: 'var(--card)', border: '1px solid var(--border)', borderRadius: '8px', padding: '16px', marginBottom: '16px' }

function errorText(e: unknown, fallback: string) {
  if (e instanceof ApiError) return e.errors ? Object.values(e.errors).flat().join(' ') : e.message
  return fallback
}

/**
 * LLP annual filings: Form 11 (annual return) by 30 May and Form 8 (statement of account and solvency) by
 * 30 October. Late fees are a multiple of the normal fee (LLP Rules, from 1 April 2022), lower for a small LLP.
 */
export function LlpComplianceTab({ companies, onChanged, onError, onSuccess }: Props) {
  const llps = companies.filter(c => c.companyClass === 'LLP')
  const [companyId, setCompanyId] = useState(llps[0]?.id ?? '')
  const [fy, setFy] = useState(currentFyStart() - 1)
  const [turnover, setTurnover] = useState<string>('')
  const [result, setResult] = useState<LlpAnnualFilingsResult | null>(null)
  const [busy, setBusy] = useState(false)

  const generate = async () => {
    onError(null)
    setBusy(true)
    try {
      const r = await llpApi.generateAnnualFilings(companyId, fy, turnover.trim() === '' ? null : Number(turnover))
      setResult(r)
      onSuccess(`Form 11 and Form 8 for FY ${r.financialYear} are in the filings list.`)
      onChanged()
    } catch (e) {
      onError(errorText(e, 'Could not create the LLP filings.'))
    } finally {
      setBusy(false)
    }
  }

  const years = (() => { const y = currentFyStart(); return [y, y - 1, y - 2, y - 3] })()

  if (llps.length === 0) {
    return (
      <div style={card}>
        <h3 style={{ marginTop: 0 }}>LLP Form 8 and Form 11</h3>
        <p className="muted">No LLPs yet. Enroll one under Company Masters with class "LLP" and its LLPIN (e.g. AAB-1234).
          The contribution goes in the paid-up capital field.</p>
      </div>
    )
  }

  return (
    <div>
      <div style={card}>
        <h3 style={{ marginTop: 0 }}>LLP Form 8 and Form 11</h3>
        <p className="muted small" style={{ marginTop: 0 }}>
          Form 11 (annual return) is due 30 May and Form 8 (statement of account and solvency) 30 October. Late filing costs
          1x to 30x the normal fee by delay (plus ₹10 or ₹20 a day after 360 days), half as much for a small LLP. A small LLP has
          contribution up to ₹25 lakh and turnover up to ₹40 lakh.
        </p>
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(220px, 1fr))', gap: '12px', alignItems: 'end' }}>
          <div><label style={label}>LLP</label>
            <select style={input} value={companyId} onChange={e => setCompanyId(e.target.value)}>
              {llps.map(c => <option key={c.id} value={c.id}>{c.companyName} ({c.cin})</option>)}
            </select></div>
          <div><label style={label}>Financial year</label>
            <select style={input} value={fy} onChange={e => setFy(Number(e.target.value))}>
              {years.map(y => <option key={y} value={y}>FY {fyLabel(y)}</option>)}
            </select></div>
          <div><label style={label}>Turnover of the year (₹)</label>
            <input style={input} type="number" min={0} value={turnover} placeholder="needed for small-LLP / audit tests"
              onChange={e => setTurnover(e.target.value)} /></div>
          <button onClick={generate} disabled={busy || !companyId}>{busy ? 'Working…' : 'Create Form 11 and Form 8'}</button>
        </div>
      </div>

      {result && (
        <div style={card}>
          <h3 style={{ marginTop: 0 }}>{result.llpin} · FY {result.financialYear}</h3>
          <div style={{ display: 'flex', gap: '16px', flexWrap: 'wrap', fontSize: '13px', marginBottom: '8px' }}>
            <span><strong>{result.compliance.isSmallLlp ? 'Small LLP' : 'Not a small LLP'}</strong></span>
            <span>Audit {result.compliance.auditRequired ? 'required' : 'not required'}</span>
            <span>Form 11 CS certificate {result.compliance.form11NeedsCsCertificate ? 'required' : 'not required'}</span>
            <span>Normal fee {inr(result.compliance.normalFeePerForm)} per form</span>
          </div>
          <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '13px' }}>
            <thead><tr>{['Form', 'Due', 'Status', 'Fee', 'Remarks'].map(h => <th key={h} style={{ textAlign: 'left', padding: '8px', color: 'var(--muted)' }}>{h}</th>)}</tr></thead>
            <tbody>
              {result.filings.map(f => (
                <tr key={f.id}>
                  <td style={{ padding: '8px', borderTop: '1px solid var(--border)' }}>{f.formType}</td>
                  <td style={{ padding: '8px', borderTop: '1px solid var(--border)' }}>{shortDate(f.dueDate)}</td>
                  <td style={{ padding: '8px', borderTop: '1px solid var(--border)' }}>{f.status}</td>
                  <td style={{ padding: '8px', borderTop: '1px solid var(--border)' }}>{inr(f.totalFee)}</td>
                  <td style={{ padding: '8px', borderTop: '1px solid var(--border)' }}>{f.remarks}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {result.compliance.notes.map(n => <div key={n} className="small muted">• {n}</div>)}
          <p className="small muted">Record the filing date and SRN on the Statutory Filings tab once filed; the late fee is worked out then.</p>
        </div>
      )}
    </div>
  )
}
