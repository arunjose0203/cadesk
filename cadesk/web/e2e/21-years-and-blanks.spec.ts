import { expect, test, type Page } from '@playwright/test'
import { addClient, api, openDesk, setFirmPlanViaOps, signUpFirm } from './helpers'

/* Year lists follow the calendar, missing years are asked for, and empty screens show a dash instead of a score. */

const now = new Date()
const start = now.getMonth() >= 3 ? now.getFullYear() : now.getFullYear() - 1
const fy = (back = 0) => `${start - back}-${String((start - back + 1) % 100).padStart(2, '0')}`

async function firmOn(page: Page, name: string) {
  const firm = await signUpFirm(page, name)
  const me = await api(page.request, firm, 'GET', '/api/auth/me') as { firmId: string }
  setFirmPlanViaOps(me.firmId, 'ENTERPRISE')
  await api(page.request, firm, 'POST', '/api/features/tax-copilot', { enabled: true })
  return { firm, client: await addClient(page.request, firm, 'Year Test Pvt Ltd') }
}

/** The first list on the page that holds the current year. */
const yearList = (page: Page) => page.locator('select').filter({ has: page.locator(`option[value="${fy()}"]`) }).first()

test('each desk offers the current year and opens on the right one', async ({ page }) => {
  await firmOn(page, 'Years')
  const desks: [string, number][] = [
    ['advance-tax', 0], ['fixed-assets', 0], ['relatedparty', 0], ['internalaudit', 0], ['antiprofiteering', 0], ['foreignremittance', 0],
    ['trial-balance', 1], ['caro', 1], ['schedule3', 1], ['gstr9', 1], ['costaudit', 1], ['auditcommittee', 1], ['branchaudit', 1],
  ]
  for (const [desk, back] of desks) {
    await openDesk(page, desk)
    await expect(yearList(page), desk).toHaveValue(fy(back))
  }
})

test('a screen with nothing recorded shows a dash, not 100%', async ({ page }) => {
  await firmOn(page, 'Blanks')
  for (const [desk, label] of [
    ['secretarialaudit', 'Compliance Index'], ['costaudit', /CRA-1/], ['relatedparty', "Arm's Length Compliance"],
    ['communications', 'Delivery Success Rate'], ['fixed-assets', 'Physical Verification'],
  ] as const) {
    await openDesk(page, desk)
    await expect(page.getByText(label).first(), desk).toBeVisible()
    await page.waitForLoadState('networkidle')
    await expect(page.getByText('–', { exact: true }).first(), desk).toBeVisible()
    await expect(page.getByText(/^100(\.0)?%$/), desk).toHaveCount(0)
  }
})

test('new assets are numbered one after another', async ({ page }) => {
  const { firm, client } = await firmOn(page, 'Assets')
  await openDesk(page, 'fixed-assets')
  const year = now.getFullYear()
  const open = page.getByRole('button', { name: /Register Fixed Asset/ }).first()
  const tag = page.getByPlaceholder('e.g. FA-2024-001')
  await open.click()
  await expect(tag).toHaveValue(`FA-${year}-001`)
  await api(page.request, firm, 'POST', '/api/fixed-assets', {
    clientId: client.id, assetTag: `FA-${year}-001`, name: 'Lathe', assetClass: 'PlantAndMachinery', purchaseDate: '2026-05-01',
    capitalizationDate: '2026-05-01', purchaseCost: 100000, usefulLifeYears: 10, companyDepreciationMethod: 'SLM',
    shiftType: 'SingleShift', incomeTaxBlockRatePercent: 15,
  })
  await page.reload()
  await expect(page.locator('.sidebar-footer')).toBeVisible()
  await open.click()
  await expect(tag).toHaveValue(`FA-${year}-002`)
})

test('a Form 16A file with no year asks for the year', async ({ page }) => {
  await firmOn(page, 'Form16')
  await openDesk(page, 'tds')
  await page.getByRole('button', { name: /Form 16/ }).first().click()
  await page.locator('textarea').first().fill(
    'Quarter,Deductee PAN,Deductee Name,Section,Payment Date,Amount Paid,TDS Amount\nQ1,AAACP1234D,Kochi Contractors,194C_company,2026-05-15,250000,5000')
  await page.getByRole('button', { name: 'Preview Import' }).click()
  await expect(page.getByText(/does not say which year it is for/).first()).toBeVisible()
  await expect(page.getByRole('button', { name: 'Commit to TDS Register' })).toBeDisabled()
  await page.getByLabel('Year (when omitted)').selectOption(fy(1))
  await page.getByRole('button', { name: 'Preview Import' }).click()
  await expect(page.getByRole('button', { name: 'Commit to TDS Register' })).toBeEnabled()
})

test('a notice with no year cannot be registered until the year is chosen', async ({ page }) => {
  const { client } = await firmOn(page, 'Notice')
  await openDesk(page, 'tax-notices')
  await page.getByRole('button', { name: /CA Copilot/ }).first().click()
  await page.locator('textarea').first().fill(
    `INCOME TAX DEPARTMENT\nNotice under section 142(1) of the Income-tax Act, 1961\nPAN: ${client.pan}\nYou are required to furnish the details.`)
  await page.getByRole('button', { name: /Analyze Notice/ }).first().click()
  const year = page.getByLabel('Financial year of the notice')
  await expect(year).toHaveValue('')
  await page.locator('select').filter({ has: page.locator(`option[value="${client.id}"]`) }).first().selectOption(client.id)
  const launch = page.getByRole('button', { name: /Launch Legal Reply Drafter/ }).first()
  await launch.click()
  await expect(page.getByText(/does not say which year it is for/)).toBeVisible()
  await year.selectOption(fy(2))
  const [res] = await Promise.all([
    page.waitForResponse(r => r.url().endsWith('/api/tax-notices') && r.request().method() === 'POST'),
    launch.click(),
  ])
  expect((await res.json() as { financialYear: string }).financialYear).toBe(fy(2))
})
