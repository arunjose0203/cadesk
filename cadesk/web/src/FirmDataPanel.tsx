import { useEffect, useState } from 'react'
import { api, apiBlob, ApiError } from './api'

type CloseResult = { closedAt: string; deletionDueAt: string; deletionDays: number }

function errorText(e: unknown, fallback: string) {
  if (e instanceof ApiError) return e.errors ? Object.values(e.errors).flat().join(' ') : e.message
  return fallback
}

/**
 * Sprint 77.3: the firm's own data. "Download everything" gives a ZIP of every table and document;
 * "Close account" stops sign-in now and deletes the data after the DPA window.
 */
export default function FirmDataPanel() {
  const [days, setDays] = useState(90)
  const [busy, setBusy] = useState<'export' | 'close' | null>(null)
  const [msg, setMsg] = useState<string | null>(null)
  const [showClose, setShowClose] = useState(false)
  const [confirmName, setConfirmName] = useState('')
  const [reason, setReason] = useState('')
  const [closed, setClosed] = useState<CloseResult | null>(null)

  useEffect(() => {
    api<{ deletionDays: number }>('/api/firm/offboarding')
      .then(r => { if (r?.deletionDays) setDays(r.deletionDays) })
      .catch(() => { /* keep the default shown */ })
  }, [])

  const download = async () => {
    setBusy('export'); setMsg(null)
    try {
      const blob = await apiBlob('/api/firm/export')
      const url = URL.createObjectURL(blob)
      const a = document.createElement('a')
      a.href = url
      a.download = `cadesk-export-${new Date().toISOString().slice(0, 10)}.zip`
      document.body.appendChild(a)
      a.click()
      a.remove()
      setTimeout(() => URL.revokeObjectURL(url), 1000)
      setMsg('Export downloaded. It holds all of your clients\' data: store it securely.')
    } catch (e) {
      setMsg(errorText(e, 'Could not create the export.'))
    } finally {
      setBusy(null)
    }
  }

  const closeAccount = async () => {
    setBusy('close'); setMsg(null)
    try {
      const r = await api<CloseResult>('/api/firm/close', {
        method: 'POST',
        body: JSON.stringify({ confirmFirmName: confirmName, reason: reason || null }),
      })
      setClosed(r)
      // the session can't be refreshed any more; go back to the sign-in page shortly
      setTimeout(() => window.location.assign('/'), 8000)
    } catch (e) {
      setMsg(errorText(e, 'Could not close the account.'))
    } finally {
      setBusy(null)
    }
  }

  if (closed) {
    return (
      <section className="card">
        <h2>Account closed</h2>
        <p>
          Nobody in the firm can sign in any more. All data and documents will be deleted on{' '}
          <strong>{new Date(closed.deletionDueAt).toLocaleDateString()}</strong>. Every partner has been emailed.
        </p>
        <p className="muted small">If this was a mistake, contact CaDesk support before that date.</p>
      </section>
    )
  }

  return (
    <section className="card">
      <h2>Your firm's data</h2>
      <p className="muted small">
        Download everything CaDesk holds for your firm: every desk's records (one file per table) and every stored
        document. Passwords and two-step sign-in secrets are not included.
      </p>
      <button onClick={download} disabled={busy !== null}>
        {busy === 'export' ? 'Preparing export…' : 'Download all data (ZIP)'}
      </button>

      <hr />
      {!showClose ? (
        <button className="ghost danger" onClick={() => setShowClose(true)}>Close this account…</button>
      ) : (
        <div className="grid" role="group" aria-label="Close account">
          <p className="small">
            Closing stops sign-in for everyone in the firm <strong>immediately</strong>. After {days} days all data and
            documents are permanently deleted. Download the export first: records you must keep by law (audit papers,
            invoices, registers) are your responsibility.
          </p>
          <label>
            Type the firm name to confirm
            <input value={confirmName} onChange={e => setConfirmName(e.target.value)} autoComplete="off" />
          </label>
          <label>
            Reason (optional)
            <input value={reason} onChange={e => setReason(e.target.value)} maxLength={500} />
          </label>
          <div>
            <button className="danger" onClick={closeAccount} disabled={busy !== null || confirmName.trim() === ''}>
              {busy === 'close' ? 'Closing…' : 'Close account'}
            </button>{' '}
            <button className="ghost" onClick={() => { setShowClose(false); setConfirmName('') }}>Cancel</button>
          </div>
        </div>
      )}
      {msg && <p className="small">{msg}</p>}
    </section>
  )
}
