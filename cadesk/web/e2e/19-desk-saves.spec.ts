import { expect, test, type Locator, type Page } from '@playwright/test'
import { addClient, api, openDesk, PASSWORD, setFirmPlanViaOps, signUpFirm } from './helpers'

/* One real save on each desk whose form sends choices by name. The server used to refuse all of them with
   "The request could not be read". */

/** Fills what the form still needs: first real option in each empty list, and a plain value in each empty required box. */
async function fillRequired(form: Locator) {
  for (const select of await form.locator('select').all()) {
    if (!await select.isEnabled() || await select.inputValue()) continue
    const values = await select.locator('option').evaluateAll(os => os.map(o => (o as HTMLOptionElement).value))
    const first = values.find(Boolean)
    if (first) await select.selectOption(first)
  }
  for (const box of await form.locator('input[required], textarea[required]').all()) {
    const type = await box.getAttribute('type')
    const value = await box.inputValue()
    if (value && !(type === 'number' && Number(value) === 0)) continue
    await box.fill(type === 'number' ? await box.getAttribute('max') ?? '1000' : type === 'date' ? '2026-06-15' : 'Test entry')
  }
}

/** Submits the form and checks that the server stored it. */
async function save(page: Page, url: string, submit: Locator) {
  const [res] = await Promise.all([
    page.waitForResponse(r => new URL(r.url()).pathname === url && r.request().method() === 'POST', { timeout: 15_000 }),
    submit.click(),
  ])
  expect(res.status(), `${url}: ${await res.text()}`).toBeLessThan(300)
  return res.json()
}

/** The label must not be the same colour as the button behind it. */
async function expectReadable(b: Locator) {
  const { color, background } = await b.evaluate(el => {
    const s = getComputedStyle(el)
    return { color: s.color, background: s.backgroundColor }
  })
  expect(color).not.toBe(background)
}

const button = (scope: Page | Locator, name: string | RegExp) => scope.getByRole('button', { name }).first()

/** Opens a form with one button, fills it, saves it with another. */
async function saveForm(page: Page, open: string | RegExp, submit: string | RegExp, url: string, more?: (form: Locator) => Promise<void>) {
  await button(page, open).click()
  const form = page.locator('form').filter({ has: page.getByRole('button', { name: submit }) }).last()
  await more?.(form)
  await fillRequired(form)
  return save(page, url, form.getByRole('button', { name: submit }))
}

async function start(page: Page, desk: string) {
  const firm = await signUpFirm(page, 'Desk saves')
  const me = await api(page.request, firm, 'GET', '/api/auth/me') as { firmId: string }
  setFirmPlanViaOps(me.firmId, 'ENTERPRISE')
  // some desks are off until a partner switches them on
  for (const key of ['tax-copilot', 'tax-litigation', 'uae-tax', 'ibc-cirp', 'esg-csr', 'practice-health', 'ledger-sync']) {
    await api(page.request, firm, 'POST', `/api/features/${key}`, { enabled: true })
  }
  const client = await addClient(page.request, firm, 'Save Test Pvt Ltd')
  await openDesk(page, desk)
  await page.waitForLoadState('networkidle')
  return { firm, client }
}

test('advance tax: a plan saves with its regime', async ({ page }) => {
  await start(page, 'advance-tax')
  const saved = await saveForm(page, /New Advance Tax Plan/, /Generate Plan/, '/api/advance-tax/plans', async form => {
    await form.locator('select').filter({ has: page.locator('option[value="OldRegime"]') }).selectOption('OldRegime')
  })
  expect(saved.regime).toBe('OldRegime')
})

test('fixed assets: an asset saves with its class', async ({ page }) => {
  await start(page, 'fixed-assets')
  const saved = await saveForm(page, /Register Fixed Asset/, /Register Asset/, '/api/fixed-assets')
  expect(typeof saved.assetClass).toBe('string')
})

test('fixed assets: the Cancel label can be read', async ({ page }) => {
  await start(page, 'fixed-assets')
  await button(page, /Register Fixed Asset/).click()
  await expectReadable(button(page, 'Cancel'))
})

test('payroll: an employee saves with the tax regime', async ({ page }) => {
  await start(page, 'payroll')
  const saved = await saveForm(page, /Add Employee/, /Save Employee/, '/api/payroll/employees')
  expect(saved.taxRegime).toBe('NewRegime')
})

test('tax notices: a notice saves and shows its authority', async ({ page }) => {
  await start(page, 'tax-notices')
  const saved = await saveForm(page, /\+ Register Notice/, /Register Notice/, '/api/tax-notices')
  expect(saved.authority).toBe('IncomeTax')
})

test('notice copilot: a scanned notice is registered', async ({ page }) => {
  const { client } = await start(page, 'tax-notices')
  await button(page, /CA Copilot/).click()
  await expect(page.locator('textarea').first()).toHaveValue('')
  await page.locator('textarea').first().fill(
    `GOVERNMENT OF INDIA INCOME TAX DEPARTMENT\nNotice under section 142(1) of the Income-tax Act, 1961\nPAN: ${client.pan}\nAssessment Year: 2025-26\nDIN: ITBA/AST/F/142(1)/2026-27/1063482910(1)\nDate: 15/06/2026\nYou are required to furnish the details by 30/06/2026.`)
  await button(page, /Analyze Notice/).click()
  const launch = button(page, /Launch Legal Reply Drafter/)
  await expect(launch).toBeVisible()
  await fillRequired(page.locator('main'))
  await save(page, '/api/tax-notices', launch)
})

test('tax litigation: an appeal saves with its forum', async ({ page }) => {
  await start(page, 'tax-litigation')
  const saved = await saveForm(page, /Draft New Appeal/, /Save & Compute/, '/api/tax-litigation/appeals')
  expect(typeof saved.forum).toBe('string')
})

test('GSTR-9C: a difference saves with its category', async ({ page }) => {
  await start(page, 'gstr9')
  const ret = await saveForm(page, /Compile Annual Return/, /Compile Return/, '/api/gstr9/returns/compile')
  await button(page, /^9C Desk/).click()
  const reconcile = page.locator('form').filter({ has: page.getByRole('button', { name: /Save & Recalculate/ }) })
  await fillRequired(reconcile)
  await save(page, `/api/gstr9/returns/${ret.id}/gstr9c/reconcile`, reconcile.getByRole('button', { name: /Save & Recalculate/ }))
  const saved = await saveForm(page, /\+ Add Discrepancy/, /^Add Discrepancy/, `/api/gstr9/returns/${ret.id}/gstr9c/discrepancies`, async form => {
    await form.locator('select').first().selectOption('UnbilledRevenue')
  })
  expect(JSON.stringify(saved)).toContain('UnbilledRevenue')
})

test('UAE corporate tax: a free zone branch saves, is worked out and compiled', async ({ page }) => {
  await start(page, 'uae-tax')
  const saved = await saveForm(page, /Register UAE Taxpayer/, /Save UAE Profile/, '/api/uae-tax/profiles', async form => {
    await form.locator('input').first().fill('100234567890123')
    await form.locator('select').filter({ hasText: 'Non-Resident' }).selectOption('NonResidentPermanentEstablishment')
    await form.locator('select').filter({ hasText: 'JAFZA' }).selectOption('JAFZA (Jebel Ali Free Zone)')
  })
  expect(saved).toMatchObject({ category: 'NonResidentPermanentEstablishment', freeZoneRegime: 'CommercialDesignatedFreeZone' })

  await button(page, /Corporate Tax Studio/).click()
  const ret = await save(page, '/api/uae-tax/returns', button(page, /Compile Form CT01/))

  // approval names the partner; the authority's reference is typed in after filing
  await page.getByText(ret.returnReference, { exact: true }).first().click()
  await button(page, /Partner Sign-Off/).click()
  const signOff = page.locator('form').filter({ has: page.getByRole('button', { name: /Attest/ }) })
  await expectReadable(signOff.getByRole('button', { name: 'Cancel' }))
  await signOff.locator('textarea').fill('Checked')
  await signOff.getByRole('button', { name: /Attest/ }).click()
  await expect(page.getByText(/Partner Approved by Test Partner/)).toBeVisible()
  await expect(page.getByText(/Not filed yet/)).toBeVisible()
  await button(page, /Record Filing/).click()
  await page.getByLabel(/EmaraTax reference/).fill('20250001')
  await save(page, `/api/uae-tax/returns/${ret.id}/filing-reference`, button(page, /Save Reference/))
  await expect(page.getByText(/Filed on EmaraTax.*20250001/)).toBeVisible()
})

test('foreign remittance: an RBI FIRMS filing saves', async ({ page }) => {
  await start(page, 'foreignremittance')
  const saved = await saveForm(page, /New FIRMS/, /Save FIRMS Filing/, '/api/foreign-remittance/firms/filings')
  expect(typeof saved.filingType).toBe('string')
})

test('foreign remittance: an RBI FLA return saves what was typed and nothing else', async ({ page }) => {
  await start(page, 'foreignremittance')
  const saved = await saveForm(page, /New Annual FLA Return/, /Compile Annual FLA Return/, '/api/foreign-remittance/fla/returns')
  expect(['Audited', 'UnauditedProvisional']).toContain(saved.auditStatus)
  expect(saved.hasOdi).toBe(false)
})

test('insolvency: a case, creditor, avoidance item and valuation save', async ({ page }) => {
  await start(page, 'ibc-cirp')
  await saveForm(page, /New CIRP Case/, /Save CIRP Case/, '/api/ibc-cirp/cases')
  await button(page, /CoC/).click()
  await saveForm(page, /Admit Creditor Claim/, /Save Creditor Claim/, '/api/ibc-cirp/coc-members')
  await button(page, /PUFE/).click()
  await saveForm(page, /Record PUFE Avoidance Item/, /Save Avoidance Item/, '/api/ibc-cirp/pufe')
  await button(page, /Regulation 35 Registered/).click()
  await saveForm(page, /Add Asset Valuation/, /Save Valuation/, '/api/ibc-cirp/valuations')
})

test('CSR: a project saves with its Schedule VII category', async ({ page }) => {
  await start(page, 'esg-csr')
  await saveForm(page, /New CSR Assessment/, /Save & Compute CSR/, '/api/esg-csr/assessments')
  await button(page, /Portfolio/).click()
  await saveForm(page, /Add Schedule VII Project/, /Add Project/, '/api/esg-csr/projects')
})

test('practice health: a valuation, partner, client transition and benchmark save', async ({ page, browser }) => {
  const { firm } = await start(page, 'practice-health')
  // clients pass from one partner to another, so the firm needs two
  const roles = await api(page.request, firm, 'GET', '/api/roles') as { id: string; name: string }[]
  const invite = await api(page.request, firm, 'POST', '/api/invitations', {
    email: `second-${firm.email}`, roleId: roles.find(r => r.name === 'Partner')!.id,
  }) as { inviteToken: string }
  const other = await browser.newContext()
  const joined = await other.request.post('/api/auth/accept-invite', { data: { token: invite.inviteToken, name: 'Second Partner', password: PASSWORD } })
  expect(joined.ok(), await joined.text()).toBeTruthy()
  await other.close()
  await page.reload()
  await page.waitForLoadState('networkidle')
  const scenario = page.locator('form').filter({ has: page.getByRole('button', { name: /Save Scenario/ }) })
  await fillRequired(scenario)
  await save(page, '/api/practice-health/valuation', scenario.getByRole('button', { name: /Save Scenario/ }))
  await button(page, /Succession/).click()
  await saveForm(page, /Add Partner to Deed/, /Save to Cap Table/, '/api/practice-health/equity')
  await saveForm(page, /Map Client Transition/, /Save Transition/, '/api/practice-health/transitions')
  await button(page, /Benchmarking/).click()
  await save(page, '/api/practice-health/benchmarks/generate', button(page, /Run Telemetry Benchmark/))
})

test('ledger sync: every adjustment reason on the form is accepted', async ({ page }) => {
  const { firm, client } = await start(page, 'ledger-sync')
  await saveForm(page, /Register Bridge Config/, /Register Agent/, '/api/ledger-sync/agents')
  await saveForm(page, /Stage Audited Voucher/, /Queue Voucher/, '/api/ledger-sync/outgoing-vouchers')

  await button(page, /Stage Audited Voucher/).click()
  const reasons = await page.locator('select').filter({ hasText: 'Depreciation' }).last().locator('option')
    .evaluateAll(os => os.map(o => (o as HTMLOptionElement).value))
  expect(reasons.length).toBeGreaterThan(4)
  const agents = await api(page.request, firm, 'GET', `/api/ledger-sync/agents?clientId=${client.id}`) as { id: string }[]
  for (const auditReason of reasons) {
    await api(page.request, firm, 'POST', '/api/ledger-sync/outgoing-vouchers', {
      clientId: client.id, agentConfigId: agents[0].id, voucherType: 'Journal', referenceNumber: 'JV-1', voucherDate: '2026-06-15',
      debitLedger: 'Expense', creditLedger: 'Provision', amount: 1000, narration: 'Test entry', auditReason,
    })
  }
})
