import { createHash } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { expect, test, type Page } from '@playwright/test'
import { addClient, api, gstinFor, openDesk, PASSWORD, randomPan, setFirmPlanViaOps, signUpFirm } from './helpers'

const istDate = (daysAgo = 0) => new Date(Date.now() - daysAgo * 86_400_000).toLocaleDateString('en-CA', { timeZone: 'Asia/Kolkata' })
const istTime = (minutesAgo: number) => new Date(Date.now() - minutesAgo * 60_000 + 5.5 * 3_600_000).toISOString().slice(0, 19).replace('T', ' ')

async function downloaded(page: Page, button: string) {
  const wait = page.waitForEvent('download')
  await page.getByRole('button', { name: button }).first().click()
  const d = await wait
  return { name: d.suggestedFilename(), text: readFileSync(await d.path(), 'utf8') }
}

test('an e-invoice is registered only by the portal response, and its e-way bill by the portal number', async ({ page }) => {
  const firm = await signUpFirm(page)
  await api(page.request, firm, 'POST', '/api/features/einvoicing', { enabled: true })
  const client = await addClient(page.request, firm, 'Kochi Spices Exports Pvt Ltd', { stateCode: '32' })
  const buyer = gstinFor('29', randomPan('C'))

  await openDesk(page, 'einvoicing')
  await page.getByRole('combobox', { name: 'Client', exact: true }).selectOption({ label: 'Kochi Spices Exports Pvt Ltd' })
  await page.getByRole('button', { name: 'New e-invoice' }).click()
  const form = page.getByRole('form', { name: 'E-invoice' })
  await form.getByLabel('Number', { exact: true }).fill('ks/26/0412')
  await form.getByLabel('Date', { exact: true }).fill(istDate(1))
  const seller = form.getByRole('group', { name: 'Seller' })
  expect(await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)).toBeLessThanOrEqual(0) // no sideways scrolling
  await expect(seller.getByLabel('GSTIN')).toHaveValue(client.gstin)
  await seller.getByLabel('Address', { exact: true }).fill('12 MG Road')
  await seller.getByLabel('City or place').fill('Kochi')
  await form.getByRole('button', { name: 'Save draft' }).click()
  await expect(form.getByRole('alert')).toBeVisible() // incomplete: the problems are listed, nothing is saved

  await seller.getByLabel('PIN code').fill('682001')
  const to = form.getByRole('group', { name: 'Buyer' })
  await to.getByLabel('GSTIN').fill(buyer)
  await to.getByLabel('Legal name').fill('Bengaluru Foods Pvt Ltd')
  await to.getByLabel('Address', { exact: true }).fill('4 Brigade Road')
  await to.getByLabel('City or place').fill('Bengaluru')
  await to.getByLabel('PIN code').fill('560001')
  await expect(form.getByLabel('Place of supply')).toHaveValue('29')
  await form.getByLabel('Description, item 1').fill('Black pepper')
  await form.getByLabel('HSN/SAC, item 1').fill('090411')
  await form.getByLabel('Quantity, item 1').fill('100')
  await form.getByLabel('Unit, item 1').selectOption('KGS')
  await form.getByLabel('Unit price, item 1').fill('500')
  await form.getByLabel('GST rate, item 1').selectOption('5')
  await form.getByRole('button', { name: 'Save draft' }).click()
  const row = page.getByRole('row', { name: /KS\/26\/0412.*₹/ }) // the list, not the import result
  await expect(row).toContainText('Draft')
  await expect(row).toContainText('52,500.00')

  await row.getByRole('checkbox').check()
  const file = await downloaded(page, 'Make upload file (1)')
  const doc = (JSON.parse(file.text) as { Version: string; DocDtls: { No: string }; ValDtls: { TotInvVal: number }; Irn?: string }[])[0]
  expect([doc.Version, doc.DocDtls.No, doc.ValDtls.TotInvVal, doc.Irn]).toEqual(['1.1', 'KS/26/0412', 52500, undefined])
  await expect(row).toContainText('Draft')

  // the portal's IRN: SHA-256 of GSTIN, financial year, document type and number
  const [y, m] = istDate(1).split('-').map(Number)
  const start = m >= 4 ? y : y - 1
  const irn = createHash('sha256').update(`${client.gstin}${start}-${String((start + 1) % 100).padStart(2, '0')}INVKS/26/0412`).digest('hex')
  await page.getByRole('button', { name: 'Import portal response' }).click()
  await page.getByLabel('Response text').fill(JSON.stringify([{ AckNo: 112010000002315, AckDt: istTime(5), Irn: irn, Status: 'ACT' }]))
  await page.getByRole('button', { name: 'Import', exact: true }).click()
  await expect(page.getByRole('region', { name: "Import the portal's response" })).toContainText('Recorded')
  await expect(row).toContainText('Registered')

  await row.getByRole('button', { name: 'E-way bill' }).click()
  const bill = page.getByRole('form', { name: 'E-way bill' })
  await expect(bill.getByRole('group', { name: 'To' }).getByLabel('GSTIN')).toHaveValue(buyer)
  await bill.getByLabel('Distance in km').fill('550')
  await bill.getByLabel('Vehicle number').fill('KL07AB1234')
  await bill.getByRole('button', { name: 'Save draft' }).click()
  await expect(row).toContainText('Draft')
  await row.getByRole('button', { name: 'Enter number' }).click()
  const number = page.getByRole('form', { name: /E-way bill number/ })
  await number.getByLabel('E-way bill number').fill('191008688443')
  await number.getByLabel('Generated at').fill(istTime(3).slice(0, 16).replace(' ', 'T'))
  await number.getByRole('button', { name: 'Record' }).click()
  await expect(row).toContainText('191008688443')
  await expect(row).toContainText('Valid until')
})

test('a payment batch needs a second person, then the bank file, then the UTR', async ({ page, browser }) => {
  const firm = await signUpFirm(page)
  const me = await api(page.request, firm, 'GET', '/api/auth/me') as { firmId: string }
  setFirmPlanViaOps(me.firmId, 'GROWTH')
  for (const f of ['banking', 'connected-banking']) await api(page.request, firm, 'POST', `/api/features/${f}`, { enabled: true })
  const client = await addClient(page.request, firm, 'Payout Client Pvt Ltd')
  await api(page.request, firm, 'POST', '/api/bank/accounts', {
    clientId: client.id, accountName: 'Current', bankName: 'HDFC Bank', branchName: 'Fort', accountNumber: '00500000765111',
    ifscCode: 'HDFC0000001', accountType: 'Current', openingBalance: 1000, currency: 'INR',
  })
  const roles = await api(page.request, firm, 'GET', '/api/roles') as { id: string; name: string }[]
  const invite = await api(page.request, firm, 'POST', '/api/invitations', { email: `second-${firm.email}`, roleId: roles.find(r => r.name === 'Partner')!.id }) as { inviteToken: string }

  const payments = async (p: Page) => {
    await openDesk(p, 'banking')
    await p.getByRole('button', { name: 'Payments', exact: true }).click()
    await expect(p.getByRole('heading', { name: 'Payments' })).toBeVisible()
  }
  await payments(page)
  await page.getByRole('button', { name: 'New payment batch' }).click()
  const form = page.getByRole('form', { name: 'New payment batch' })
  await form.getByLabel('Pay from').selectOption({ index: 1 })
  await form.getByLabel('Title').fill('December vendors')
  await form.getByLabel('Beneficiary, payment 1').fill('Alpha Supplies')
  await form.getByLabel('Account number, payment 1').fill('001122334455')
  await form.getByLabel('IFSC, payment 1').fill('WRONG')
  await form.getByLabel('Amount, payment 1').fill('50000')
  await form.getByRole('button', { name: 'Save draft' }).click()
  await expect(form.getByRole('alert')).toContainText('IFSC')
  await form.getByLabel('IFSC, payment 1').fill('ICIC0000001')
  await expect(form).toContainText('less than this batch')
  await form.getByRole('button', { name: 'Save draft' }).click()
  const row = page.getByRole('row', { name: /December vendors/ }).first()
  await row.getByRole('button', { name: 'Send for approval' }).click()
  await expect(row).toContainText('Waiting for approval')

  // the person who prepared it cannot approve it
  await row.getByRole('button', { name: 'Approve' }).click()
  await page.getByLabel('Your CaDesk password').fill(PASSWORD)
  await page.getByRole('form', { name: /^Approve/ }).getByRole('button', { name: 'Approve' }).click()
  await expect(page.getByRole('form', { name: /^Approve/ }).getByRole('alert')).toBeVisible()

  const second = await browser.newContext()
  const other = await second.newPage()
  const joined = await other.request.post('/api/auth/accept-invite', { data: { token: invite.inviteToken, name: 'Second Partner', password: PASSWORD } })
  expect(joined.ok(), await joined.text()).toBeTruthy()
  const { accessToken } = await joined.json() as { accessToken: string }
  await other.request.post('/api/legal/accept', { headers: { Authorization: `Bearer ${accessToken}` }, data: { documents: ['terms', 'privacy', 'dpa'] } })
  await payments(other)
  await other.getByRole('row', { name: /December vendors/ }).first().getByRole('button', { name: 'Approve' }).click()
  const approve = other.getByRole('form', { name: /^Approve/ })
  await approve.getByLabel('Your CaDesk password').fill('849201')
  await approve.getByRole('button', { name: 'Approve' }).click()
  await expect(approve.getByRole('alert')).toContainText('password')
  await approve.getByLabel('Your CaDesk password').fill(PASSWORD)
  await approve.getByRole('button', { name: 'Approve' }).click()
  await expect(other.getByRole('status')).toContainText('approved')
  await second.close()

  await payments(page)
  const file = await downloaded(page, 'Make bank file')
  expect(file.text).toContain('NEFT,00500000765111,Alpha Supplies,001122334455,ICIC0000001,50000.00,')
  await expect(row).toContainText('With the bank')
  await row.getByRole('button', { name: 'Record UTRs' }).click()
  await page.getByLabel('Result for Alpha Supplies').selectOption('paid')
  await page.getByLabel('UTR or reason for Alpha Supplies').fill('ICICN52026123101')
  await page.getByRole('button', { name: 'Record result' }).click()
  await expect(row).toContainText('Bank result recorded')
})
