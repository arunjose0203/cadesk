# Self-serve subscription payment (roadmap 78.1, test mode)

Approved by the owner on 29 Dec 2026.

**Why:** "Upgrade" only creates a pro-forma invoice, so CaDesk cannot collect its own fee.

**Goal:** a partner picks a plan, pays on Razorpay's hosted page, and the plan switches on without an operator.

## Approaches

| Option | Trade-off | |
| --- | --- | --- |
| Razorpay payment link (hosted page) | Reuses the invoice-payment client and keeps the strict CSP; firms pay again each period | **Picked** |
| Checkout popup | Smoother, but needs a third-party script in the CSP | No |
| Razorpay Subscriptions | Automatic renewal, but mandates, dunning and cancellations | Later |

## Rules

- The server works out the price plus 18% GST. The browser never sends an amount.
- A plan changes only after Razorpay confirms payment: a signed webhook, or CaDesk fetching the link from Razorpay
  (this also makes local testing possible, where webhooks cannot reach). The return URL alone proves nothing.
- The amount and currency must match the invoice. Each Razorpay payment is applied once.
- Same plan while a paid period is running: the new period is added to the end. Otherwise it starts today, with no
  credit for unused days.
- Only `rzp_test_` keys are accepted for now; the page shows "Test mode".
- Keys are server configuration (environment variables), separate from each firm's own Razorpay keys.

## Not included

Automatic renewal, the GST tax invoice (78.2: IGST by state, numbering across firms, PDF), enforcing trial expiry (78.3),
live keys.
