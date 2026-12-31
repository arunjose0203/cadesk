import { readFileSync } from 'node:fs'
import { expect, test } from '@playwright/test'
import { addClient, gstinFor, openDesk, randomPan, signUpFirm } from './helpers'

test('GSTR-1 JSON from a sales register and Table 10 B2CSA corrections', async ({ page }) => {
  const firm = await signUpFirm(page)
  const client = await addClient(page.request, firm, 'Kochi Spices Exports Pvt Ltd', { stateCode: '32' })
  const buyer = gstinFor('32', randomPan('C'))
  const csv = [
    'Document Type,Document Number,Document Date,Customer GSTIN,Customer Name,Place of Supply,Reverse Charge,Invoice Value,Rate,Taxable Value,IGST,CGST,SGST,Cess,HSN/SAC,Description,UQC,Quantity',
    `Invoice,KS/26-27/0412,05-10-2026,${buyer},Kochi Traders,32,N,11800,18,10000,0,900,900,0,090411,Black pepper,KGS,20`,
    'Invoice,KS/26-27/0413,07-10-2026,,Walk-in customer,32,N,1050,5,1000,0,25,25,0,090830,Cardamom,KGS,1',
  ].join('\r\n')

  await openDesk(page, 'gstr1-export')
  await page.locator('select').first().selectOption({ label: `Kochi Spices Exports Pvt Ltd · ${client.gstin}` })
  await page.locator('input[type="month"]').fill('2026-10')
  await page.locator('input[type="file"]').first().setInputFiles({ name: 'sales-oct.csv', mimeType: 'text/csv', buffer: Buffer.from(csv) })
  await expect(page.getByRole('heading', { name: 'GSTR-1 check results' })).toBeVisible()

  await page.getByRole('button', { name: 'Add a correction' }).click()
  await page.getByLabel('Month filed in, correction 1').fill('2026-08')
  await page.getByLabel('Corrected taxable value, correction 1').fill('2500')

  const download = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Download GSTR-1 JSON' }).click()
  const file = await (await download).path()
  const json = JSON.parse(readFileSync(file, 'utf8')) as {
    gstin: string
    fp: string
    b2b?: { ctin: string }[]
    b2cs?: unknown[]
    b2csa?: { omon: string; sply_ty: string; pos: string; itms: { txval: number; camt?: number; samt?: number }[] }[]
  }
  expect(json.gstin).toBe(client.gstin)
  expect(json.fp).toBe('102026')
  expect(json.b2b?.[0].ctin).toBe(buyer)
  expect(json.b2cs?.length).toBe(1)
  expect(json.b2csa?.[0].omon).toBe('082026')
  expect(json.b2csa?.[0].itms[0].txval).toBe(2500)
})

test('GSTR-9 annual JSON includes Tables 4, 5, 17 and entered Tables 6–18', async ({ page }) => {
  const firm = await signUpFirm(page)
  const client = await addClient(page.request, firm, 'Malabar Traders Pvt Ltd', { stateCode: '32' })
  const buyer = gstinFor('32', randomPan('C'))
  const csv = [
    'Document Type,Document Number,Document Date,Customer GSTIN,Customer Name,Place of Supply,Reverse Charge,Invoice Value,Rate,Taxable Value,IGST,CGST,SGST,Cess,HSN/SAC,Description,UQC,Quantity',
    `Invoice,MT/26-27/0001,10-06-2026,${buyer},Kochi Traders,32,N,11800,18,10000,0,900,900,0,090411,Black pepper,KGS,20`,
  ].join('\r\n')

  await openDesk(page, 'gstr1-export')
  await page.getByRole('tab', { name: 'GSTR-9 (annual)' }).click()
  await page.locator('select').first().selectOption({ label: `Malabar Traders Pvt Ltd · ${client.gstin}` })
  await page.locator('select').nth(1).selectOption('2026-27')
  await page.locator('input[type="file"]').first().setInputFiles({ name: 'sales-fy2627.csv', mimeType: 'text/csv', buffer: Buffer.from(csv) })
  await expect(page.getByRole('heading', { name: 'GSTR-9 working, FY 2026-27' })).toBeVisible()

  await page.locator('summary', { hasText: 'Table 6' }).click()
  await page.getByLabel('6B-ip Inward supplies (not import or reverse charge): inputs, CGST').fill('450')
  await page.getByLabel('6B-ip Inward supplies (not import or reverse charge): inputs, SGST').fill('450')

  const download = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Download GSTR-9 JSON' }).click()
  const file = await (await download).path()
  const json = JSON.parse(readFileSync(file, 'utf8')) as {
    gstin: string
    fp: string
    table4?: { b2b?: { txval: number } }
    table6?: { supp_non_rchrg?: { itc_typ: string; camt: number; samt: number }[] }
    table17?: { items: unknown[] }
  }
  expect(json.gstin).toBe(client.gstin)
  expect(json.fp).toBe('032027')
  expect(json.table4?.b2b?.txval).toBe(10000)
  expect(json.table6?.supp_non_rchrg?.[0]).toMatchObject({ itc_typ: 'ip', camt: 450, samt: 450 })
  expect(json.table17?.items.length).toBe(1)
})
