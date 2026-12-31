import { useEffect, useState, type FormEvent } from 'react'
import { api, friendlyErrorMessage, type AuthResult } from './api'

type Props = {
  onSignedIn: (r: AuthResult) => void
  onCreateFirm?: () => void
  onResetDone?: () => void
}

type VerifyOutcome = { ok: true; message: string } | { ok: false; message: string }
const verifyCache = new Map<string, Promise<VerifyOutcome>>()

function verifyEmailOnce(token: string): Promise<VerifyOutcome> {
  const existing = verifyCache.get(token)
  if (existing) return existing
  const pending = api<{ message: string }>('/api/auth/verify-email', {
    method: 'POST',
    body: JSON.stringify({ token }),
  })
    .then((r): VerifyOutcome => ({ ok: true, message: r.message }))
    .catch((err): VerifyOutcome => ({ ok: false, message: friendlyErrorMessage(err) }))
  verifyCache.set(token, pending)
  return pending
}

export default function AuthScreens({ onSignedIn, onCreateFirm, onResetDone }: Props) {
  const q = new URLSearchParams(location.search)
  const inviteToken = q.get('invite')
  if (inviteToken) return <AcceptInvite token={inviteToken} onSignedIn={onSignedIn} />

  const resetToken = q.get('reset')
  if (resetToken) return <ResetPassword token={resetToken} onDone={() => onResetDone?.()} />

  const verifyToken = q.get('verify')
  if (verifyToken) return <VerifyEmailScreen token={verifyToken} onDone={() => onResetDone?.()} />

  return (
    <section className="card narrow">
      <nav className="tabs">
        <button type="button" className="active">Sign in</button>
        {onCreateFirm && (
          <button type="button" onClick={onCreateFirm}>Create a firm</button>
        )}
      </nav>
      <Login onSignedIn={onSignedIn} />
    </section>
  )
}

export function VerifyEmailScreen({ token, signedIn, onDone }: { token: string; signedIn?: boolean; onDone: () => void }) {
  const [outcome, setOutcome] = useState<VerifyOutcome | null>(null)

  useEffect(() => {
    let active = true
    verifyEmailOnce(token).then(res => {
      if (active) setOutcome(res)
    })
    return () => { active = false }
  }, [token])

  return (
    <section className="card narrow">
      <h2>Email verification</h2>
      {!outcome && <p className="muted">Verifying your email address…</p>}
      {outcome && (
        <div className="stack">
          <p className={outcome.ok ? 'ok' : 'error'}>{outcome.message}</p>
          <button type="button" onClick={onDone}>
            {signedIn ? 'Continue to workspace' : 'Back to sign in'}
          </button>
        </div>
      )}
    </section>
  )
}

function ResetPassword({ token, onDone }: { token: string; onDone: () => void }) {
  const [newPassword, setNewPassword] = useState('')
  const [confirm, setConfirm] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [done, setDone] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    setError(null)
    if (newPassword.length < 10) {
      setError('Password must be at least 10 characters.')
      return
    }
    if (newPassword !== confirm) {
      setError('Passwords do not match.')
      return
    }
    setBusy(true)
    try {
      const res = await api<{ message: string }>('/api/auth/reset-password', {
        method: 'POST',
        body: JSON.stringify({ token, newPassword }),
      })
      setDone(res.message)
    } catch (err) {
      setError(friendlyErrorMessage(err))
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="card narrow">
      <h2>Reset password</h2>
      {done ? (
        <div className="stack">
          <p className="ok">{done}</p>
          <button type="button" onClick={onDone}>Sign in with new password</button>
        </div>
      ) : (
        <form onSubmit={submit} className="stack">
          <div className="field">
            <label>New password</label>
            <input
              type="password"
              autoComplete="new-password"
              placeholder="Choose a password (10+ characters)"
              value={newPassword}
              onChange={e => setNewPassword(e.target.value)}
              required
            />
          </div>
          <div className="field">
            <label>Confirm new password</label>
            <input
              type="password"
              autoComplete="new-password"
              placeholder="Re-enter your new password"
              value={confirm}
              onChange={e => setConfirm(e.target.value)}
              required
            />
          </div>
          <button disabled={busy}>{busy ? 'Updating password…' : 'Set new password'}</button>
          <button type="button" className="ghost" onClick={onDone}>Back to sign in</button>
          {error && <p className="error small" style={{ margin: 0 }}>{error}</p>}
        </form>
      )}
    </section>
  )
}

function Login({ onSignedIn }: { onSignedIn: (r: AuthResult) => void }) {
  const [mode, setMode] = useState<'login' | 'forgot'>('login')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [mfaToken, setMfaToken] = useState<string | null>(null)
  const [code, setCode] = useState('')
  const [firms, setFirms] = useState<AuthResult['firms']>()
  const [error, setError] = useState<string | null>(null)
  const [forgotDone, setForgotDone] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const handle = (r: AuthResult) => {
    if (r.status === 'ok') onSignedIn(r)
    else if (r.status === 'mfa_required') setMfaToken(r.mfaToken ?? null)
    else if (r.status === 'choose_firm') setFirms(r.firms)
  }

  const run = async (fn: () => Promise<void>) => {
    setBusy(true); setError(null)
    try { await fn() } catch (e) { setError(friendlyErrorMessage(e)) } finally { setBusy(false) }
  }

  const login = (firmId?: string) => run(async () =>
    handle(await api<AuthResult>('/api/auth/login', {
      method: 'POST', body: JSON.stringify({ email, password, firmId }),
    })))

  const verify = (e: FormEvent) => { e.preventDefault(); run(async () =>
    handle(await api<AuthResult>('/api/auth/mfa/verify', {
      method: 'POST', body: JSON.stringify({ mfaToken, code }),
    }))) }

  const requestReset = (e: FormEvent) => {
    e.preventDefault()
    setForgotDone(null)
    run(async () => {
      const r = await api<{ message: string }>('/api/auth/forgot-password', {
        method: 'POST',
        body: JSON.stringify({ email }),
      })
      setForgotDone(r.message)
    })
  }

  if (mfaToken) return (
    <form onSubmit={verify} className="stack">
      <p>Enter the 6-digit code from your authenticator app, or a recovery code.</p>
      <input autoFocus inputMode="numeric" autoComplete="one-time-code" placeholder="123 456"
        value={code} onChange={e => setCode(e.target.value)} />
      <button disabled={busy}>Verify</button>
      {error && <p className="error">{error}</p>}
    </form>
  )

  if (firms?.length) return (
    <div className="stack">
      <p>Your email is used in more than one firm. Which one?</p>
      {firms.map(f => <button key={f.firmId} onClick={() => login(f.firmId)}>{f.firmName}</button>)}
    </div>
  )

  if (mode === 'forgot') return (
    <form onSubmit={requestReset} className="stack">
      <p className="small muted" style={{ margin: 0 }}>
        Enter your registered email address and we will send a single-use password reset link valid for 30 minutes.
      </p>
      <div className="field">
        <label>Email address</label>
        <input type="email" autoComplete="username" placeholder="name@firm.com" value={email}
          onChange={e => setEmail(e.target.value)} required />
      </div>
      <button disabled={busy}>{busy ? 'Sending link…' : 'Send reset link'}</button>
      <button type="button" className="ghost" onClick={() => { setMode('login'); setError(null); setForgotDone(null) }}>
        Back to sign in
      </button>
      {forgotDone && <p className="ok small" style={{ margin: 0 }}>{forgotDone}</p>}
      {error && <p className="error small" style={{ margin: 0 }}>{error}</p>}
    </form>
  )

  return (
    <form onSubmit={e => { e.preventDefault(); login() }} className="stack">
      <div className="field">
        <label htmlFor="signin-email">Email address</label>
        <input id="signin-email" type="email" autoComplete="username" placeholder="name@firm.com" value={email} onChange={e => setEmail(e.target.value)} required />
      </div>
      <div className="field">
        <label htmlFor="signin-password">Password</label>
        <input id="signin-password" type="password" autoComplete="current-password" placeholder="••••••••••••" value={password}
          onChange={e => setPassword(e.target.value)} required />
        <button
          type="button"
          className="link small"
          style={{ alignSelf: 'flex-start' }}
          onClick={() => { setMode('forgot'); setError(null); setForgotDone(null) }}
        >
          Forgot password?
        </button>
      </div>
      <button style={{ marginTop: '8px' }} disabled={busy}>Sign in to CaDesk</button>
      {error && <p className="error small" style={{ margin: 0 }}>{error}</p>}
    </form>
  )
}

function AcceptInvite({ token, onSignedIn }: { token: string; onSignedIn: (r: AuthResult) => void }) {
  const [name, setName] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)

  const submit = async (e: FormEvent) => {
    e.preventDefault(); setError(null)
    try {
      onSignedIn(await api<AuthResult>('/api/auth/accept-invite', {
        method: 'POST', body: JSON.stringify({ token, name, password }),
      }))
    } catch (err) { setError(friendlyErrorMessage(err)) }
  }

  return (
    <section className="card narrow">
      <h2>Join your firm</h2>
      <form onSubmit={submit} className="stack">
        <input placeholder="Your name" value={name} onChange={e => setName(e.target.value)} />
        <input type="password" autoComplete="new-password" placeholder="Choose a password (10+ characters)"
          value={password} onChange={e => setPassword(e.target.value)} />
        <button>Join</button>
        {error && <p className="error">{error}</p>}
      </form>
    </section>
  )
}
