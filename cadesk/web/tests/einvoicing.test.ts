import assert from 'node:assert/strict'
import { test } from 'node:test'
import { blankInvoice, eWayBillFrom, fromPortalTime } from '../src/einvoicing/drafts.ts'
import type { Client, EInvoiceDto } from '../src/api/index.ts'

const client = { id: 'c1', name: 'Kochi Spices', legalName: 'Kochi Spices Pvt Ltd', taxIds: { GSTIN: '32aabck1234m1z5' } } as unknown as Client
const saved = { id: 'e1' } as EInvoiceDto

test('a new e-invoice starts from the client, with no invented number or address', () => {
  const d = blankInvoice(client)
  assert.equal(d.seller.gstin, '32AABCK1234M1Z5')
  assert.equal(d.seller.stateCode, '32')
  assert.equal(d.seller.legalName, 'Kochi Spices Pvt Ltd')
  assert.equal(d.docNumber, '')
  assert.equal(d.seller.address1, '')
})

test('an e-way bill from an e-invoice takes the tax from its place of supply', () => {
  const d = blankInvoice(client)
  assert.equal(eWayBillFrom(saved, { ...d, placeOfSupply: '29' }).useIgst, true)
  assert.equal(eWayBillFrom(saved, { ...d, placeOfSupply: '32' }).useIgst, false)
  assert.equal(eWayBillFrom(saved, { ...d, placeOfSupply: '32', supplyType: 2 }).useIgst, true) // SEZ
})

test('an export without tax has no tax on its e-way bill', () => {
  const e = eWayBillFrom(saved, { ...blankInvoice(client), supplyType: 5, placeOfSupply: '96' })
  assert.equal(e.subSupplyType, 2)
  assert.deepEqual(e.items.map(i => [i.gstRate, i.cessRate]), [[0, 0]])
})

test('portal times are read as Indian time', () => {
  assert.equal(new Date(fromPortalTime('2026-12-30T15:18')).toISOString(), '2026-12-30T09:48:00.000Z')
})
