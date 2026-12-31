import type { ReactNode } from 'react'
import type { EInvoiceItem, EInvoiceParty } from '../api'
import { emptyItem, inr, num, OVERSEAS } from './drafts'
import { GST_RATES, STATE_CODES, UQC_CODES } from '../gst/gstr1'

/* Fields shared by the e-invoice and e-way bill forms. */

const UNITS = [...UQC_CODES].filter(u => u !== 'NA').sort()
export function Field({ label, children, width }: { label: string; children: ReactNode; width?: number }) {
  return (
    <label className="stack" style={{ gap: 4, minWidth: width ?? 150, flex: '1 1 0' }}>
      <span className="small muted">{label}</span>
      {children}
    </label>
  )
}

export function Row({ children }: { children: ReactNode }) {
  return <div className="row" style={{ gap: 12, alignItems: 'flex-end', flexWrap: 'wrap', marginBottom: 10 }}>{children}</div>
}

export function StateSelect({ value, onChange, overseas, blank = 'Choose…' }: { value: string; onChange: (v: string) => void; overseas?: boolean; blank?: string }) {
  return (
    <select value={value} onChange={e => onChange(e.target.value)}>
      <option value="">{blank}</option>
      {Object.entries(STATE_CODES).map(([c, n]) => <option key={c} value={c}>{c} {n}</option>)}
      {overseas && <option value={OVERSEAS}>96 Other country</option>}
    </select>
  )
}

export function PartyFields({ title, party, onChange, overseas, onGstinDone }: {
  title: string
  party: EInvoiceParty
  onChange: (p: EInvoiceParty) => void
  overseas?: boolean
  /** Called when the GSTIN box is left, to fill in an address used before. */
  onGstinDone?: (gstin: string) => void
}) {
  const set = (patch: Partial<EInvoiceParty>) => onChange({ ...party, ...patch })
  const gstin = (raw: string) => {
    const g = raw.trim().toUpperCase()
    set({ gstin: g, ...(/^\d{2}/.test(g) && STATE_CODES[g.slice(0, 2)] ? { stateCode: g.slice(0, 2) } : {}) })
  }
  return (
    <fieldset style={{ minWidth: 0, border: '1px solid var(--border)', borderRadius: 8, padding: '10px 14px', marginBottom: 14 }}>
      <legend className="small"><b>{title}</b></legend>
      <Row>
        <Field label="GSTIN" width={190}><input value={party.gstin} maxLength={15} onChange={e => gstin(e.target.value)} onBlur={() => onGstinDone?.(party.gstin)} placeholder={overseas ? 'GSTIN, or URP' : ''} /></Field>
        <Field label="Legal name" width={240}><input value={party.legalName} maxLength={100} onChange={e => set({ legalName: e.target.value })} /></Field>
        <Field label="Trade name (optional)"><input value={party.tradeName ?? ''} maxLength={100} onChange={e => set({ tradeName: e.target.value || null })} /></Field>
      </Row>
      <Row>
        <Field label="Address" width={240}><input value={party.address1} maxLength={100} onChange={e => set({ address1: e.target.value })} /></Field>
        <Field label="Address line 2 (optional)"><input value={party.address2 ?? ''} maxLength={100} onChange={e => set({ address2: e.target.value || null })} /></Field>
        <Field label="City or place"><input value={party.location} maxLength={50} onChange={e => set({ location: e.target.value })} /></Field>
        <Field label="State"><StateSelect value={party.stateCode} overseas={overseas} onChange={v => set(v === OVERSEAS ? { stateCode: v, pincode: 999999, gstin: 'URP' } : { stateCode: v })} /></Field>
        <Field label="PIN code" width={100}><input inputMode="numeric" maxLength={6} value={party.pincode || ''} onChange={e => set({ pincode: Number(e.target.value.replace(/\D/g, '')) || 0 })} /></Field>
      </Row>
    </fieldset>
  )
}

export function ItemsTable({ items, onChange }: { items: EInvoiceItem[]; onChange: (items: EInvoiceItem[]) => void }) {
  const set = (i: number, patch: Partial<EInvoiceItem>) => onChange(items.map((x, n) => (n === i ? { ...x, ...patch } : x)))
  const taxable = items.reduce((n, i) => n + i.quantity * i.unitPrice - i.discount, 0)
  const number = (i: number, key: 'quantity' | 'unitPrice' | 'discount' | 'cessRate', label: string, width: number) => (
    <input type="number" min="0" step="any" style={{ width, textAlign: 'right' }} aria-label={`${label}, item ${i + 1}`} value={items[i][key] || ''} placeholder="0"
      onChange={e => set(i, { [key]: Number(e.target.value) || 0 })} />
  )
  return (
    <>
      <div style={{ position: 'relative', overflowX: 'auto' }}>
        <table>
          <thead><tr><th>Description</th><th>HSN/SAC</th><th style={num}>Quantity</th><th>Unit</th><th style={num}>Unit price</th><th style={num}>Discount</th><th>GST</th><th style={num}>Cess %</th><th style={num}>Taxable value</th><th><span className="sr-only">Remove</span></th></tr></thead>
          <tbody>
            {items.map((x, i) => (
              <tr key={i}>
                <td><input aria-label={`Description, item ${i + 1}`} value={x.description} onChange={e => set(i, { description: e.target.value })} style={{ minWidth: 180 }} /></td>
                <td><input aria-label={`HSN/SAC, item ${i + 1}`} inputMode="numeric" maxLength={8} style={{ width: 100 }} value={x.hsnCode}
                  onChange={e => { const hsnCode = e.target.value.replace(/\D/g, ''); set(i, { hsnCode, isService: hsnCode.startsWith('99') }) }} /></td>
                <td>{number(i, 'quantity', 'Quantity', 90)}</td>
                <td>
                  <select aria-label={`Unit, item ${i + 1}`} value={x.unit ?? ''} disabled={x.isService} onChange={e => set(i, { unit: e.target.value })}>
                    {UNITS.map(u => <option key={u}>{u}</option>)}
                  </select>
                </td>
                <td>{number(i, 'unitPrice', 'Unit price', 110)}</td>
                <td>{number(i, 'discount', 'Discount', 90)}</td>
                <td>
                  <select aria-label={`GST rate, item ${i + 1}`} value={x.gstRate} onChange={e => set(i, { gstRate: Number(e.target.value) })}>
                    {GST_RATES.map(r => <option key={r} value={r}>{r}%</option>)}
                  </select>
                </td>
                <td>{number(i, 'cessRate', 'Cess rate', 70)}</td>
                <td style={num}>{inr.format(x.quantity * x.unitPrice - x.discount)}</td>
                <td>{items.length > 1 && <button type="button" className="link" aria-label={`Remove item ${i + 1}`} onClick={() => onChange(items.filter((_, n) => n !== i))}>Remove</button>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="row spread" style={{ margin: '8px 0 14px' }}>
        <button type="button" className="ghost" onClick={() => onChange([...items, emptyItem()])}>Add an item</button>
        <span className="small">Taxable value <b>{inr.format(taxable)}</b>. Tax is added when you save.</span>
      </div>
    </>
  )
}
