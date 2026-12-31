import { useState, type FormEvent } from 'react'
import { E_INVOICE_DOC_TYPES, E_INVOICE_SUPPLY_TYPES, eInvoicingApi, friendlyErrorMessage, type EInvoiceDto, type PrepareEInvoiceRequest } from '../api'
import { emptyParty, isExport, OVERSEAS, today } from './drafts'
import { Field, ItemsTable, PartyFields, Row, StateSelect } from './fields'

export default function EInvoiceForm({ initial, id, earlier, onSaved, onClose }: {
  initial: PrepareEInvoiceRequest
  id?: string
  /** Earlier documents of the client, to reuse a buyer's address. */
  earlier: EInvoiceDto[]
  onSaved: (d: EInvoiceDto) => void
  onClose: () => void
}) {
  const [r, setR] = useState(initial)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const set = (patch: Partial<PrepareEInvoiceRequest>) => setR(x => ({ ...x, ...patch }))

  const setSupply = (supplyType: number) => set(isExport(supplyType)
    ? { supplyType, placeOfSupply: OVERSEAS, buyer: { ...r.buyer, gstin: 'URP', stateCode: OVERSEAS, pincode: 999999 }, export: r.export ?? {} }
    : { supplyType, export: null, ...(r.placeOfSupply === OVERSEAS ? { placeOfSupply: '', buyer: emptyParty() } : {}) })

  const reuseBuyer = async (gstin: string) => {
    if (gstin.length !== 15 || r.buyer.address1) return
    const match = earlier.find(e => e.recipientGstin === gstin && e.hasDetails && e.id !== id)
    if (!match) return
    const d = await eInvoicingApi.getInvoiceDetails(match.id).catch(() => null)
    if (d) setR(x => (x.buyer.gstin === gstin && !x.buyer.address1 ? { ...x, buyer: d.buyer, placeOfSupply: x.placeOfSupply || d.placeOfSupply } : x))
  }

  const save = async (e: FormEvent) => {
    e.preventDefault()
    setBusy(true); setError(null)
    try { onSaved(await eInvoicingApi.saveInvoice(r, id)) }
    catch (err) { setError(friendlyErrorMessage(err)) }
    finally { setBusy(false) }
  }

  return (
    <form className="card" onSubmit={save} aria-label="E-invoice">
      <h2>{id ? `Edit ${initial.docNumber}` : 'New e-invoice'}</h2>
      <Row>
        <Field label="Document"><select value={r.docType} onChange={e => set({ docType: Number(e.target.value) })}>{Object.entries(E_INVOICE_DOC_TYPES).map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></Field>
        <Field label="Number"><input required maxLength={16} value={r.docNumber} onChange={e => set({ docNumber: e.target.value.toUpperCase() })} /></Field>
        <Field label="Date"><input required type="date" value={r.docDate} onChange={e => set({ docDate: e.target.value })} /></Field>
        <Field label="Supply"><select value={r.supplyType} onChange={e => setSupply(Number(e.target.value))}>{Object.entries(E_INVOICE_SUPPLY_TYPES).map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></Field>
        <Field label="Place of supply"><StateSelect value={r.placeOfSupply} overseas={isExport(r.supplyType)} onChange={v => set({ placeOfSupply: v })} /></Field>
      </Row>
      {r.docType !== 1 && (
        <Row>
          <Field label="Original invoice number"><input maxLength={16} value={r.originalDocNumber ?? ''} onChange={e => set({ originalDocNumber: e.target.value.toUpperCase() || null })} /></Field>
          <Field label="Original invoice date"><input type="date" value={r.originalDocDate ?? ''} onChange={e => set({ originalDocDate: e.target.value || null })} /></Field>
        </Row>
      )}
      <PartyFields title="Seller" party={r.seller} onChange={seller => set({ seller })} />
      <PartyFields title="Buyer" party={r.buyer} overseas={isExport(r.supplyType)} onGstinDone={g => void reuseBuyer(g)}
        onChange={buyer => set({ buyer, ...(buyer.stateCode !== r.buyer.stateCode && (!r.placeOfSupply || r.placeOfSupply === r.buyer.stateCode) ? { placeOfSupply: buyer.stateCode } : {}) })} />
      {isExport(r.supplyType) && (
        <Row>
          <Field label="Shipping bill number (optional)"><input maxLength={20} value={r.export?.shippingBillNumber ?? ''} onChange={e => set({ export: { ...r.export, shippingBillNumber: e.target.value || null } })} /></Field>
          <Field label="Shipping bill date"><input type="date" value={r.export?.shippingBillDate ?? ''} onChange={e => set({ export: { ...r.export, shippingBillDate: e.target.value || null } })} /></Field>
          <Field label="Port code"><input maxLength={10} value={r.export?.portCode ?? ''} placeholder="INCOK1" onChange={e => set({ export: { ...r.export, portCode: e.target.value.toUpperCase() || null } })} /></Field>
          <Field label="Currency"><input maxLength={3} value={r.export?.currencyCode ?? ''} placeholder="USD" onChange={e => set({ export: { ...r.export, currencyCode: e.target.value.toUpperCase() || null } })} /></Field>
          <Field label="Country code"><input maxLength={2} value={r.export?.countryCode ?? ''} placeholder="AE" onChange={e => set({ export: { ...r.export, countryCode: e.target.value.toUpperCase() || null } })} /></Field>
        </Row>
      )}
      <ItemsTable items={r.items} onChange={items => set({ items })} />
      <Row>
        <Field label="Other charges (not taxed)"><input type="number" min="0" step="0.01" value={r.otherCharges || ''} placeholder="0" onChange={e => set({ otherCharges: Number(e.target.value) || 0 })} /></Field>
        <Field label="Round-off (+ or −)"><input type="number" step="0.01" value={r.roundOff || ''} placeholder="0" onChange={e => set({ roundOff: Number(e.target.value) || 0 })} /></Field>
        <label className="row" style={{ gap: 8, paddingBottom: 8, flex: '2 1 0' }}>
          <input type="checkbox" checked={r.reverseCharge} onChange={e => set({ reverseCharge: e.target.checked })} />
          <span className="small">The buyer pays the tax (reverse charge)</span>
        </label>
      </Row>
      {r.docDate && Date.parse(today()) - Date.parse(r.docDate) > 30 * 86_400_000 && (
        <p className="notice small">This document is more than 30 days old. The portal refuses it if the seller's turnover is ₹10 crore or more.</p>
      )}
      {error && <p className="notice small" role="alert">{error}</p>}
      <div className="row">
        <button type="submit" disabled={busy}>{busy ? 'Saving…' : 'Save draft'}</button>
        <button type="button" className="ghost" onClick={onClose}>Close</button>
      </div>
    </form>
  )
}
