import { expect, test } from '@playwright/test'
import { PASSWORD, uniq } from './helpers'

test('landing tour covers 6 moats, resets on reopen, and test drive opens interactive sandbox', async ({ page }) => {
  await page.goto('/')
  await expect(page.getByText('Save ~17% · 2 Months Free')).toBeVisible()

  await page.getByRole('button', { name: /Interactive Tour/ }).click()
  await expect(page.getByText('Moat 1: Universal Trial Balance Importer')).toBeVisible()
  await page.getByRole('button', { name: 'Next Moat →' }).click()
  await page.getByRole('button', { name: 'Next Moat →' }).click()
  await page.getByRole('button', { name: 'Next Moat →' }).click()
  await expect(page.getByText('Moat 4: SA 230 Digital Workpaper Dossier')).toBeVisible()
  await page.getByRole('button', { name: 'Close' }).click()

  // Reopening resets back to step 1
  await page.getByRole('button', { name: /Interactive Tour/ }).click()
  await expect(page.getByText('Moat 1: Universal Trial Balance Importer')).toBeVisible()
  await page.getByRole('button', { name: 'Close' }).click()

  // 3-Minute Interactive Test Drive opens the hands-on sandbox modal
  await page.getByRole('button', { name: /3-Minute Interactive Test Drive/ }).click()
  await expect(page.getByText('3-Minute Interactive Test Drive (No Sign-Up Needed)')).toBeVisible()
  await page.getByRole('button', { name: '2. Sec 40A(3) Cash Forensics' }).click()
  await expect(page.getByText('Quantified Disallowance Fed into Form 3CD:')).toBeVisible()
  await page.getByRole('button', { name: 'Close Sandbox' }).click()
})

test('a partner creates a firm via the unified wizard, validates inputs, signs out and signs in again', async ({ page }) => {
  const id = uniq()
  const email = `e2e-${id}@example.test`
  await page.goto('/#pricing')
  await page.getByRole('button', { name: 'Sign In', exact: true }).click()
  await expect(page).toHaveURL(/\?auth=signin$/)
  await page.getByRole('button', { name: 'Create a firm' }).click()
  await expect(page).toHaveURL(/\?trial=1$/)

  // Step 1 heading must be legible (not dark text on dark header) & state must not be pre-filled
  const stepHeading = page.getByRole('heading', { name: /Step 1 of 3:/ })
  await expect(stepHeading).toBeVisible()
  await expect(stepHeading).toHaveCSS('color', 'rgb(255, 255, 255)')
  await expect(page.locator('#wizard-state')).toHaveValue('')

  // Invalid Step 1 fields are blocked with clear inline messages
  await page.locator('#wizard-firm-name').fill(`E2E ${id}`.slice(0, 20))
  await page.locator('#wizard-frn').fill('abc')
  await page.locator('#wizard-pan').fill('123')
  await page.getByRole('button', { name: /Next: Partner Identity/ }).click()
  await expect(page.getByText('FRN must be 6 digits followed by W, N, S, E, or C (e.g. 104523W).', { exact: true })).toBeVisible()

  // Valid Step 1 proceeds to Step 2
  await page.locator('#wizard-frn').fill('104523W')
  await page.locator('#wizard-pan').fill('AAAFR1234A')
  await page.getByRole('button', { name: /Next: Partner Identity/ }).click()

  // Invalid Step 2 fields are blocked with clear inline messages
  await page.locator('#wizard-partner-name').fill('Test Partner')
  await page.locator('#wizard-membership-no').fill('12')
  await page.locator('#wizard-email').fill('notanemail')
  await page.locator('#wizard-password').fill('a')
  await page.getByRole('button', { name: /Next: Practice Customization/ }).click()
  await expect(page.getByText('Membership number must be exactly 6 digits (e.g. 054321).', { exact: true })).toBeVisible()
  await expect(page.getByText('Enter a valid email address (e.g. partner@firm.in).', { exact: true })).toBeVisible()
  await expect(page.getByText('Password must be at least 10 characters.', { exact: true })).toBeVisible()

  // Valid Step 2 proceeds to Step 3
  await page.locator('#wizard-membership-no').fill('054321')
  await page.locator('#wizard-email').fill(email)
  await page.locator('#wizard-password').fill(PASSWORD)
  await page.getByRole('button', { name: /Next: Practice Customization/ }).click()

  // the terms must be accepted before the firm can be created
  const create = page.getByRole('button', { name: /Launch My 14-Day Free Trial/ })
  await expect(create).toBeDisabled()
  await page.locator('.legal-signup-check input').check()
  await create.click()

  // the sign-up checkbox counts as acceptance: no second prompt
  await expect(page.getByRole('heading', { name: /Good (morning|afternoon|evening), Test/ })).toBeVisible()
  await expect(page.locator('.legal-gate')).toHaveCount(0)

  await page.getByRole('button', { name: 'Sign out' }).last().click()
  await expect(page).toHaveURL(/\?auth=signin$/)
  await page.getByPlaceholder('name@firm.com').fill(email)
  await page.locator('input[type="password"]').fill(PASSWORD)
  await page.getByRole('button', { name: 'Sign in to CaDesk' }).click()
  await expect(page.getByRole('heading', { name: /Good (morning|afternoon|evening), Test/ })).toBeVisible()
})

test('a wrong password is refused and browser back/refresh keep sign-in URL', async ({ page }) => {
  await page.goto('/#pricing')
  await page.getByRole('button', { name: 'Sign In', exact: true }).click()
  await expect(page).toHaveURL(/\?auth=signin$/)
  await page.reload()
  await expect(page).toHaveURL(/\?auth=signin$/)
  await page.getByPlaceholder('name@firm.com').fill(`nobody-${uniq()}@example.test`)
  await page.locator('input[type="password"]').fill('not-the-password-1')
  await page.getByRole('button', { name: 'Sign in to CaDesk' }).click()
  await expect(page.locator('form .error')).toBeVisible()
  await page.goBack()
  await expect(page).toHaveURL(/\/#pricing$/)
})
