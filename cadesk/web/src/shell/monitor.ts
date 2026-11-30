import * as Sentry from '@sentry/react'
import { api, ApiError } from '../api'
import { scrubPii, scrubSentryEvent, type ScrubbableEvent } from './piiScrub'

/* Error monitoring (Sprint 72 + Sprint 75.2).
   - Built-in crash & problem reporting posts to /api/problem-reports.
   - Optional Sentry / GlitchTip SDK activates only when VITE_SENTRY_DSN is set at build time.
   - All error messages, stack details, URLs, and breadcrumbs are scrubbed for PAN, Aadhaar, GSTIN, phone, and email. */

export type RecentError = { at: string; message: string; page: string }

const MAX_SENT_PER_LOAD = 5
const recent: RecentError[] = []
const sent = new Set<string>()
let started = false
let sentryStarted = false
let currentFirmId: string | null = null

/** The build's asset hash, e.g. "D8xk2b1a", so a report says which version was running. */
export function appVersion(): string {
  const src = document.querySelector<HTMLScriptElement>('script[type="module"][src*="/assets/"]')?.src ?? ''
  return /index-([\w-]+)\.js/.exec(src)?.[1] ?? 'dev'
}

export function currentPage(): string {
  return new URLSearchParams(window.location.search).get('page') ?? 'today'
}

export function recentErrors(): RecentError[] {
  return [...recent]
}

/** Initializes Sentry / GlitchTip when VITE_SENTRY_DSN is provided at build time (Sprint 75.2). */
export function initSentry() {
  if (sentryStarted) return
  const dsn = import.meta.env.VITE_SENTRY_DSN?.trim()
  if (!dsn) return
  sentryStarted = true

  Sentry.init({
    dsn,
    environment: import.meta.env.VITE_SENTRY_ENVIRONMENT || import.meta.env.MODE,
    release: import.meta.env.VITE_BUILD_ID || appVersion(),
    tracesSampleRate: 0.1,
    beforeSend(event) {
      return scrubSentryEvent(event as ScrubbableEvent) as typeof event
    },
  })
}

export function setTelemetryFirm(firmId: string | null) {
  currentFirmId = firmId
  if (sentryStarted) {
    Sentry.setTag('firm_id', firmId ?? 'anonymous')
  }
}

function remember(message: string) {
  recent.push({ at: new Date().toISOString(), message: scrubPii(message).slice(0, 500), page: currentPage() })
  if (recent.length > 10) recent.shift()
}

/** Keeps only the first lines of a stack and drops query strings, which can carry tokens. */
export function cleanStack(stack: string | undefined): string | undefined {
  if (!stack) return undefined
  return scrubPii(stack.split('\n').slice(0, 12).map(l => l.replace(/\?[^\s):]*/g, '')).join('\n')).slice(0, 4000)
}

export function reportCrash(error: unknown, context?: string) {
  const err = error instanceof Error ? error : new Error(String(error))
  const message = scrubPii((context ? `${context}: ` : '') + (err.message || err.name || 'Unknown error'))
  const errorId = error instanceof ApiError ? error.errorId : undefined
  remember(message)

  if (sentryStarted) {
    Sentry.withScope(scope => {
      scope.setTag('firm_id', currentFirmId ?? 'anonymous')
      scope.setTag('desk', currentPage())
      if (errorId) scope.setTag('error_id', errorId)
      Sentry.captureException(err)
    })
  }

  const key = message + '|' + currentPage()
  if (sent.has(key) || sent.size >= MAX_SENT_PER_LOAD) return
  sent.add(key)
  api('/api/problem-reports', {
    method: 'POST',
    body: JSON.stringify({ kind: 'crash', message: message.slice(0, 2000), page: currentPage(), detail: cleanStack(err.stack), appVersion: appVersion() }),
  }).catch(() => { /* never let reporting cause more errors */ })
}

export function startMonitoring() {
  initSentry()
  if (started) return
  started = true
  window.addEventListener('error', e => {
    // resource load errors (an image) have no error object; script errors do
    if (e.error) reportCrash(e.error)
  })
  window.addEventListener('unhandledrejection', e => {
    const reason = e.reason
    // failed API calls are handled by the desks and arrive through cadesk:api-error when they matter
    if (reason && typeof reason === 'object' && 'status' in reason) return
    reportCrash(reason, 'Unhandled promise')
  })
  window.addEventListener('cadesk:api-error', e => {
    const d = (e as CustomEvent<{ status: number; path: string; title: string; errorId?: string }>).detail
    const cleanPath = scrubPii(d.path.split('?')[0])
    const cleanTitle = scrubPii(d.title)
    remember(`${d.status} ${cleanPath}: ${cleanTitle}${d.errorId ? ` (${d.errorId})` : ''}`)
    if (sentryStarted && d.status >= 500) {
      Sentry.withScope(scope => {
        scope.setTag('firm_id', currentFirmId ?? 'anonymous')
        scope.setTag('desk', currentPage())
        if (d.errorId) scope.setTag('error_id', d.errorId)
        Sentry.captureMessage(`API ${d.status} on ${cleanPath}: ${cleanTitle}`, 'error')
      })
    }
  })
}
