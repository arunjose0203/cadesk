# Self-serve Razorpay Subscription Payment Implementation Plan

> **For agentic workers:** execute with superpowers:executing-plans, task by task.

**Goal:** a partner pays for a plan on Razorpay's hosted page and the plan switches on.

**Architecture:** `SubscriptionPaymentService` creates a payment link with CaDesk's own keys and stores it on a pending
`SubscriptionInvoice`. The webhook and the return-page check both call one `ApplyAsync`, which locks the firm row, so a
payment is applied once.

**Tech Stack:** .NET 10, EF Core, PostgreSQL 17, React 19. No new packages.

**Spec:** `docs/superpowers/specs/2026-12-29-razorpay-subscription-design.md`

## Global Constraints

- Keys come from `Subscriptions:Razorpay:{KeyId,KeySecret,WebhookSecret}`; only `rzp_test_` is accepted.
- Test keys outside Development/Testing stop start-up unless `Subscriptions:Razorpay:AllowTestPayments=true`
  (test cards would otherwise unlock paid plans for free).
- Amounts are worked out on the server: plan price + 18% GST, INR.

## Review Focus

- Webhook and return check arrive together: one period added.
- Paid amount or currency differs from the invoice: plan unchanged.
- Another firm's invoice id: 404.
- Second click before paying: same link, no second invoice.
- Operator firms (INTERNAL/DEV/DEMO): checkout refused, plan code never overwritten.

### Task 1: Rules (unit tests in `SubscriptionPaymentRulesTests.cs`)
- [ ] `SubscriptionPeriods.Next(FirmSubscription? sub, string tier, string interval, DateTime nowUtc) -> (Start, End)`
- [ ] `SubscriptionLinkRules.ParseLink / ParseWebhook`, `PaymentLinkJson` callback and expiry
- [ ] `StartupGuards.ValidateSubscriptionPayments(bool isProductionLike, SubscriptionPaymentOptions)`

### Task 2: Server (integration tests in `SubscriptionPaymentTests.cs`)
- [ ] Migration `0083_subscription_payments.sql`: link id/url, gateway payment id, paid-at; unique indexes
- [ ] `IRazorpayClient.FetchPaymentLinkAsync(credentials, linkId, ct)`
- [ ] `GET /api/subscriptions/payment-options`, `POST /checkout`, `POST /checkout/{id}/confirm`,
  `POST /api/webhooks/razorpay-subscriptions`

### Task 3: Subscription page
- [ ] Pay with Razorpay, Test mode label, return handling, "Check payment" on pending invoices
- [ ] Env example, compose file, README/roadmap; full test run
