import { expect, test } from '@playwright/test'
import { api, openDesk, signUpFirm } from './helpers'

/* The security scores must come from checks and partner records, never from numbers built into the page. */

// the service worker would fetch around the simulated failure
test.use({ serviceWorkers: 'block' })

test('a new firm sees that nothing is reviewed yet, and the check fills in only what it can check', async ({ page }) => {
  const firm = await signUpFirm(page, 'Sec Scores')
  await api(page.request, firm, 'POST', '/api/features/security-compliance', { enabled: true })
  await openDesk(page, 'security-compliance')
  await expect(page.getByText('0 of 18 controls met · 0 partly met · 18 not reviewed')).toBeVisible()
  await expect(page.getByText('Last checked: not yet')).toBeVisible()
  await expect(page.getByText('96%')).toHaveCount(0)

  await page.getByRole('button', { name: /Run Automatic Checks/ }).click()
  await expect(page.getByText(/0 of 1 active users have two-step sign-in on/).first()).toBeVisible()
  await expect(page.getByText(/of 18 controls met · 0 partly met/)).not.toContainText('0 of 18 controls met')
})

test('when the scores cannot be loaded, none are shown', async ({ page }) => {
  const firm = await signUpFirm(page, 'Sec Down')
  await api(page.request, firm, 'POST', '/api/features/security-compliance', { enabled: true })
  await page.route('**/api/security-compliance/assessment*', r => r.fulfill({ status: 500, json: { title: 'Down' } }))
  await openDesk(page, 'security-compliance')
  await expect(page.getByText('Scores could not be loaded')).toBeVisible()
  await expect(page.getByText(/\d+%/)).toHaveCount(0)
})

test('the screen opens on the current year, and an earlier year keeps its own records', async ({ page }) => {
  const firm = await signUpFirm(page, 'Sec Years')
  await api(page.request, firm, 'POST', '/api/features/security-compliance', { enabled: true })
  await openDesk(page, 'security-compliance')
  const year = page.getByLabel('Assessment year')
  const now = new Date()
  const start = now.getMonth() >= 3 ? now.getFullYear() : now.getFullYear() - 1
  await expect(year).toHaveValue(`${start}-${String((start + 1) % 100).padStart(2, '0')}`)
  await page.getByRole('button', { name: /Run Automatic Checks/ }).click()
  await expect(page.getByText('Last checked: not yet')).toHaveCount(0)

  await year.selectOption('2024-25')
  await expect(page.getByText('0 of 18 controls met · 0 partly met · 18 not reviewed')).toBeVisible()
  await expect(page.getByText('Last checked: not yet')).toBeVisible()
})
