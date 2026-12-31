import { newB2csAmendment, type B2csAmendmentDraft } from './gst/b2csAmendments'
import { GST_RATES, STATE_CODES } from './gst/gstr1'

/* GSTR-1 Table 10. The portal replaces the whole month's total for a state, so the firm enters totals. */
export default function B2csAmendmentsPanel({ rows, homeState, onChange }: {
  rows: B2csAmendmentDraft[]
  homeState: string
  onChange: (rows: B2csAmendmentDraft[]) => void
}) {
  const set = (id: number, patch: Partial<B2csAmendmentDraft>) => onChange(rows.map(r => (r.id === id ? { ...r, ...patch } : r)))
  const add = () => onChange([...rows, newB2csAmendment(Math.max(0, ...rows.map(r => r.id)) + 1, homeState)])
  return (
    <div style={{ marginTop: 24 }}>
      <h3 style={{ marginBottom: 4 }}>Corrections to earlier B2C small sales</h3>
      <p className="small muted" style={{ marginTop: 0, maxWidth: 780 }}>
        Table 10 (B2CSA). Enter the corrected total for the whole month, not the difference. It replaces what was filed for that month and state, so add one line for every rate.
      </p>
      {rows.length > 0 && (
        <table>
          <thead><tr><th>Month filed in</th><th>Place of supply</th><th>Rate</th><th>Corrected taxable value</th><th>Corrected cess</th><th><span className="sr-only">Remove</span></th></tr></thead>
          <tbody>
            {rows.map((r, i) => (
              <tr key={r.id}>
                <td><input type="month" aria-label={`Month filed in, correction ${i + 1}`} value={r.month} onChange={e => set(r.id, { month: e.target.value })} /></td>
                <td>
                  <select aria-label={`Place of supply, correction ${i + 1}`} value={r.pos} onChange={e => set(r.id, { pos: e.target.value })}>
                    {Object.entries(STATE_CODES).map(([c, n]) => <option key={c} value={c}>{c} {n}</option>)}
                  </select>
                </td>
                <td>
                  <select aria-label={`Rate, correction ${i + 1}`} value={r.rate} onChange={e => set(r.id, { rate: e.target.value })}>
                    {GST_RATES.map(n => <option key={n} value={String(n)}>{n}%</option>)}
                  </select>
                </td>
                <td><input type="number" step="0.01" aria-label={`Corrected taxable value, correction ${i + 1}`} value={r.taxable} onChange={e => set(r.id, { taxable: e.target.value })} /></td>
                <td><input type="number" step="0.01" aria-label={`Corrected cess, correction ${i + 1}`} value={r.cess} placeholder="0" onChange={e => set(r.id, { cess: e.target.value })} /></td>
                <td><button className="link" aria-label={`Remove correction ${i + 1}`} onClick={() => onChange(rows.filter(x => x.id !== r.id))}>Remove</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <button className="ghost" style={{ marginTop: 8 }} onClick={add}>Add a correction</button>
    </div>
  )
}
