import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { addClient, api, openDesk, setFirmPlanViaOps, signUpFirm } from './helpers'

/* Sprint 80.5: WCAG 2.1 A/AA checks on the screens every user passes through, in both themes. Automated checks
   find missing names, labels and contrast; they don't replace a pass with a keyboard and a screen reader. */

async function expectAccessible(page: Page, screen: string) {
  // finish fades first: axe would measure the contrast of half-transparent text
  await page.evaluate(() => Promise.all(document.getAnimations().map(a => a.finished.catch(() => undefined))))
  const { violations } = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
  const found = violations.map(v => `${v.id} (${v.impact}): ${v.nodes.map(n => `${n.target.join(' ')} ${n.any[0]?.message ?? ''}`).join('\n    ')}`)
  expect(found, `${screen}\n${found.join('\n')}`).toEqual([])
}

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`${colorScheme} theme`, () => {
    test.use({ colorScheme })

    test('sign-in', async ({ page }) => {
      await page.goto('/')
      await page.getByRole('button', { name: /sign in/i }).first().click()
      await expect(page.locator('input[type="password"]').first()).toBeVisible()
      await expectAccessible(page, 'Sign in')
    })

    test('Today, Clients and GST returns', async ({ page }) => {
      const firm = await signUpFirm(page)
      await addClient(page.request, firm, 'Kochi Spices Exports Pvt Ltd')
      for (const desk of ['today', 'clients', 'gstr1-export']) {
        await openDesk(page, desk)
        await page.waitForLoadState('networkidle')
        await expectAccessible(page, desk)
      }
      await page.getByRole('tab', { name: 'GSTR-9 (annual)' }).click()
      await expectAccessible(page, 'GSTR-9 (annual)')
    })

    test('E-invoices and Payments', async ({ page }) => {
      const firm = await signUpFirm(page)
      const me = await api(page.request, firm, 'GET', '/api/auth/me') as { firmId: string }
      setFirmPlanViaOps(me.firmId, 'GROWTH')
      for (const f of ['einvoicing', 'banking', 'connected-banking']) {
        await api(page.request, firm, 'POST', `/api/features/${f}`, { enabled: true })
      }
      await addClient(page.request, firm, 'Kochi Spices Exports Pvt Ltd')
      await openDesk(page, 'einvoicing')
      await expect(page.getByRole('heading', { name: 'E-invoices and e-way bills' })).toBeVisible()
      await expectAccessible(page, 'einvoicing')

      await openDesk(page, 'banking')
      await page.getByRole('button', { name: 'Payments', exact: true }).click()
      await expect(page.getByRole('heading', { name: 'Payments' })).toBeVisible()
      await expectAccessible(page, 'payments')
    })
  })
}

test('sign-in works with the keyboard alone', async ({ page }) => {
  const firm = await signUpFirm(page)
  await page.context().clearCookies()
  await page.goto('/')
  await page.getByRole('button', { name: /sign in/i }).first().press('Enter')
  await page.locator('input[type="email"]').first().focus()
  await page.keyboard.type(firm.email)
  await page.keyboard.press('Tab')
  await expect(page.locator('input[type="password"]').first()).toBeFocused()
  await page.keyboard.type('Correct-Horse-42!')
  await page.keyboard.press('Enter')
  await expect(page.locator('.sidebar-footer')).toBeVisible()
})

test('skip link and Ctrl+K command palette work with keyboard on workspace screens', async ({ page }) => {
  await signUpFirm(page)
  await page.goto('/')
  await expect(page.locator('main#main-content')).toBeVisible()

  await page.keyboard.press('Tab')
  const skip = page.getByRole('link', { name: 'Skip to main content' })
  await expect(skip).toBeFocused()
  await page.keyboard.press('Enter')
  await expect(page.locator('main#main-content')).toBeFocused()

  await page.keyboard.press('Control+k')
  const dialog = page.getByRole('dialog', { name: 'Go to a desk' })
  await expect(dialog).toBeVisible()
  await page.keyboard.type('GSTR-1')
  await page.keyboard.press('Enter')
  await expect(page.getByRole('heading', { name: /GST returns/i }).first()).toBeVisible()

  await page.keyboard.press('Control+k')
  await expect(dialog).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(dialog).toBeHidden()
})
