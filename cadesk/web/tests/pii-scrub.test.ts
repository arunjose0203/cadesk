import { describe, it } from 'node:test'
import assert from 'node:assert/strict'
import { scrubPii, scrubSentryEvent } from '../src/shell/piiScrub.ts'

describe('piiScrub (Sprint 75.2)', () => {
  it('scrubs GSTIN, PAN, Aadhaar, email, and phone while keeping error references and UUIDs intact', () => {
    const raw =
      'Error E-00ABCD1234 for firm 01950a20-1234-7000-8000-000000000001: ' +
      'GSTIN 32AAACA1234F1ZJ PAN AAACA1234F Aadhaar 2345 6789 0123 (alt 234567890123) ' +
      'email partner@firm.in phone +91 9876543210 or 98765 43210 failed'

    const clean = scrubPii(raw)
    assert.ok(clean.includes('E-00ABCD1234'))
    assert.ok(clean.includes('01950a20-1234-7000-8000-000000000001'))
    assert.ok(!clean.includes('32AAACA1234F1ZJ'))
    assert.ok(!clean.includes('AAACA1234F'))
    assert.ok(!clean.includes('2345 6789 0123'))
    assert.ok(!clean.includes('234567890123'))
    assert.ok(!clean.includes('partner@firm.in'))
    assert.ok(!clean.includes('9876543210'))
    assert.ok(!clean.includes('98765 43210'))
    assert.ok(clean.includes('[REDACTED_GSTIN]'))
    assert.ok(clean.includes('[REDACTED_PAN]'))
    assert.ok(clean.includes('[REDACTED_AADHAAR]'))
    assert.ok(clean.includes('[REDACTED_EMAIL]'))
    assert.ok(clean.includes('[REDACTED_PHONE]'))
  })

  it('scrubs Sentry event message, exceptions, request, user PII, breadcrumbs, and extra fields', () => {
    const event = scrubSentryEvent({
      message: 'Crash for PAN ABCDE1234F',
      exception: { values: [{ value: 'Invalid GSTIN 29ABCDE1234F1Z5 for user@example.com' }] },
      request: {
        url: 'https://app.cadesk.in/api/clients?token=secret&pan=ABCDE1234F',
        query_string: 'pan=ABCDE1234F',
        data: { aadhaar: '234567890123' },
        cookies: 'cadesk_rt=secret',
        headers: { Authorization: 'Bearer jwt', 'X-Custom': '9876543210' },
      },
      user: { id: 'u1', email: 'ca@firm.in', username: 'ca', ip_address: '1.2.3.4' },
      breadcrumbs: [{ message: 'Email to client@firm.in', data: { gstin: '32AAACA1234F1ZJ' } }],
      extra: { detail: 'Phone +91-9876543210' },
    })

    assert.equal(event.message, 'Crash for PAN [REDACTED_PAN]')
    assert.equal(event.exception?.values?.[0]?.value, 'Invalid GSTIN [REDACTED_GSTIN] for [REDACTED_EMAIL]')
    assert.equal(event.request?.url, 'https://app.cadesk.in/api/clients')
    assert.equal(event.request?.query_string, 'pan=[REDACTED_PAN]')
    assert.equal(event.request?.data, undefined)
    assert.equal(event.request?.cookies, undefined)
    assert.equal(event.request?.headers?.Authorization, '[REDACTED]')
    assert.equal(event.request?.headers?.['X-Custom'], '[REDACTED_PHONE]')
    assert.equal(event.user?.id, 'u1')
    assert.equal(event.user?.email, undefined)
    assert.equal(event.user?.username, undefined)
    assert.equal(event.user?.ip_address, undefined)
    assert.equal(event.breadcrumbs?.[0]?.message, 'Email to [REDACTED_EMAIL]')
    assert.equal(event.breadcrumbs?.[0]?.data?.gstin, '[REDACTED_GSTIN]')
    assert.equal(event.extra?.detail, 'Phone [REDACTED_PHONE]')
  })
})
