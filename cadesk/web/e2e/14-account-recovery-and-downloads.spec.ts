import { createHmac } from 'node:crypto'
import { expect, test } from '@playwright/test'
import { api, latestDevEmail, openDesk, PASSWORD, randomPan, setFirmPlanViaOps, signUpFirm, uniq } from './helpers'

function base32Decode(s: string): Buffer {
  const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'
  let bits = 0
  let value = 0
  const out: number[] = []
  for (const ch of s.toUpperCase().replace(/=+$/, '')) {
    const idx = alphabet.indexOf(ch)
    if (idx < 0) continue
    value = (value << 5) | idx
    bits += 5
    if (bits >= 8) {
      out.push((value >> (bits - 8)) & 0xff)
      bits -= 8
    }
  }
  return Buffer.from(out)
}

function totpCode(secretBase32: string): string {
  const secret = base32Decode(secretBase32)
  const step = Math.floor(Date.now() / 1000 / 30)
  const counter = Buffer.alloc(8)
  counter.writeBigUInt64BE(BigInt(step))
  const hmac = createHmac('sha1', secret).update(counter).digest()
  const offset = hmac[hmac.length - 1] & 0x0f
  const binary =
    ((hmac[offset] & 0x7f) << 24) |
    (hmac[offset + 1] << 16) |
    (hmac[offset + 2] << 8) |
    hmac[offset + 3]
  return String(binary % 1_000_000).padStart(6, '0')
}

test('74.1: forgot password -> reset via emailed single-use link -> sign in with new password', async ({ page }) => {
  const firm = await signUpFirm(page, 'Reset Flow Co')

  await openDesk(page, 'today')
  await page.getByRole('button', { name: 'Sign out' }).last().click()
  await expect(page).toHaveURL(/\?auth=signin$/)

  // Unknown email and known email receive the same non-enumerating confirmation message
  await page.getByRole('button', { name: 'Forgot password?' }).click()
  const unknownEmail = `nobody-${uniq()}@example.test`
  await page.getByPlaceholder('name@firm.com').fill(unknownEmail)
  await page.getByRole('button', { name: 'Send reset link' }).click()
  const msgUnknown = (await page.locator('form .ok').textContent())?.trim()
  expect(msgUnknown).toContain('If an account exists for that email')

  // Request reset for the signed-up partner
  await page.getByPlaceholder('name@firm.com').fill(firm.email)
  await page.getByRole('button', { name: 'Send reset link' }).click()
  const msgKnown = (await page.locator('form .ok').textContent())?.trim()
  expect(msgKnown).toBe(msgUnknown)

  const mail = await latestDevEmail(page.request, firm.email, 'reset')
  expect(mail.token).toBeTruthy()

  // Visit the emailed single-use link and set a new password
  const newPass = `Updated-Pass-${uniq()}!`
  await page.goto(`/?reset=${encodeURIComponent(mail.token!)}`)
  await expect(page.getByRole('heading', { name: 'Reset password' })).toBeVisible()
  await page.getByPlaceholder('Choose a password (10+ characters)').fill(newPass)
  await page.getByPlaceholder('Re-enter your new password').fill(newPass)
  await page.getByRole('button', { name: 'Set new password' }).click()
  await expect(page.getByText('Your password has been reset. You can now sign in.')).toBeVisible()

  // Returning to sign-in works with the new password
  await page.getByRole('button', { name: 'Sign in with new password' }).click()
  await expect(page).toHaveURL(/\?auth=signin$/)
  await page.getByPlaceholder('name@firm.com').fill(firm.email)
  await page.locator('input[type="password"]').fill(newPass)
  await page.getByRole('button', { name: 'Sign in to CaDesk' }).click()
  await expect(page.getByRole('heading', { name: /Good (morning|afternoon|evening), Test/ })).toBeVisible()

  // Re-opening the same reset link is refused (single use)
  await page.goto(`/?reset=${encodeURIComponent(mail.token!)}`)
  await page.getByPlaceholder('Choose a password (10+ characters)').fill('Another-Valid-Pass-99!')
  await page.getByPlaceholder('Re-enter your new password').fill('Another-Valid-Pass-99!')
  await page.getByRole('button', { name: 'Set new password' }).click()
  await expect(page.locator('form .error')).toBeVisible()
})

test('74.2: sign up unverified blocks invites & client imports, then email verification unlocks both', async ({ page }) => {
  const firm = await signUpFirm(page, 'Verify Gate Co', { verifyEmail: false })

  // Banner appears with Resend button
  await openDesk(page, 'today')
  await expect(page.getByText(/Verify your email address/)).toBeVisible()
  await page.getByRole('button', { name: 'Resend verification email' }).click()
  await expect(page.getByText('Verification email sent.')).toBeVisible()

  // Inviting team members shows UI prompt and API returns 403
  await openDesk(page, 'users')
  await expect(page.getByText(/Verify your email address first to unlock team invitations/)).toBeVisible()
  await page.getByPlaceholder('Email').fill(`staff-${uniq()}@example.test`)
  await page.getByRole('button', { name: 'Create invite' }).click()
  await expect(page.getByText(/Verify your email address before inviting team members/)).toBeVisible()

  // Bulk client import commit returns 403
  await openDesk(page, 'clients')
  await page.getByRole('button', { name: 'Import from Excel' }).click()
  const csv = `Name,Entity type,PAN,Email\r\nKochi Marine Exports,Company,${randomPan('C')},ap@kochi.example\r\n`
  await page.locator('input[type="file"][accept=".xlsx,.csv"]').setInputFiles({
    name: 'clients.csv',
    mimeType: 'text/csv',
    buffer: Buffer.from(csv),
  })
  await page.getByRole('button', { name: 'Check file' }).click()
  await expect(page.locator('.summary')).toContainText('1 ready')
  await page.getByRole('button', { name: 'Import 1 client' }).click()
  await expect(page.getByText(/Verify your email address before importing clients/)).toBeVisible()

  // Follow the latest verification email link in-browser -> full access unlocked
  const latestVerify = await latestDevEmail(page.request, firm.email, 'verify')
  await page.goto(`/?verify=${encodeURIComponent(latestVerify.token!)}`)
  await expect(page.getByText(/Email address verified/)).toBeVisible()
  await page.getByRole('button', { name: 'Continue to workspace' }).click()
  await expect(page.getByText(/Verify your email address/)).toHaveCount(0)

  // Both team invites and bulk client import now succeed
  await openDesk(page, 'users')
  await page.getByPlaceholder('Email').fill(`verified-staff-${uniq()}@example.test`)
  await page.getByRole('button', { name: 'Create invite' }).click()
  await expect(page.getByRole('button', { name: 'Revoke' })).toHaveCount(1)

  await openDesk(page, 'clients')
  await page.getByRole('button', { name: 'Import from Excel' }).click()
  await page.locator('input[type="file"][accept=".xlsx,.csv"]').setInputFiles({
    name: 'clients.csv',
    mimeType: 'text/csv',
    buffer: Buffer.from(csv),
  })
  await page.getByRole('button', { name: 'Check file' }).click()
  await page.getByRole('button', { name: 'Import 1 client' }).click()
  await expect(page.getByText('Imported 1 client.')).toBeVisible()
})

test('74.4: authenticated HTML/dossier downloads send in-memory bearer token without reading localStorage', async ({ page }) => {
  const firm = await signUpFirm(page, 'Auth Download Co')
  const me = await api(page.request, firm, 'GET', '/api/auth/me') as { firmId: string }
  setFirmPlanViaOps(me.firmId, 'GROWTH')

  // Download 1: AQMM ICAI Statutory Dossier (previously read localStorage.getItem('accessToken'))
  await openDesk(page, 'aqmm')
  const [aqmmReq] = await Promise.all([
    page.waitForRequest(req => req.url().includes('/api/aqmm/dossier') && req.method() === 'GET'),
    page.getByRole('button', { name: /Print ICAI Dossier/ }).click(),
  ])
  expect(aqmmReq.headers()['authorization']).toMatch(/^Bearer .+/)
  await expect(page.getByRole('heading', { name: /AQMM v1\.0 Statutory Dossier/ })).toBeVisible()

  // Download 2: Security Compliance Whitepaper (previously read localStorage.getItem('accessToken'))
  await api(page.request, firm, 'POST', '/api/features/security-compliance', { enabled: true }) // off by default
  await openDesk(page, 'security-compliance')
  const [secReq] = await Promise.all([
    page.waitForRequest(req => req.url().includes('/api/security-compliance/whitepaper') && req.method() === 'GET'),
    page.getByRole('button', { name: /Export Security Whitepaper/ }).click(),
  ])
  expect(secReq.headers()['authorization']).toMatch(/^Bearer .+/)
  await expect(page.getByRole('heading', { name: /Security Compliance Whitepaper/ })).toBeVisible()

  // Confirm no tokens were placed in localStorage (security design: tokens live only in memory + HttpOnly cookie)
  const storedKeys = await page.evaluate(() => ({
    token: localStorage.getItem('token'),
    accessToken: localStorage.getItem('accessToken'),
  }))
  expect(storedKeys.token).toBeNull()
  expect(storedKeys.accessToken).toBeNull()
})

test('74.3: partner resets staff member two-step sign-in from Users page and user receives email notification', async ({ page }) => {
  const firm = await signUpFirm(page, 'MFA UI Reset Co')
  const roles = await api(page.request, firm, 'GET', '/api/roles') as { id: string; name: string }[]
  const staffRole = roles.find(r => r.name === 'Staff')!

  const staffEmail = `staff-mfa-${uniq()}@example.test`
  const inv = await api(page.request, firm, 'POST', '/api/invitations', {
    email: staffEmail,
    name: 'Arjun Staff',
    roleId: staffRole.id,
  }) as { inviteToken: string }

  const acceptRes = await page.request.post('/api/auth/accept-invite', {
    data: { token: inv.inviteToken, name: 'Arjun Staff', password: PASSWORD },
  })
  expect(acceptRes.ok()).toBeTruthy()
  const staffAuth = await acceptRes.json() as { accessToken: string }

  const setupRes = await page.request.post('/api/auth/mfa/setup', {
    headers: { Authorization: `Bearer ${staffAuth.accessToken}` },
  })
  expect(setupRes.ok()).toBeTruthy()
  const setup = await setupRes.json() as { secret: string }

  const enableRes = await page.request.post('/api/auth/mfa/enable', {
    headers: { Authorization: `Bearer ${staffAuth.accessToken}` },
    data: { code: totpCode(setup.secret) },
  })
  expect(enableRes.ok()).toBeTruthy()

  // Re-establish partner session in page browser context
  const partnerLogin = await page.request.post('/api/auth/login', {
    data: { email: firm.email, password: PASSWORD },
  })
  expect(partnerLogin.ok()).toBeTruthy()

  await openDesk(page, 'users')
  const staffRow = page.locator('tr', { hasText: 'Arjun Staff' })
  await expect(staffRow).toContainText('On')
  await staffRow.getByRole('button', { name: 'Reset 2-step' }).click()
  await expect(page.getByText(`Two-step sign-in cleared for Arjun Staff. Email notification sent to ${staffEmail}.`)).toBeVisible()
  await expect(staffRow).toContainText('Off')

  const noticeMail = await latestDevEmail(page.request, staffEmail)
  expect(noticeMail.subject).toContain('Two-step sign-in was reset')
})
