import { useState, type FormEvent } from 'react'
import { api, friendlyErrorMessage, type AuthResult } from './api'

type Props = {
  onSignedIn: (r: AuthResult) => void
  onCreateFirm?: () => void
}

export default function AuthScreens({ onSignedIn, onCreateFirm }: Props) {
  const inviteToken = new URLSearchParams(location.search).get('invite')
  if (inviteToken) return <AcceptInvite token={inviteToken} onSignedIn={onSignedIn} />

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

function Login({ onSignedIn }: { onSignedIn: (r: AuthResult) => void }) {
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [mfaToken, setMfaToken] = useState<string | null>(null)
  const [code, setCode] = useState('')
  const [firms, setFirms] = useState<AuthResult['firms']>()
  const [error, setError] = useState<string | null>(null)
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

  return (
    <form onSubmit={e => { e.preventDefault(); login() }} className="stack">
      <div className="field">
        <label>Email address</label>
        <input type="email" autoComplete="username" placeholder="name@firm.com" value={email} onChange={e => setEmail(e.target.value)} required />
      </div>
      <div className="field">
        <label>Password</label>
        <input type="password" autoComplete="current-password" placeholder="••••••••••••" value={password}
          onChange={e => setPassword(e.target.value)} required />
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
