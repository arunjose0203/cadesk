import { expect, test, type Page } from '@playwright/test'
import { addClient, api, openDesk, setFirmPlanViaOps, signUpFirm } from './helpers'

/* CaDesk must not claim an audit result, a mark or a test that nobody has done. */

async function firmOn(page: Page, name: string) {
  const firm = await signUpFirm(page, name)
  const me = await api(page.request, firm, 'GET', '/api/auth/me') as { firmId: string }
  setFirmPlanViaOps(me.firmId, 'ENTERPRISE')
  return { firm, client: await addClient(page.request, firm, 'Claims Test Pvt Ltd') }
}

test('a new secretarial audit starts not reviewed and its certificate is refused', async ({ page }) => {
  const { firm, client } = await firmOn(page, 'SecAudit')
  await api(page.request, firm, 'POST', '/api/secretarial-audit/engagements', {
    clientId: client.id, engagementReference: 'SA-1', title: 'Secretarial audit', financialYear: '2025-26',
    auditPeriodStart: '2025-04-01T00:00:00Z', auditPeriodEnd: '2026-03-31T00:00:00Z', cin: 'U74999KL2018PLC123456',
    companyType: 'ListedPublic', auditorName: 'A. Menon', auditorFirmName: 'Menon and Co', membershipType: 'FCS',
    membershipNumber: '1234', certificateOfPracticeNumber: '5678', peerReviewCertificateNumber: 'PR-1',
  })
  await openDesk(page, 'secretarialaudit')
  const statuses = page.locator('td select').filter({ has: page.locator('option[value="NotReviewed"]') })
  await expect(statuses.first()).toHaveValue('NotReviewed')

  await page.getByRole('button', { name: 'Certify with UDIN' }).click()
  const form = page.locator('form').last()
  await form.getByPlaceholder('e.g. F007766B0009876543').fill('F007766B0009876543')
  await form.getByPlaceholder('CS Alok Singhi, FCS').fill('A. Menon')
  await form.locator('button[type="submit"]').click()
  await expect(page.getByText(/not reviewed/).first()).toBeVisible()

  // a change made on the screen is still there after a reload
  await page.reload()
  await expect(page.locator('.sidebar-footer')).toBeVisible()
  const saved = page.waitForResponse(r => r.url().includes('/checklist') && r.request().method() !== 'GET')
  await statuses.first().selectOption('Complied')
  expect((await saved).ok()).toBeTruthy()
  await page.reload()
  await expect(page.locator('.sidebar-footer')).toBeVisible()
  await expect(statuses.first()).toHaveValue('Complied')
})

test('collecting AQMM evidence gives no marks', async ({ page }) => {
  await firmOn(page, 'Aqmm')
  await openDesk(page, 'aqmm')
  await page.getByRole('button', { name: 'Collect evidence from CaDesk' }).click()
  await expect(page.getByText(/No marks were given/)).toBeVisible()
  await expect(page.getByText('Evidence from CaDesk').first()).toBeVisible()
  await expect(page.getByText('Level 1').first()).toBeVisible()
})

test('a related party deal with no benchmark is shown as not tested', async ({ page }) => {
  const { firm, client } = await firmOn(page, 'Related')
  const party = await api(page.request, firm, 'POST', '/api/related-party/entities', {
    clientId: client.id, name: 'Anand Holdings', pan: 'AAACA1234F', relationshipType: 'KMP', isActive: true,
  }) as { id: string }
  await api(page.request, firm, 'POST', '/api/related-party/transactions', {
    clientId: client.id, relatedPartyId: party.id, financialYear: '2026-27', transactionType: 'PurchaseGoods', transactionDate: '2026-06-01',
    transactionAmount: 500000, isOrdinaryCourseOfBusiness: true, armLengthMethod: 'CUP', benchmarkArmLengthPrice: 0,
  })
  await openDesk(page, 'relatedparty')
  await page.getByRole('button', { name: /Transactions/ }).first().click()
  await expect(page.getByText('Not tested: no benchmark price')).toBeVisible()
})
