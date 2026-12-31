import { useState, type FormEvent } from 'react'
import { eInvoicingApi, friendlyErrorMessage, type EWayBillDto, type PrepareEWayBillRequest } from '../api'
import { OVERSEAS } from './drafts'
import { Field, ItemsTable, PartyFields, Row, StateSelect } from './fields'

/** Reasons for transport by direction, with the documents the portal allows for each. */
const REASONS: { value: number; label: string; out?: string[]; in?: string[] }[] = [
  { value: 1, label: 'Supply', out: ['INV', 'BIL'], in: ['INV', 'BIL'] },
  { value: 2, label: 'Export', out: ['INV', 'BIL'] },
  { value: 7, label: 'Import', in: ['BOE'] },
  { value: 3, label: 'Job work', out: ['CHL'] },
  { value: 9, label: 'Job work returns', in: ['CHL'] },
  { value: 10, label: 'Sales return', in: ['CHL'] },
  { value: 4, label: 'SKD, CKD or lots', out: ['INV', 'BIL', 'CHL'], in: ['BOE', 'INV', 'BIL', 'CHL'] },
  { value: 8, label: 'Own use', out: ['CHL'], in: ['CHL'] },
  { value: 6, label: 'Exhibition or fair', out: ['CHL'], in: ['CHL'] },
  { value: 5, label: 'Line sales', out: ['CHL'] },
  { value: 11, label: 'Recipient not known', out: ['CHL', 'OTH'] },
  { value: 99, label: 'Others', out: ['CHL', 'OTH'], in: ['CHL', 'OTH'] },
]
const DOCS: Record<string, string> = { INV: 'Tax invoice', BIL: 'Bill of supply', BOE: 'Bill of entry', CHL: 'Delivery challan', OTH: 'Others' }

export default function EWayBillForm({ initial, id, onSaved, onClose }: {
  initial: PrepareEWayBillRequest
  id?: string
  onSaved: (d: EWayBillDto) => void
  onClose: () => void
}) {
  const [r, setR] = useState(initial)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const set = (patch: Partial<PrepareEWayBillRequest>) => setR(x => ({ ...x, ...patch }))
  const side = r.supplyType === 1 ? 'out' : 'in'
  const reasons = REASONS.filter(x => x[side])
  const docs = REASONS.find(x => x.value === r.subSupplyType)?.[side] ?? []

  const setReason = (supplyType: number, subSupplyType: number) => {
    const s = supplyType === 1 ? 'out' : 'in'
    const reason = REASONS.find(x => x.value === subSupplyType && x[s]) ?? REASONS[0]
    const allowed = reason[s]!
    set({
      supplyType, subSupplyType: reason.value, docType: allowed.includes(r.docType) ? r.docType : allowed[0],
      ...(supplyType !== r.supplyType ? { from: r.to, to: r.from } : {}), // the client moves to the other side
    })
  }

  const save = async (e: FormEvent) => {
    e.preventDefault()
    setBusy(true); setError(null)
    try { onSaved(await eInvoicingApi.saveEWayBill(r, id)) }
    catch (err) { setError(friendlyErrorMessage(err)) }
    finally { setBusy(false) }
  }

  return (
    <form className="card" onSubmit={save} aria-label="E-way bill">
      <h2>{id ? `Edit e-way bill for ${initial.docNumber}` : 'New e-way bill'}</h2>
      <Row>
        <Field label="Direction"><select value={r.supplyType} onChange={e => setReason(Number(e.target.value), r.subSupplyType)}><option value={1}>Outward</option><option value={2}>Inward</option></select></Field>
        <Field label="Reason for transport"><select value={r.subSupplyType} onChange={e => setReason(r.supplyType, Number(e.target.value))}>{reasons.map(x => <option key={x.value} value={x.value}>{x.label}</option>)}</select></Field>
        <Field label="Document"><select value={r.docType} onChange={e => set({ docType: e.target.value })}>{docs.map(d => <option key={d} value={d}>{DOCS[d]}</option>)}</select></Field>
        <Field label="Number"><input required maxLength={16} value={r.docNumber} onChange={e => set({ docNumber: e.target.value })} /></Field>
        <Field label="Date"><input required type="date" value={r.docDate} onChange={e => set({ docDate: e.target.value })} /></Field>
      </Row>
      {r.subSupplyType === 99 && <Row><Field label="Describe the reason"><input maxLength={100} value={r.subSupplyDescription ?? ''} onChange={e => set({ subSupplyDescription: e.target.value || null })} /></Field></Row>}
      <PartyFields title="From" party={r.from} overseas={r.supplyType === 2} onChange={from => set({ from })} />
      <PartyFields title="To" party={r.to} overseas={r.supplyType === 1} onChange={to => set({ to })} />
      <Row>
        <Field label="Goods leave from another state (optional)"><StateSelect value={r.dispatchStateCode ?? ''} blank="Same as the From state" onChange={v => set({ dispatchStateCode: v || null })} /></Field>
        <Field label={r.to.stateCode === OVERSEAS ? 'State of the port' : 'Goods go to another state (optional)'}><StateSelect value={r.shipToStateCode ?? ''} blank="Same as the To state" onChange={v => set({ shipToStateCode: v || null })} /></Field>
        <Field label="Tax">
          <select value={r.useIgst == null ? '' : r.useIgst ? 'igst' : 'cgst'} onChange={e => set({ useIgst: e.target.value === '' ? null : e.target.value === 'igst' })}>
            <option value="">By the two states</option><option value="igst">IGST (SEZ, export)</option><option value="cgst">CGST and SGST</option>
          </select>
        </Field>
      </Row>
      <ItemsTable items={r.items} onChange={items => set({ items })} />
      <Row>
        <Field label="Other charges (not taxed)"><input type="number" min="0" step="0.01" value={r.otherCharges || ''} placeholder="0" onChange={e => set({ otherCharges: Number(e.target.value) || 0 })} /></Field>
        <Field label="Distance in km (0: portal works it out)"><input type="number" min="0" max="4000" value={r.distanceKm || ''} placeholder="0" onChange={e => set({ distanceKm: Math.trunc(Number(e.target.value)) || 0 })} /></Field>
        <Field label="Transport by"><select value={r.transportMode} onChange={e => set({ transportMode: Number(e.target.value) })}><option value={1}>Road</option><option value={2}>Rail</option><option value={3}>Air</option><option value={4}>Ship</option></select></Field>
        {r.transportMode === 1 && <Field label="Cargo"><select value={r.vehicleType} onChange={e => set({ vehicleType: Number(e.target.value) })}><option value={1}>Regular</option><option value={2}>Over-dimensional</option></select></Field>}
      </Row>
      <Row>
        <Field label="Vehicle number"><input maxLength={15} value={r.vehicleNumber ?? ''} placeholder="KL07AB1234" onChange={e => set({ vehicleNumber: e.target.value.toUpperCase() || null })} /></Field>
        <Field label="Transporter ID (GSTIN or TRANSIN)"><input maxLength={15} value={r.transporterId ?? ''} onChange={e => set({ transporterId: e.target.value.toUpperCase() || null })} /></Field>
        <Field label="Transporter name"><input maxLength={100} value={r.transporterName ?? ''} onChange={e => set({ transporterName: e.target.value || null })} /></Field>
        <Field label="LR, RR or airway bill number"><input maxLength={15} value={r.transportDocNumber ?? ''} onChange={e => set({ transportDocNumber: e.target.value || null })} /></Field>
        <Field label="Its date"><input type="date" value={r.transportDocDate ?? ''} onChange={e => set({ transportDocDate: e.target.value || null })} /></Field>
      </Row>
      <p className="small muted">Without a vehicle number, give the transporter's ID: the portal then issues Part A and the transporter adds the vehicle.</p>
      {error && <p className="notice small" role="alert">{error}</p>}
      <div className="row">
        <button type="submit" disabled={busy}>{busy ? 'Saving…' : 'Save draft'}</button>
        <button type="button" className="ghost" onClick={onClose}>Close</button>
      </div>
    </form>
  )
}
