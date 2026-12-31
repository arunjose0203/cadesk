import { useState } from 'react'
import type { Issue } from './gst/gstr1'
import { parseCsv } from './gst/gstr1'
import type { AnnualEntries } from './gst/gstr9'
import { GSTR9_ENTRY_TABLES, HEAD_LABELS, INWARD_HSN_HEADERS, parseInwardHsn, type EntryTable, type Head } from './gst/gstr9Entries'
import { readXlsxRows } from './gst/xlsx'
import { download } from './gst/vault'

const inr = new Intl.NumberFormat('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
const num = { textAlign: 'right' as const }

function TableSection({ t, entries, onChange }: { t: EntryTable; entries: AnnualEntries; onChange: (e: AnnualEntries) => void }) {
  const heads = [...new Set(t.rows.flatMap(r => r.heads))]
  const filled = t.rows.filter(r => r.heads.some(h => entries.rows[r.code]?.[h])).length
  const set = (code: string, head: Head, raw: string) => {
    const row = { ...entries.rows[code] }
    if (raw === '') delete row[head]
    else row[head] = Number(raw) || 0
    onChange({ ...entries, rows: { ...entries.rows, [code]: row } })
  }
  return (
    <details style={{ borderTop: '1px solid var(--border)', padding: '10px 0' }}>
      <summary style={{ cursor: 'pointer' }}>
        <b>Table {t.table}</b> {t.title} <span className="small muted">{filled ? `${filled} of ${t.rows.length} rows entered` : 'nothing entered'}</span>
      </summary>
      {t.hint && <p className="small muted" style={{ marginBottom: 4 }}>{t.hint}</p>}
      <div style={{ overflowX: 'auto' }}>
        <table>
          <thead><tr><th style={{ width: 90 }}>Row</th><th>Details</th>{heads.map(h => <th key={h} style={num}>{HEAD_LABELS[h]}</th>)}</tr></thead>
          <tbody>
            {t.rows.map(r => (
              <tr key={r.code}>
                <td className="muted">{r.code.replace(/-.*/, '')}</td><td>{r.label}</td>
                {heads.map(h => (
                  <td key={h} style={num}>
                    {r.heads.includes(h) && (
                      <input type="number" min="0" step="0.01" placeholder="0" style={{ width: 112, textAlign: 'right' }}
                        aria-label={`${r.code} ${r.label}, ${HEAD_LABELS[h]}`}
                        value={entries.rows[r.code]?.[h] ?? ''} onChange={e => set(r.code, h, e.target.value)} />
                    )}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </details>
  )
}

/* The GSTR-9 tables that a sales register cannot give, plus the inward HSN summary (Table 18). */
export default function Gstr9EntriesForm({ entries, onChange }: { entries: AnnualEntries; onChange: (e: AnnualEntries) => void }) {
  const [hsnIssues, setHsnIssues] = useState<Issue[]>([])

  const onHsnFile = async (file: File | undefined) => {
    if (!file) return
    try {
      const table = /\.(xlsx|xlsm|xls)$/i.test(file.name) ? await readXlsxRows(await file.arrayBuffer()) : parseCsv(await file.text())
      const parsed = parseInwardHsn(table)
      setHsnIssues(parsed.issues)
      if (!parsed.issues.some(i => i.severity === 'error')) onChange({ ...entries, inwardHsn: parsed.rows })
    } catch (e) {
      setHsnIssues([{ severity: 'error', message: e instanceof Error ? e.message : 'The file could not be read.' }])
    }
  }

  return (
    <div style={{ marginTop: 16 }}>
      <h3 style={{ marginBottom: 4 }}>Figures from GSTR-3B, GSTR-2B and the books</h3>
      <p className="small muted" style={{ marginTop: 0 }}>
        Open a table to enter its figures. They are kept in this browser until you clear them. A table you leave empty is not put in the file, so the portal's own figures stay.
      </p>
      {GSTR9_ENTRY_TABLES.map(t => <TableSection key={t.table} t={t} entries={entries} onChange={onChange} />)}
      <details style={{ borderTop: '1px solid var(--border)', borderBottom: '1px solid var(--border)', padding: '10px 0' }}>
        <summary style={{ cursor: 'pointer' }}>
          <b>Table 18</b> HSN summary of inward supplies <span className="small muted">{entries.inwardHsn.length ? `${entries.inwardHsn.length} rows` : 'optional, nothing uploaded'}</span>
        </summary>
        <div className="row" style={{ margin: '10px 0' }}>
          <label className="button-like" style={{ cursor: 'pointer' }}>
            Upload inward HSN summary (Excel or CSV)
            <input type="file" accept=".xlsx,.xlsm,.xls,.csv,text/csv" className="sr-only" onChange={e => { void onHsnFile(e.target.files?.[0]); e.target.value = '' }} />
          </label>
          <button className="ghost" onClick={() => download('CaDesk-inward-HSN-template.csv', INWARD_HSN_HEADERS.join(',') + '\r\n', 'text/csv;charset=utf-8')}>Download template</button>
          {entries.inwardHsn.length > 0 && <button className="link" onClick={() => onChange({ ...entries, inwardHsn: [] })}>Remove Table 18</button>}
        </div>
        {hsnIssues.map((i, n) => <p key={n} className={`small ${i.severity === 'error' ? 'notice' : 'muted'}`}>{i.row ? `Row ${i.row}: ` : ''}{i.message}</p>)}
        {entries.inwardHsn.length > 0 && (
          <table>
            <thead><tr><th>HSN/SAC</th><th>UQC</th><th style={num}>Quantity</th><th style={num}>Rate</th><th style={num}>Taxable value</th><th style={num}>IGST</th><th style={num}>CGST</th><th style={num}>SGST</th><th style={num}>Cess</th></tr></thead>
            <tbody>
              {entries.inwardHsn.map(h => (
                <tr key={`${h.hsn}|${h.uqc}|${h.rate}`}>
                  <td className="mono">{h.hsn}</td><td>{h.uqc}</td><td style={num}>{h.quantity}</td><td style={num}>{h.rate}%</td><td style={num}>{inr.format(h.txval)}</td>
                  <td style={num}>{inr.format(h.igst)}</td><td style={num}>{inr.format(h.cgst)}</td><td style={num}>{inr.format(h.sgst)}</td><td style={num}>{inr.format(h.cess)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </details>
    </div>
  )
}
