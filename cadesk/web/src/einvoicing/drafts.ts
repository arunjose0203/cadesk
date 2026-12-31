import type { Client, EInvoiceDto, EInvoiceItem, EInvoiceParty, PrepareEInvoiceRequest, PrepareEWayBillRequest } from '../api'

/* Blank documents and small helpers shared by the e-invoice, e-way bill and payment screens. */

export const inr = new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR' })
export const num = { textAlign: 'right' as const }

export const OVERSEAS = '96'

export const emptyParty = (): EInvoiceParty => ({ gstin: '', legalName: '', address1: '', location: '', pincode: 0, stateCode: '' })
export const emptyItem = (): EInvoiceItem => ({ description: '', isService: false, hsnCode: '', quantity: 1, unit: 'NOS', unitPrice: 0, discount: 0, gstRate: 18, cessRate: 0 })

/** Portal times are Indian time whatever this computer is set to. */
export const fromPortalTime = (local: string) => `${local}:00+05:30`
export const showTime = (iso?: string | null) => (iso ? new Date(iso).toLocaleString('en-IN', { timeZone: 'Asia/Kolkata', dateStyle: 'medium', timeStyle: 'short' }) : '')
export const showDate = (iso: string) => new Date(`${iso.slice(0, 10)}T00:00:00Z`).toLocaleDateString('en-IN', { timeZone: 'UTC', dateStyle: 'medium' })

/** Today's date in India. */
export const today = () => new Date().toLocaleDateString('en-CA', { timeZone: 'Asia/Kolkata' })

export const isExport = (t: number) => t === 4 || t === 5

export function blankInvoice(client: Client, seller?: EInvoiceParty): PrepareEInvoiceRequest {
  const gstin = (client.taxIds?.GSTIN ?? '').toUpperCase()
  return {
    clientId: client.id, docType: 1, docNumber: '', docDate: today(), supplyType: 1, reverseCharge: false,
    seller: seller ?? { ...emptyParty(), gstin, stateCode: gstin.slice(0, 2), legalName: client.legalName || client.name },
    buyer: emptyParty(), placeOfSupply: '', items: [emptyItem()], otherCharges: 0, roundOff: 0,
  }
}

export function blankEWayBill(client: Client): PrepareEWayBillRequest {
  const gstin = (client.taxIds?.GSTIN ?? '').toUpperCase()
  return {
    clientId: client.id, supplyType: 1, subSupplyType: 1, docType: 'INV', docNumber: '', docDate: today(),
    from: { ...emptyParty(), gstin, stateCode: gstin.slice(0, 2), legalName: client.legalName || client.name }, to: emptyParty(),
    items: [emptyItem()], otherCharges: 0, distanceKm: 0, transportMode: 1, vehicleType: 1,
  }
}

/** An e-way bill for goods already on an e-invoice. */
export function eWayBillFrom(invoice: EInvoiceDto, d: PrepareEInvoiceRequest): PrepareEWayBillRequest {
  const overseas = d.supplyType === 4 || d.supplyType === 5
  return {
    clientId: d.clientId, eInvoiceId: invoice.id, supplyType: 1, subSupplyType: overseas ? 2 : 1, docType: 'INV', docNumber: d.docNumber, docDate: d.docDate,
    from: d.seller, to: d.buyer, useIgst: overseas || d.supplyType === 2 || d.supplyType === 3 || d.seller.stateCode !== d.placeOfSupply,
    // a supply without payment of tax has no tax on the e-way bill either
    items: d.items.map(i => (d.supplyType === 3 || d.supplyType === 5 ? { ...i, gstRate: 0, cessRate: 0 } : i)),
    otherCharges: Math.max(0, d.otherCharges + d.roundOff), distanceKm: 0, transportMode: 1, vehicleType: 1,
  }
}
