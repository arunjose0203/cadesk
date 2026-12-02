import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { ApiError, type Client } from '../api'
import { download } from '../gst/vault'
import {
  DECLARANT_STATUSES,
  currentFyStart,
  declarationsApi,
  fyLabel,
  inr,
  shortDate,
  todayIso,
  type NilTdsAssessment,
  type NilTdsDeclaration,
  type NilTdsDeclarationRequest,
  type NilTdsStatementDue,
} from '../compliance/complianceApi'

type Props = {
  clients: Client[]
  selectedClientId: string
  onSelectClient: (clientId: string) => void
  onNotify: (msg: { error?: string; success?: string }) => void
}

const input: React.CSSProperties = {
  width: '100%', padding: '7px 8px', borderRadius: '6px', border: '1px solid var(--border)',
  background: 'var(--card)', color: 'var(--text)', fontSize: '13px',
}
const label: React.CSSProperties = { fontSize: '12px', fontWeight: 600, color: 'var(--text-secondary)', display: 'block', marginBottom: '4px' }
const card: React.CSSProperties = { background: 'var(--card)', border: '1px solid var(--border)', borderRadius: '8px', padding: '16px', marginBottom: '16px' }
const th: React.CSSProperties = { padding: '10px', fontWeight: 600, color: 'var(--muted)', textAlign: 'left' }
const td: React.CSSProperties = { padding: '10px', borderTop: '1px solid var(--border)', verticalAlign: 'top' }

function errorText(e: unknown, fallback: string) {
  if (e instanceof ApiError) return e.errors ? Object.values(e.errors).flat().join(' ') : e.message
  return fallback
}

const blank = (clientId: string): NilTdsDeclarationRequest => ({
  clientId,
  taxYearStart: currentFyStart(),
  declarantName: '',
  declarantPan: '',
  declarantStatus: 'Individual',
  isResident: true,
  dateOfBirth: null,
  estimatedTotalIncome: 0,
  estimatedTax: 0,
  incomeCovered: 0,
  incomeNature: 'Interest on deposits',
  receivedOn: todayIso(),
})

/**
 * The payer's register of nil-TDS declarations. Form 121 (Income-tax Act 2025, s.393(6)) from tax year 2026-27;
 * Forms 15G / 15H for earlier years. Checks eligibility, allots the UIN and tracks the statement due date.
 */
export function NilTdsDeclarationsTab({ clients, selectedClientId, onSelectClient, onNotify }: Props) {
  const [taxYear, setTaxYear] = useState(currentFyStart())
  const [rows, setRows] = useState<NilTdsDeclaration[]>([])
  const [pending, setPending] = useState<NilTdsStatementDue[]>([])
  const [draft, setDraft] = useState<NilTdsDeclarationRequest>(blank(selectedClientId || clients[0]?.id || ''))
  const [assessment, setAssessment] = useState<NilTdsAssessment | null>(null)
  const [selected, setSelected] = useState<string[]>([])
  const [busy, setBusy] = useState(false)
  const [showForm, setShowForm] = useState(false)

  const load = useCallback(async () => {
    try {
      const [list, due] = await Promise.all([
        declarationsApi.list(selectedClientId || undefined, taxYear),
        declarationsApi.pendingStatements(),
      ])
      setRows(list)
      setPending(due)
      setSelected([])
    } catch (e) {
      onNotify({ error: errorText(e, 'Could not load declarations.') })
    }
  }, [selectedClientId, taxYear, onNotify])

  useEffect(() => { void load() }, [load])

  const formName = draft.taxYearStart >= 2026 ? 'Form 121' : 'Form 15G / 15H'
  const set = <K extends keyof NilTdsDeclarationRequest>(k: K, v: NilTdsDeclarationRequest[K]) => {
    setDraft(prev => ({ ...prev, [k]: v }))
    setAssessment(null)
  }

  const check = async () => {
    try { setAssessment(await declarationsApi.check({ ...draft, declarantPan: draft.declarantPan.toUpperCase() })) }
    catch (e) { onNotify({ error: errorText(e, 'Could not check the declaration.') }) }
  }

  const save = async () => {
    setBusy(true)
    try {
      const created = await declarationsApi.create({ ...draft, declarantPan: draft.declarantPan.toUpperCase() })
      onNotify({ success: `Recorded ${created.form === '121' ? 'Form 121' : `Form ${created.form}`} with UIN ${created.uin}. Report it by ${shortDate(created.statementDueDate)}.` })
      setDraft(blank(draft.clientId))
      setAssessment(null)
      setShowForm(false)
      await load()
    } catch (e) {
      onNotify({ error: errorText(e, 'Could not record the declaration.') })
    } finally {
      setBusy(false)
    }
  }

  const markReported = async () => {
    try {
      const r = await declarationsApi.markReported(selected, todayIso())
      onNotify({ success: `${r.updated} declaration(s) marked as reported.` })
      await load()
    } catch (e) { onNotify({ error: errorText(e, 'Could not update the declarations.') }) }
  }

  const exportCsv = async () => {
    if (!selectedClientId) { onNotify({ error: 'Choose the payer client first.' }); return }
    try {
      const csv = await declarationsApi.exportCsv(selectedClientId, taxYear)
      download(`declarations-${fyLabel(taxYear)}.csv`, csv, 'text/csv;charset=utf-8')
    } catch (e) { onNotify({ error: errorText(e, 'Could not export.') }) }
  }

  const years = useMemo(() => { const y = currentFyStart(); return [y + 1, y, y - 1, y - 2, y - 3] }, [])
  const unreported = rows.filter(r => r.status === 'received')

  return (
    <div>
      <div style={card}>
        <div style={{ display: 'flex', gap: '12px', alignItems: 'flex-end', flexWrap: 'wrap' }}>
          <div style={{ minWidth: '220px' }}>
            <label style={label}>Payer (client receiving the declarations)</label>
            <select style={input} value={selectedClientId} onChange={e => onSelectClient(e.target.value)}>
              <option value="">All clients</option>
              {clients.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
            </select>
          </div>
          <div>
            <label style={label}>Tax year</label>
            <select style={input} value={taxYear} onChange={e => setTaxYear(Number(e.target.value))}>
              {years.map(y => <option key={y} value={y}>{fyLabel(y)}{y >= 2026 ? ' (Form 121)' : ' (15G/15H)'}</option>)}
            </select>
          </div>
          <button onClick={() => { setDraft(blank(selectedClientId || clients[0]?.id || '')); setShowForm(true) }}>+ Record declaration</button>
          <button className="ghost" onClick={exportCsv} disabled={!selectedClientId}>Export statement CSV</button>
          <button className="ghost" onClick={markReported} disabled={selected.length === 0}>Mark {selected.length || ''} as reported</button>
        </div>
        <p className="muted small" style={{ marginBottom: 0 }}>
          From 1 April 2026 Form 121 replaces Forms 15G and 15H: one form for all ages; companies, firms and non-residents can't use it;
          PAN is mandatory. The payer files a monthly statement by the 7th of the next month and quotes the UIN in its quarterly TDS
          statement (Form 140). For 15G/15H the statement is due 15 days after each quarter (30 April for January–March).
          Check the CSV layout against the current e-filing utility before uploading.
        </p>
      </div>

      {pending.length > 0 && (
        <div style={card}>
          <h3 style={{ margin: '0 0 8px' }}>Statements still to file</h3>
          <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '13px' }}>
            <thead><tr><th style={th}>Payer</th><th style={th}>Form</th><th style={th}>Declarations</th><th style={th}>Due</th></tr></thead>
            <tbody>
              {pending.map(p => (
                <tr key={`${p.clientId}-${p.form}-${p.dueDate}`}>
                  <td style={td}>{p.clientName}</td>
                  <td style={td}>{p.form === '121' ? 'Form 121 (monthly)' : `Form ${p.form} (quarterly)`}</td>
                  <td style={td}>{p.declarations}</td>
                  <td style={{ ...td, color: p.overdue ? 'var(--danger, #dc2626)' : undefined, fontWeight: p.overdue ? 600 : undefined }}>
                    {shortDate(p.dueDate)}{p.overdue ? ' · overdue' : ''}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {showForm && (
        <div style={card}>
          <h3 style={{ margin: '0 0 12px' }}>Record a declaration ({formName})</h3>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(200px, 1fr))', gap: '12px' }}>
            <div><label style={label}>Payer client</label>
              <select style={input} value={draft.clientId} onChange={e => set('clientId', e.target.value)}>
                {clients.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
              </select></div>
            <div><label style={label}>Tax year</label>
              <select style={input} value={draft.taxYearStart} onChange={e => set('taxYearStart', Number(e.target.value))}>
                {years.map(y => <option key={y} value={y}>{fyLabel(y)}</option>)}
              </select></div>
            <div><label style={label}>Declarant name</label>
              <input style={input} value={draft.declarantName} onChange={e => set('declarantName', e.target.value)} /></div>
            <div><label style={label}>Declarant PAN</label>
              <input style={input} value={draft.declarantPan} maxLength={10} onChange={e => set('declarantPan', e.target.value.toUpperCase())} /></div>
            <div><label style={label}>Status</label>
              <select style={input} value={draft.declarantStatus} onChange={e => set('declarantStatus', e.target.value)}>
                {DECLARANT_STATUSES.map(s => <option key={s} value={s}>{s}</option>)}
              </select></div>
            <div><label style={label}>Date of birth (individuals)</label>
              <input style={input} type="date" value={draft.dateOfBirth ?? ''} onChange={e => set('dateOfBirth', e.target.value || null)} /></div>
            <div><label style={label}>Resident in India</label>
              <select style={input} value={draft.isResident ? 'yes' : 'no'} onChange={e => set('isResident', e.target.value === 'yes')}>
                <option value="yes">Yes</option><option value="no">No</option>
              </select></div>
            <div><label style={label}>Estimated total income (₹)</label>
              <input style={input} type="number" min={0} value={draft.estimatedTotalIncome} onChange={e => set('estimatedTotalIncome', Number(e.target.value))} /></div>
            <div><label style={label}>Estimated tax on it (₹)</label>
              <input style={input} type="number" min={0} value={draft.estimatedTax} onChange={e => set('estimatedTax', Number(e.target.value))} /></div>
            <div><label style={label}>Income covered by declarations (₹)</label>
              <input style={input} type="number" min={0} value={draft.incomeCovered} onChange={e => set('incomeCovered', Number(e.target.value))} /></div>
            <div><label style={label}>Nature of income</label>
              <input style={input} value={draft.incomeNature ?? ''} onChange={e => set('incomeNature', e.target.value || null)} /></div>
            <div><label style={label}>Received on</label>
              <input style={input} type="date" value={draft.receivedOn} onChange={e => set('receivedOn', e.target.value)} /></div>
          </div>

          {assessment && (
            <div style={{ marginTop: '12px', padding: '10px', borderRadius: '6px', border: '1px solid var(--border)', background: 'var(--card-subtle)' }}>
              <strong>{assessment.eligible ? `Eligible: Form ${assessment.form}` : `Not eligible (Form ${assessment.form})`}</strong>
              <span className="muted small"> · {assessment.lawReference} · basic exemption used {inr(assessment.basicExemptionLimit)}</span>
              {assessment.errors.map(e => <div key={e} className="small" style={{ color: 'var(--danger, #dc2626)' }}>✗ {e}</div>)}
              {assessment.warnings.map(w => <div key={w} className="small muted">⚠ {w}</div>)}
            </div>
          )}

          <div style={{ marginTop: '12px', display: 'flex', gap: '8px' }}>
            <button className="ghost" onClick={check} disabled={!draft.clientId}>Check eligibility</button>
            <button onClick={save} disabled={busy || !draft.clientId || !draft.declarantName.trim()}>{busy ? 'Saving…' : 'Accept and allot UIN'}</button>
            <button className="ghost" onClick={() => setShowForm(false)}>Cancel</button>
          </div>
        </div>
      )}

      <div style={{ ...card, padding: 0, overflowX: 'auto' }}>
        <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '13px' }}>
          <thead style={{ background: 'var(--card-subtle)' }}>
            <tr>
              <th style={th}>
                <input type="checkbox" aria-label="Select all unreported"
                  checked={unreported.length > 0 && selected.length === unreported.length}
                  onChange={e => setSelected(e.target.checked ? unreported.map(r => r.id) : [])} />
              </th>
              <th style={th}>UIN</th><th style={th}>Declarant</th><th style={th}>Payer</th>
              <th style={th}>Income covered</th><th style={th}>Received</th><th style={th}>Report by</th><th style={th}>Status</th>
            </tr>
          </thead>
          <tbody>
            {rows.map(r => (
              <tr key={r.id}>
                <td style={td}>
                  {r.status === 'received' && (
                    <input type="checkbox" aria-label={`Select ${r.uin}`} checked={selected.includes(r.id)}
                      onChange={e => setSelected(prev => e.target.checked ? [...prev, r.id] : prev.filter(x => x !== r.id))} />
                  )}
                </td>
                <td style={td}><code>{r.uin}</code><div className="small muted">Form {r.form}</div></td>
                <td style={td}>{r.declarantName}<div className="small muted">{r.declarantPan} · {r.declarantStatus}</div>
                  {r.warnings.map(w => <div key={w} className="small muted">⚠ {w}</div>)}</td>
                <td style={td}>{r.clientName}<div className="small muted">{r.payerTan ?? 'TAN missing'}</div></td>
                <td style={td}>{inr(r.incomeCovered)}<div className="small muted">{r.incomeNature}</div></td>
                <td style={td}>{shortDate(r.receivedOn)}</td>
                <td style={{ ...td, color: r.overdue ? 'var(--danger, #dc2626)' : undefined }}>{shortDate(r.statementDueDate)}{r.overdue ? ' · overdue' : ''}</td>
                <td style={td}>{r.status === 'reported' ? `Reported ${shortDate(r.reportedOn)}` : 'To report'}</td>
              </tr>
            ))}
            {rows.length === 0 && <tr><td style={td} colSpan={8} className="muted">No declarations for {fyLabel(taxYear)} yet.</td></tr>}
          </tbody>
        </table>
      </div>
    </div>
  )
}
