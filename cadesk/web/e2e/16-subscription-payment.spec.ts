import { expect, test } from '@playwright/test'
import { openDesk, signUpFirm } from './helpers'

/* The subscription page around a Razorpay payment. Razorpay itself is stood in for; the server's rules are covered
   by SubscriptionPaymentTests. */

// a built app's service worker would send the requests itself, past the stand-ins below
test.use({ serviceWorkers: 'block' })

const order = (status: string, paymentUrl: string | null) => ({
  success: true, planTier: 'STARTER', status, invoiceNumber: 'CD/2026-27/0042', totalAmountPaid: 0, cgstAmount: 0, sgstAmount: 0,
  igstAmount: 0, message: status === 'Paid' ? 'Payment received for invoice #CD/2026-27/0042.' : 'Checkout link ready.',
  invoiceId: '0193f000-0000-7000-8000-000000000042', paymentUrl, checkoutReady: !!paymentUrl,
})

test('a partner pays on Razorpay and the page picks it up on return', async ({ page, context }) => {
  await signUpFirm(page)
  let paid = false
  await context.route('https://rzp.io/**', r => r.fulfill({ contentType: 'text/html', body: '<h1>Razorpay stand-in</h1>' }))
  await page.route('**/api/subscriptions/status', async r => {
    const res = await r.fetch()
    await r.fulfill({ response: res, json: { ...await res.json(), onlinePayment: true, paymentTestMode: true } })
  })
  await page.route('**/api/subscriptions/upgrade', r => r.fulfill({ json: order('CheckoutReady', 'https://rzp.io/i/test') }))
  await page.route('**/confirm-payment', r => r.fulfill({ json: order(paid ? 'Paid' : 'CheckoutReady', null) }))

  await openDesk(page, 'subscriptions')
  await expect(page.getByRole('button', { name: 'Pay for Starter' })).toBeEnabled()
  await page.getByRole('button', { name: 'Upgrade to Growth' }).click()
  await expect(page.getByText('Test mode:')).toBeVisible()
  await expect(page.getByText('₹5,898.82')).toBeVisible()
  const popup = context.waitForEvent('page')
  await page.getByRole('button', { name: 'Pay with Razorpay' }).click()
  await expect((await popup).getByRole('heading', { name: 'Razorpay stand-in' })).toBeVisible()

  // Coming back unpaid says so and keeps the plan; coming back paid confirms it. The address is cleaned either way.
  const back = '/?page=subscriptions&payment=0193f000-0000-7000-8000-000000000042&razorpay_payment_link_status=paid'
  await page.goto(back)
  await expect(page.getByText(/has not confirmed a payment/)).toBeVisible()
  expect(page.url()).not.toContain('payment')
  paid = true
  await page.goto(back)
  await expect(page.getByText(/Payment received for invoice/)).toBeVisible()
})
