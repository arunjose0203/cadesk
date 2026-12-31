// API client. The access token lives only in memory (never in storage);
// the refresh token is an HttpOnly cookie the browser sends to /api/auth automatically.

let accessToken: string | null = null
let refreshing: Promise<boolean> | null = null
let onSignedOut: (() => void) | null = null

export function setAccessToken(token: string | null) { accessToken = token }
export function onSessionEnded(handler: () => void) { onSignedOut = handler }

export function errorMessage(err: unknown, fallback = 'Something went wrong.'): string {
  if (err instanceof Error && err.message) return err.message
  if (err && typeof err === 'object' && 'message' in err && typeof (err as { message?: unknown }).message === 'string') {
    return (err as { message: string }).message || fallback
  }
  return fallback
}

const NETWORK_ERROR_MSG = 'Unable to reach the server. Please check your connection and try again.'

/** Converts API, validation, and network errors into a consistent user-facing message. */
export function friendlyErrorMessage(err: unknown, fallback = 'Something went wrong. Please try again.'): string {
  if (err instanceof ApiError) {
    if (err.errors) {
      const msgs = Object.values(err.errors).flat().filter(Boolean)
      if (msgs.length) return msgs.join(' ')
    }
    return err.message || fallback
  }
  if (
    err instanceof TypeError ||
    (err instanceof Error && /failed to fetch|networkerror|load failed|connection refused/i.test(err.message))
  ) {
    return NETWORK_ERROR_MSG
  }
  if (err instanceof Error && err.message) return err.message
  return fallback
}

export class ApiError extends Error {
  status: number
  errors?: Record<string, string[]>
  /** Server error reference (5xx), e.g. "E-0000ABCD12", also written in the server log. */
  errorId?: string
  constructor(status: number, message: string, errors?: Record<string, string[]>, errorId?: string) {
    super(message)
    this.status = status
    this.errors = errors
    this.errorId = errorId
  }
}

async function raw(path: string, init: RequestInit, token: string | null) {
  const headers = new Headers(init.headers)
  if (!headers.has('Accept')) headers.set('Accept', 'application/json')
  if (init.body && !(init.body instanceof FormData) && !headers.has('Content-Type')) headers.set('Content-Type', 'application/json')
  if (token) headers.set('Authorization', `Bearer ${token}`)
  return fetch(path, { ...init, headers, credentials: 'same-origin' })
}

/** Uses the refresh cookie to get a new access token. One refresh at a time. */
export function refreshSession(): Promise<boolean> {
  refreshing ??= (async () => {
    try {
      let res = await raw('/api/auth/refresh', { method: 'POST' }, null)
      if (res.status === 409) res = await raw('/api/auth/refresh', { method: 'POST' }, null) // another tab just refreshed
      if (!res.ok) return false
      const body = (await res.json()) as AuthResult
      accessToken = body.accessToken ?? null
      return accessToken !== null
    } catch {
      return false
    } finally {
      setTimeout(() => { refreshing = null }, 0)
    }
  })()
  return refreshing
}

async function authedFetch(path: string, init: RequestInit = {}): Promise<Response> {
  let res: Response
  try {
    res = await raw(path, init, accessToken)
    if (res.status === 401 && accessToken && !path.startsWith('/api/auth/')) {
      if (await refreshSession()) res = await raw(path, init, accessToken)
      else { accessToken = null; onSignedOut?.() }
    }
  } catch (err) {
    if (err instanceof TypeError) throw new ApiError(0, NETWORK_ERROR_MSG)
    throw err
  }
  if (!res.ok) {
    const body = await res.json().catch(() => null)
    if (!body && (res.status === 500 || res.status === 502 || res.status === 503 || res.status === 504)) {
      throw new ApiError(res.status, NETWORK_ERROR_MSG)
    }
    const errorId: string | undefined = typeof body?.errorId === 'string' ? body.errorId : undefined
    const title: string = body?.title ?? body?.error ?? (res.statusText || `HTTP ${res.status}`)
    if (res.status >= 500) {
      // the error monitor (shell/monitor.ts) keeps these for crash and problem reports
      window.dispatchEvent(new CustomEvent('cadesk:api-error', { detail: { status: res.status, path, title, errorId } }))
    }
    throw new ApiError(res.status, errorId ? `${title} (reference ${errorId})` : title, body?.errors, errorId)
  }
  return res
}

export async function api<T>(path: string, init: RequestInit = {}): Promise<T> {
  const res = await authedFetch(path, init)
  if (res.status === 204) return undefined as T
  return await res.json().catch(() => null) as T
}

export async function apiText(path: string, init: RequestInit = {}): Promise<string> {
  const headers = new Headers(init.headers)
  if (!headers.has('Accept')) headers.set('Accept', 'text/html, text/plain, */*')
  const res = await authedFetch(path, { ...init, headers })
  return res.text()
}

export async function apiBlob(path: string, init: RequestInit = {}): Promise<Blob> {
  const headers = new Headers(init.headers)
  if (!headers.has('Accept')) headers.set('Accept', '*/*')
  const res = await authedFetch(path, { ...init, headers })
  return res.blob()
}

// ---------------------------------------------------------------- types

export type UserProfile = {
  id: string
  name: string
  email: string
  firmId: string
  firmName: string
  roles: string[]
  permissions: string[]
  mfaEnabled: boolean
  mfaSetupRequired?: boolean
  sessionTimeoutMinutes?: number
  emailVerified?: boolean
}

export type AuthResult = {
  status: 'ok' | 'mfa_required' | 'choose_firm'
  accessToken?: string
  expiresIn?: number
  user?: UserProfile
  mfaToken?: string
  firms?: { firmId: string; firmName: string }[]
}


export async function download(path: string, fileName: string) {
  saveBlob(await apiBlob(path), fileName)
}

export function saveBlob(blob: Blob, fileName: string) {
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = fileName
  a.click()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}

/** Field errors as one list of sentences. */
/** A caught value as an Error, so handlers can read .message (and .status / .errors from ApiError) without `any`. */
export type CaughtError = Error & { status?: number; errors?: Record<string, string[]> }
export function toError(e: unknown): CaughtError {
  if (e instanceof Error) return e
  return new Error(typeof e === 'string' ? e : 'Something went wrong.')
}

export function errorList(e: unknown, fallback = 'Could not save.'): string[] {
  if (e instanceof ApiError) return e.errors ? Object.values(e.errors).flat() : [e.message]
  return [fallback]
}


// Platform Operator Console token state (/ops)
let opsAccessToken: string | null = null

export function setOpsAccessToken(token: string | null) { opsAccessToken = token }
export function getOpsAccessToken() { return opsAccessToken }

export async function opsFetch<T>(path: string, init: RequestInit = {}): Promise<T> {
  let res: Response
  try {
    res = await raw(path, init, opsAccessToken)
  } catch (err) {
    if (err instanceof TypeError) throw new ApiError(0, NETWORK_ERROR_MSG)
    throw err
  }
  if (!res.ok) {
    const body = await res.json().catch(() => null)
    const title: string = body?.title ?? body?.error ?? (res.statusText || `HTTP ${res.status}`)
    throw new ApiError(res.status, title, body?.errors)
  }
  if (res.status === 204) return undefined as T
  return await res.json().catch(() => null) as T
}
