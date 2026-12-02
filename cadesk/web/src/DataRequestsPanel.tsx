import { useCallback, useEffect, useState } from 'react'
import { api, ApiError } from './api'

type DataRequest = {
  id: string; kind: string; status: string; source: string; clientId: string | null
  requesterName: string; requesterEmail: string | null; requesterPhone: string | null
  details: string; resolution: string | null; dueAt: string; completedAt: string | null; createdAt: string; overdue: boolean
}

const KINDS: Record<string, string> = {
  access: 'See my data', correction: 'Correct my data', erasure: 'Erase my data', nomination: 'Nominate someone', grievance: 'Grievance',
}
const STATUS: Record<string, string> = { open: 'Open', in_progress: 'In progress', completed: 'Completed', rejected: 'Refused' }

function errorText(e: unknown, fallback: string) {
  if (e instanceof ApiError) return e.errors ? Object.values(e.errors).flat().join(' ') : e.message
  return fallback
}

/** Sprint 77.2: DPDP rights requests from clients (portal) or recorded by staff, each with a due date. */
export default function DataRequestsPanel() {
  const [rows, setRows] = useState<DataRequest[]>([])
  const [msg, setMsg] = useState<string | null>(null)
  const [draft, setDraft] = useState({ kind: 'access', requesterName: '', requesterEmail: '', details: '' })
  const [closing, setClosing] = useState<{ id: string; status: 'completed' | 'rejected'; resolution: string } | null>(null)

  const load = useCallback(async () => {
    try { setRows(await api<DataRequest[]>('/api/data-requests')) } catch (e) { setMsg(errorText(e, 'Could not load requests.')) }
  }, [])
  useEffect(() => { void load() }, [load])

  const record = async () => {
    setMsg(null)
    try {
      await api('/api/data-requests', {
        method: 'POST',
        body: JSON.stringify({ ...draft, requesterEmail: draft.requesterEmail || null, requesterPhone: null, clientId: null }),
      })
      setDraft({ kind: 'access', requesterName: '', requesterEmail: '', details: '' })
      await load()
    } catch (e) { setMsg(errorText(e, 'Could not record the request.')) }
  }

  const update = async (id: string, status: string, resolution: string | null) => {
    setMsg(null)
    try {
      await api(`/api/data-requests/${id}`, { method: 'PUT', body: JSON.stringify({ status, resolution }) })
      setClosing(null)
      await load()
    } catch (e) { setMsg(errorText(e, 'Could not update the request.')) }
  }

  const open = rows.filter(r => r.status === 'open' || r.status === 'in_progress')
  return (
    <section className="card">
      <h2>Data protection requests</h2>
      <p className="muted small">
        Under the DPDP Act your clients can ask to see, correct or erase their personal data, nominate someone, or
        raise a grievance. Requests from the client portal appear here; record ones received by email or phone so the
        30-day clock starts. {open.length > 0 && <strong>{open.length} open.</strong>}
      </p>
      <table>
        <thead><tr><th>Received</th><th>Request</th><th>From</th><th>Due</th><th>Status</th><th /></tr></thead>
        <tbody>
          {rows.map(r => (
            <tr key={r.id}>
              <td className="small">{new Date(r.createdAt).toLocaleDateString()}</td>
              <td><strong>{KINDS[r.kind] ?? r.kind}</strong><div className="small">{r.details}</div>
                {r.resolution && <div className="small muted">Outcome: {r.resolution}</div>}</td>
              <td className="small">{r.requesterName}{r.requesterEmail ? ` · ${r.requesterEmail}` : ''} ({r.source})</td>
              <td className={r.overdue ? 'danger small' : 'small'}>{new Date(r.dueAt).toLocaleDateString()}{r.overdue ? ' · overdue' : ''}</td>
              <td>{STATUS[r.status] ?? r.status}</td>
              <td>
                {r.status === 'open' && <button className="ghost" onClick={() => update(r.id, 'in_progress', null)}>Start</button>}
                {(r.status === 'open' || r.status === 'in_progress') && (
                  <button className="ghost" onClick={() => setClosing({ id: r.id, status: 'completed', resolution: '' })}>Close…</button>
                )}
              </td>
            </tr>
          ))}
          {rows.length === 0 && <tr><td colSpan={6} className="muted">No requests yet.</td></tr>}
        </tbody>
      </table>

      {closing && (
        <div className="grid" role="group" aria-label="Close request">
          <select value={closing.status} onChange={e => setClosing({ ...closing, status: e.target.value as 'completed' | 'rejected' })}>
            <option value="completed">Completed</option>
            <option value="rejected">Refused (with reason)</option>
          </select>
          <input placeholder="What was done, or why it was refused" value={closing.resolution}
            onChange={e => setClosing({ ...closing, resolution: e.target.value })} maxLength={4000} />
          <button onClick={() => update(closing.id, closing.status, closing.resolution)} disabled={!closing.resolution.trim()}>Save</button>
          <button className="ghost" onClick={() => setClosing(null)}>Cancel</button>
        </div>
      )}

      <h3>Record a request received outside the portal</h3>
      <div className="grid">
        <select value={draft.kind} onChange={e => setDraft({ ...draft, kind: e.target.value })}>
          {Object.entries(KINDS).map(([k, label]) => <option key={k} value={k}>{label}</option>)}
        </select>
        <input placeholder="Requester name" value={draft.requesterName} onChange={e => setDraft({ ...draft, requesterName: e.target.value })} />
        <input placeholder="Email (optional)" value={draft.requesterEmail} onChange={e => setDraft({ ...draft, requesterEmail: e.target.value })} />
        <input placeholder="What they asked for" value={draft.details} onChange={e => setDraft({ ...draft, details: e.target.value })} maxLength={4000} />
        <button onClick={record} disabled={!draft.requesterName.trim() || !draft.details.trim()}>Record request</button>
      </div>
      {msg && <p className="small">{msg}</p>}
    </section>
  )
}
