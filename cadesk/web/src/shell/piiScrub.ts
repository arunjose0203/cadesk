// Scrubs Indian statutory identifiers and contact PII from client error events (Sprint 75.2).
// GSTIN runs before PAN because GSTIN embeds a 10-character PAN.

const GSTIN_RE = /(?<![A-Za-z0-9])\d{2}[A-Z]{5}\d{4}[A-Z][1-9A-Z]Z[0-9A-Z](?![A-Za-z0-9])/g
const PAN_RE = /(?<![A-Za-z0-9])[A-Z]{5}\d{4}[A-Z](?![A-Za-z0-9])/g
const AADHAAR_RE = /(?<![A-Za-z0-9-])(?:[2-9]\d{3}[\s-]\d{4}[\s-]\d{4}|[2-9]\d{11})(?![A-Za-z0-9-])/g
const EMAIL_RE = /[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}/g
const PHONE_RE = /(?<![A-Za-z0-9])(?:\+91[\s-]?|0)?[6-9]\d{4}[\s-]?\d{5}(?![A-Za-z0-9])/g

export function scrubPii(input: string | undefined | null): string {
  if (!input) return ''
  return input
    .replace(GSTIN_RE, '[REDACTED_GSTIN]')
    .replace(PAN_RE, '[REDACTED_PAN]')
    .replace(AADHAAR_RE, '[REDACTED_AADHAAR]')
    .replace(EMAIL_RE, '[REDACTED_EMAIL]')
    .replace(PHONE_RE, '[REDACTED_PHONE]')
}

export interface ScrubbableEvent {
  message?: string
  exception?: {
    values?: Array<{ value?: string }>
  }
  request?: {
    url?: string
    query_string?: string | Record<string, string>
    data?: unknown
    headers?: Record<string, string>
    cookies?: unknown
  }
  user?: {
    id?: string | number
    email?: string
    username?: string
    ip_address?: string
    [key: string]: unknown
  }
  breadcrumbs?: Array<{
    message?: string
    data?: Record<string, unknown>
  }>
  extra?: Record<string, unknown>
}

export function scrubSentryEvent<T extends ScrubbableEvent>(event: T): T {
  if (typeof event.message === 'string') {
    event.message = scrubPii(event.message)
  }

  if (event.exception?.values) {
    for (const ex of event.exception.values) {
      if (typeof ex.value === 'string') {
        ex.value = scrubPii(ex.value)
      }
    }
  }

  if (event.request) {
    delete event.request.data
    delete event.request.cookies
    if (typeof event.request.url === 'string') {
      event.request.url = scrubPii(event.request.url.split('?')[0])
    }
    if (typeof event.request.query_string === 'string') {
      event.request.query_string = scrubPii(event.request.query_string)
    }
    if (event.request.headers) {
      for (const k of Object.keys(event.request.headers)) {
        if (/^(authorization|cookie|x-api-key)$/i.test(k)) {
          event.request.headers[k] = '[REDACTED]'
        } else {
          event.request.headers[k] = scrubPii(event.request.headers[k])
        }
      }
    }
  }

  if (event.user) {
    delete event.user.email
    delete event.user.username
    delete event.user.ip_address
  }

  if (event.breadcrumbs) {
    for (const bc of event.breadcrumbs) {
      if (typeof bc.message === 'string') {
        bc.message = scrubPii(bc.message)
      }
      if (bc.data) {
        for (const k of Object.keys(bc.data)) {
          const val = bc.data[k]
          if (typeof val === 'string') {
            bc.data[k] = scrubPii(val)
          }
        }
      }
    }
  }

  if (event.extra) {
    for (const k of Object.keys(event.extra)) {
      const val = event.extra[k]
      if (typeof val === 'string') {
        event.extra[k] = scrubPii(val)
      }
    }
  }

  return event
}
