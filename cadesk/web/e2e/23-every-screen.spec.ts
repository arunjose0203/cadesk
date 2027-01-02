import { expect, test } from '@playwright/test'
import { addClient, api, openDesk, setFirmPlanViaOps, signUpFirm } from './helpers'

/* Opens every screen in the menu. Fails when a page crashes or any of its API calls is refused or breaks. */

const SCREENS = [
  'tasks', 'deadlines', 'clients', 'billing', 'trial-balance', 'tax', 'tds', 'gstr1-export', 'taxaudit', 'mca',
  'advance-tax', 'presumptive', 'tax-notices', 'gst-reconcile', 'gstr9', 'fixed-assets', 'audit-workspace', 'aqmm',
  'caro', 'schedule3', 'branchaudit', 'auditcommittee', 'internalaudit', 'secretarialaudit', 'costaudit',
  'transferpricing', 'antiprofiteering', 'foreignremittance', 'relatedparty', 'engagement', 'dsc', 'payroll', 'reports',
  'portal', 'partner-desk', 'communications', 'audit', 'banking', 'ledger-sync', 'einvoicing', 'tax-litigation',
  'esg-csr', 'uae-tax', 'ibc-cirp', 'practice-health', 'security-compliance', 'users', 'subscriptions', 'settings',
  'security',
]

for (let part = 0; part < 4; part++) {
  test(`every screen opens without an error (${part + 1} of 4)`, async ({ page }) => {
    test.setTimeout(120_000)
    const firm = await signUpFirm(page, 'Screens')
    const me = await api(page.request, firm, 'GET', '/api/auth/me') as { firmId: string }
    setFirmPlanViaOps(me.firmId, 'ENTERPRISE')
    const features = await api(page.request, firm, 'GET', '/api/features') as Record<string, boolean>
    for (const [key, on] of Object.entries(features))
      if (!on) await api(page.request, firm, 'POST', `/api/features/${key}`, { enabled: true })
    await addClient(page.request, firm, 'Every Screen Pvt Ltd')

    const problems: string[] = []
    let screen = ''
    page.on('pageerror', e => problems.push(`${screen}: page error ${e.message}`))
    page.on('response', r => {
      if (r.url().includes('/api/') && r.status() >= 400) problems.push(`${screen}: ${r.status()} ${r.request().method()} ${new URL(r.url()).pathname}`)
    })
    for (const id of SCREENS.filter((_, i) => i % 4 === part)) {
      screen = id
      await openDesk(page, id)
      await page.waitForLoadState('networkidle')
      await expect(page.locator('main').first(), id).not.toBeEmpty()
    }
    expect(problems).toEqual([])
  })
}
