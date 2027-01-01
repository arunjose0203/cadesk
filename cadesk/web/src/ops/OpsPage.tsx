import { useCallback, useEffect, useState, type FormEvent } from 'react'
import {
  friendlyErrorMessage,
  opsApi,
  setOpsAccessToken,
  type OpsFirmDetail,
  type OpsFirmSummary,
  type OpsLoginResponse,
  type OpsOperatorDto,
  type OpsProblemReportRow
} from '../api'

type Tab = 'firms' | 'reports'

const PLAN_OPTIONS = ['STARTER', 'GROWTH', 'ENTERPRISE', 'DEMO', 'DEV', 'INTERNAL']

function fmtDate(iso?: string | null) {
  if (!iso) return '—'
  const d = new Date(iso)
  return Number.isNaN(d.getTime()) ? iso : d.toLocaleDateString('en-IN', { day: '2-digit', month: 'short', year: 'numeric' })
}

function fmtDateTime(iso?: string | null) {
  if (!iso) return '—'
  const d = new Date(iso)
  return Number.isNaN(d.getTime())
    ? iso
    : d.toLocaleString('en-IN', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' })
}

export default function OpsPage() {
  const [operator, setOperator] = useState<OpsOperatorDto | null>(null)
  const [challenge, setChallenge] = useState<OpsLoginResponse | null>(null)
  const [recoveryCodes, setRecoveryCodes] = useState<string[] | null>(null)

  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [mfaCode, setMfaCode] = useState('')
  const [authBusy, setAuthBusy] = useState(false)
  const [authError, setAuthError] = useState<string | null>(null)

  const [tab, setTab] = useState<Tab>('firms')
  const [notice, setNotice] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null)

  const [query, setQuery] = useState('')
  const [statusFilter, setStatusFilter] = useState('')
  const [planFilter, setPlanFilter] = useState('')
  const [firms, setFirms] = useState<OpsFirmSummary[]>([])
  const [loadingFirms, setLoadingFirms] = useState(false)

  const [selectedFirmId, setSelectedFirmId] = useState<string | null>(null)
  const [firmDetail, setFirmDetail] = useState<OpsFirmDetail | null>(null)
  const [loadingDetail, setLoadingDetail] = useState(false)
  const [actionBusy, setActionBusy] = useState(false)

  const [targetPlan, setTargetPlan] = useState('GROWTH')
  const [extendDays, setExtendDays] = useState('14')
  const [suspendReason, setSuspendReason] = useState('')

  const [reportFilter, setReportFilter] = useState<'open' | 'resolved' | ''>('open')
  const [reports, setReports] = useState<OpsProblemReportRow[]>([])
  const [loadingReports, setLoadingReports] = useState(false)

  const loadFirms = useCallback(async () => {
    setLoadingFirms(true)
    try {
      const list = await opsApi.searchFirms({
        q: query.trim() || undefined,
        status: statusFilter || undefined,
        plan: planFilter || undefined,
        limit: 50
      })
      setFirms(list)
    } catch (err) {
      setNotice({ kind: 'err', text: friendlyErrorMessage(err, 'Could not load firms.') })
    } finally {
      setLoadingFirms(false)
    }
  }, [query, statusFilter, planFilter])

  const loadFirmDetail = useCallback(async (firmId: string) => {
    setLoadingDetail(true)
    try {
      const detail = await opsApi.getFirm(firmId)
      setFirmDetail(detail)
      setTargetPlan(detail.summary.planCode)
    } catch (err) {
      setNotice({ kind: 'err', text: friendlyErrorMessage(err, 'Could not load firm detail.') })
    } finally {
      setLoadingDetail(false)
    }
  }, [])

  const loadReports = useCallback(async () => {
    setLoadingReports(true)
    try {
      const rows = await opsApi.listProblemReports(reportFilter || undefined, 80)
      setReports(rows)
    } catch (err) {
      setNotice({ kind: 'err', text: friendlyErrorMessage(err, 'Could not load problem reports.') })
    } finally {
      setLoadingReports(false)
    }
  }, [reportFilter])

  useEffect(() => {
    if (!operator) return
    if (tab === 'firms') void loadFirms()
    else void loadReports()
  }, [operator, tab, loadFirms, loadReports])

  async function handleLogin(e: FormEvent) {
    e.preventDefault()
    setAuthError(null)
    setAuthBusy(true)
    try {
      const res = await opsApi.login(email, password)
      setChallenge(res)
      setMfaCode('')
    } catch (err) {
      setAuthError(friendlyErrorMessage(err, 'Sign-in failed.'))
    } finally {
      setAuthBusy(false)
    }
  }

  async function handleVerifyMfa(e: FormEvent) {
    e.preventDefault()
    if (!challenge) return
    setAuthError(null)
    setAuthBusy(true)
    try {
      const session = await opsApi.verifyMfa(challenge.mfaToken, mfaCode)
      setOpsAccessToken(session.accessToken)
      setOperator(session.operator)
      setChallenge(null)
      setRecoveryCodes(session.recoveryCodes ?? null)
    } catch (err) {
      setAuthError(friendlyErrorMessage(err, 'Verification code invalid.'))
    } finally {
      setAuthBusy(false)
    }
  }

  function handleSignOut() {
    setOpsAccessToken(null)
    setOperator(null)
    setChallenge(null)
    setRecoveryCodes(null)
    setFirmDetail(null)
    setSelectedFirmId(null)
    setPassword('')
    setMfaCode('')
  }

  async function runFirmAction(work: () => Promise<string>) {
    if (!firmDetail) return
    setActionBusy(true)
    setNotice(null)
    try {
      const msg = await work()
      setNotice({ kind: 'ok', text: msg })
      await Promise.all([loadFirmDetail(firmDetail.summary.id), loadFirms()])
    } catch (err) {
      setNotice({ kind: 'err', text: friendlyErrorMessage(err, 'Operator action failed.') })
    } finally {
      setActionBusy(false)
    }
  }

  async function handleToggleReport(report: OpsProblemReportRow) {
    const next = report.status === 'open' ? 'resolved' : 'open'
    setNotice(null)
    try {
      const res = await opsApi.setProblemReportStatus(report.id, next)
      setNotice({ kind: 'ok', text: res.message })
      await loadReports()
    } catch (err) {
      setNotice({ kind: 'err', text: friendlyErrorMessage(err, 'Could not update report status.') })
    }
  }

  if (!operator) {
    return (
      <div style={{ minHeight: '100vh', background: '#0f172a', color: '#f8fafc', display: 'flex', alignItems: 'center', justifyContent: 'center', padding: 24 }}>
        <div style={{ width: '100%', maxWidth: 440, background: '#1e293b', border: '1px solid #334155', borderRadius: 12, padding: 28 }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 18 }}>
            <div>
              <div style={{ fontSize: 12, textTransform: 'uppercase', letterSpacing: 1, color: '#38bdf8', fontWeight: 700 }}>CaDesk Internal</div>
              <h1 style={{ fontSize: 22, margin: '4px 0 0', fontWeight: 700 }}>Operator Console</h1>
            </div>
            <a href="/" style={{ fontSize: 12, color: '#94a3b8', textDecoration: 'none' }}>Back to site</a>
          </div>

          {authError && (
            <div role="alert" style={{ background: '#450a0a', border: '1px solid #dc2626', color: '#fecaca', borderRadius: 8, padding: '10px 12px', fontSize: 13, marginBottom: 16 }}>
              {authError}
            </div>
          )}

          {!challenge ? (
            <form onSubmit={handleLogin}>
              <p style={{ fontSize: 13, color: '#94a3b8', marginTop: 0 }}>
                Restricted to allowlisted operator networks and hardware/TOTP two-step verification.
              </p>
              <label style={{ display: 'block', marginBottom: 12, fontSize: 13 }}>
                <span style={{ display: 'block', marginBottom: 4, color: '#cbd5e1' }}>Operator Email</span>
                <input
                  type="email"
                  required
                  value={email}
                  onChange={e => setEmail(e.target.value)}
                  placeholder="ops@cadesk.in"
                  style={{ width: '100%', padding: '9px 10px', borderRadius: 6, border: '1px solid #475569', background: '#0f172a', color: '#f8fafc', boxSizing: 'border-box' }}
                />
              </label>
              <label style={{ display: 'block', marginBottom: 16, fontSize: 13 }}>
                <span style={{ display: 'block', marginBottom: 4, color: '#cbd5e1' }}>Password</span>
                <input
                  type="password"
                  required
                  value={password}
                  onChange={e => setPassword(e.target.value)}
                  style={{ width: '100%', padding: '9px 10px', borderRadius: 6, border: '1px solid #475569', background: '#0f172a', color: '#f8fafc', boxSizing: 'border-box' }}
                />
              </label>
              <button
                type="submit"
                disabled={authBusy}
                style={{ width: '100%', padding: '10px 14px', borderRadius: 6, border: 'none', background: '#0284c7', color: '#fff', fontWeight: 700, cursor: 'pointer' }}
              >
                {authBusy ? 'Checking credentials...' : 'Continue to 2FA'}
              </button>
            </form>
          ) : (
            <form onSubmit={handleVerifyMfa}>
              {challenge.status === 'mfa_setup_required' && challenge.secret && (
                <div style={{ background: '#0f172a', border: '1px solid #334155', borderRadius: 8, padding: 12, marginBottom: 14, fontSize: 12 }}>
                  <div style={{ fontWeight: 700, color: '#38bdf8', marginBottom: 6 }}>First-time 2FA Enrollment</div>
                  <div style={{ color: '#cbd5e1', marginBottom: 6 }}>Add this TOTP secret to your authenticator app:</div>
                  <code style={{ display: 'block', background: '#1e293b', padding: 8, borderRadius: 4, wordBreak: 'break-all', color: '#f8fafc' }}>
                    {challenge.secret}
                  </code>
                </div>
              )}
              <p style={{ fontSize: 13, color: '#cbd5e1', marginTop: 0 }}>
                Enter the 6-digit authenticator code (or a recovery code) for <strong>{challenge.operator.email}</strong>.
              </p>
              <label style={{ display: 'block', marginBottom: 16, fontSize: 13 }}>
                <span style={{ display: 'block', marginBottom: 4, color: '#cbd5e1' }}>Verification Code</span>
                <input
                  type="text"
                  required
                  autoFocus
                  value={mfaCode}
                  onChange={e => setMfaCode(e.target.value)}
                  placeholder="123456"
                  style={{ width: '100%', padding: '9px 10px', borderRadius: 6, border: '1px solid #475569', background: '#0f172a', color: '#f8fafc', fontFamily: 'monospace', letterSpacing: 2, boxSizing: 'border-box' }}
                />
              </label>
              <div style={{ display: 'flex', gap: 10 }}>
                <button
                  type="button"
                  onClick={() => { setChallenge(null); setAuthError(null) }}
                  style={{ flex: 1, padding: '10px', borderRadius: 6, border: '1px solid #475569', background: 'transparent', color: '#cbd5e1', cursor: 'pointer' }}
                >
                  Back
                </button>
                <button
                  type="submit"
                  disabled={authBusy}
                  style={{ flex: 2, padding: '10px', borderRadius: 6, border: 'none', background: '#0284c7', color: '#fff', fontWeight: 700, cursor: 'pointer' }}
                >
                  {authBusy ? 'Verifying...' : 'Verify & Open Console'}
                </button>
              </div>
            </form>
          )}
        </div>
      </div>
    )
  }

  return (
    <div style={{ minHeight: '100vh', background: '#f8fafc', color: '#0f172a' }}>
      <header style={{ background: '#0f172a', color: '#f8fafc', padding: '14px 24px', display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 12 }}>
        <div style={{ display: 'flex', alignItems: 'center', gap: 16 }}>
          <strong style={{ fontSize: 16 }}>CaDesk Operator Console</strong>
          <nav style={{ display: 'flex', gap: 8 }}>
            <button
              type="button"
              onClick={() => setTab('firms')}
              style={{
                padding: '6px 14px',
                borderRadius: 6,
                border: 'none',
                cursor: 'pointer',
                fontWeight: 600,
                background: tab === 'firms' ? '#0284c7' : '#1e293b',
                color: '#f8fafc'
              }}
            >
              Firms &amp; Subscriptions
            </button>
            <button
              type="button"
              onClick={() => setTab('reports')}
              style={{
                padding: '6px 14px',
                borderRadius: 6,
                border: 'none',
                cursor: 'pointer',
                fontWeight: 600,
                background: tab === 'reports' ? '#0284c7' : '#1e293b',
                color: '#f8fafc'
              }}
            >
              Problem Reports
            </button>
          </nav>
        </div>
        <div style={{ display: 'flex', alignItems: 'center', gap: 12, fontSize: 13 }}>
          <span style={{ color: '#cbd5e1' }}>{operator.name} ({operator.email})</span>
          <button
            type="button"
            onClick={handleSignOut}
            style={{ padding: '6px 12px', borderRadius: 6, border: '1px solid #475569', background: 'transparent', color: '#f8fafc', cursor: 'pointer' }}
          >
            Sign out
          </button>
        </div>
      </header>

      <main style={{ maxWidth: 1320, margin: '0 auto', padding: 24 }}>
        {recoveryCodes && recoveryCodes.length > 0 && (
          <div style={{ background: '#eff6ff', border: '1px solid #60a5fa', borderRadius: 8, padding: 16, marginBottom: 16 }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
              <strong style={{ color: '#1e3a8a' }}>Save your one-time operator MFA recovery codes</strong>
              <button type="button" onClick={() => setRecoveryCodes(null)} style={{ border: 'none', background: 'transparent', cursor: 'pointer', color: '#1e3a8a', fontWeight: 700 }}>
                Dismiss
              </button>
            </div>
            <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8, marginTop: 10 }}>
              {recoveryCodes.map(code => (
                <code key={code} style={{ background: '#fff', border: '1px solid #bfdbfe', padding: '4px 8px', borderRadius: 4, fontSize: 13 }}>{code}</code>
              ))}
            </div>
          </div>
        )}

        {notice && (
          <div
            role="status"
            style={{
              background: notice.kind === 'ok' ? '#ecfdf5' : '#fef2f2',
              border: `1px solid ${notice.kind === 'ok' ? '#10b981' : '#ef4444'}`,
              color: notice.kind === 'ok' ? '#065f46' : '#991b1b',
              borderRadius: 8,
              padding: '10px 14px',
              marginBottom: 16,
              fontSize: 13
            }}
          >
            {notice.text}
          </div>
        )}

        {tab === 'firms' ? (
          <div style={{ display: 'grid', gridTemplateColumns: firmDetail ? '1.1fr 1.2fr' : '1fr', gap: 20, alignItems: 'start' }}>
            <section style={{ background: '#fff', border: '1px solid #e2e8f0', borderRadius: 8, padding: 16 }}>
              <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginBottom: 14 }}>
                <input
                  type="search"
                  value={query}
                  onChange={e => setQuery(e.target.value)}
                  placeholder="Search firm name or user email..."
                  style={{ flex: 2, minWidth: 200, padding: '8px 10px', borderRadius: 6, border: '1px solid #cbd5e1' }}
                />
                <select value={statusFilter} onChange={e => setStatusFilter(e.target.value)} style={{ padding: '8px', borderRadius: 6, border: '1px solid #cbd5e1' }}>
                  <option value="">All Statuses</option>
                  <option value="trial">Trial</option>
                  <option value="active">Active</option>
                  <option value="suspended">Suspended</option>
                  <option value="closed">Closed</option>
                </select>
                <select value={planFilter} onChange={e => setPlanFilter(e.target.value)} style={{ padding: '8px', borderRadius: 6, border: '1px solid #cbd5e1' }}>
                  <option value="">All Plans</option>
                  {PLAN_OPTIONS.map(p => <option key={p} value={p}>{p}</option>)}
                </select>
                <button type="button" onClick={() => void loadFirms()} style={{ padding: '8px 14px', borderRadius: 6, border: 'none', background: '#0f172a', color: '#fff', fontWeight: 600, cursor: 'pointer' }}>
                  Refresh
                </button>
              </div>

              {loadingFirms ? (
                <p style={{ color: '#64748b', fontSize: 13 }}>Loading firms...</p>
              ) : firms.length === 0 ? (
                <p style={{ color: '#64748b', fontSize: 13 }}>No firms matched the current filter.</p>
              ) : (
                <div style={{ overflowX: 'auto' }}>
                  <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: 13 }}>
                    <thead>
                      <tr style={{ background: '#f1f5f9', textAlign: 'left', borderBottom: '1px solid #cbd5e1' }}>
                        <th style={{ padding: '8px 10px' }}>Firm</th>
                        <th style={{ padding: '8px 10px' }}>Plan</th>
                        <th style={{ padding: '8px 10px' }}>Status</th>
                        <th style={{ padding: '8px 10px', textAlign: 'right' }}>Users</th>
                        <th style={{ padding: '8px 10px', textAlign: 'right' }}>Clients</th>
                        <th style={{ padding: '8px 10px', textAlign: 'right' }}>Reports</th>
                      </tr>
                    </thead>
                    <tbody>
                      {firms.map(f => {
                        const selected = selectedFirmId === f.id
                        return (
                          <tr
                            key={f.id}
                            onClick={() => { setSelectedFirmId(f.id); void loadFirmDetail(f.id) }}
                            style={{
                              borderBottom: '1px solid #e2e8f0',
                              cursor: 'pointer',
                              background: selected ? '#e0f2fe' : '#fff'
                            }}
                          >
                            <td style={{ padding: '8px 10px' }}>
                              <div style={{ fontWeight: 600 }}>{f.name}</div>
                              <div style={{ fontSize: 11, color: '#64748b', fontFamily: 'monospace' }}>{f.id}</div>
                            </td>
                            <td style={{ padding: '8px 10px', fontWeight: 600 }}>{f.planCode}</td>
                            <td style={{ padding: '8px 10px' }}>
                              <span style={{
                                padding: '2px 8px',
                                borderRadius: 10,
                                fontSize: 11,
                                fontWeight: 600,
                                background: f.status === 'suspended' ? '#fee2e2' : f.status === 'active' ? '#dcfce7' : '#fef3c7',
                                color: f.status === 'suspended' ? '#991b1b' : f.status === 'active' ? '#166534' : '#92400e'
                              }}>
                                {f.status}
                              </span>
                            </td>
                            <td style={{ padding: '8px 10px', textAlign: 'right' }}>{f.activeUsers}</td>
                            <td style={{ padding: '8px 10px', textAlign: 'right' }}>{f.activeClients}</td>
                            <td style={{ padding: '8px 10px', textAlign: 'right' }}>{f.openProblemReports}</td>
                          </tr>
                        )
                      })}
                    </tbody>
                  </table>
                </div>
              )}
            </section>

            {selectedFirmId && (
              <section style={{ background: '#fff', border: '1px solid #e2e8f0', borderRadius: 8, padding: 18 }}>
                {loadingDetail || !firmDetail ? (
                  <p style={{ color: '#64748b', fontSize: 13 }}>Loading firm details...</p>
                ) : (
                  <div>
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', borderBottom: '1px solid #e2e8f0', paddingBottom: 12, marginBottom: 14 }}>
                      <div>
                        <h2 style={{ margin: 0, fontSize: 18 }}>{firmDetail.summary.name}</h2>
                        <div style={{ fontSize: 12, color: '#64748b', marginTop: 4 }}>
                          Plan: <strong>{firmDetail.summary.planCode}</strong> · Status: <strong>{firmDetail.summary.status}</strong> · Trial ends: <strong>{fmtDate(firmDetail.summary.trialEndsAt)}</strong>
                        </div>
                      </div>
                      <button type="button" onClick={() => { setSelectedFirmId(null); setFirmDetail(null) }} style={{ border: '1px solid #cbd5e1', background: '#fff', color: '#0f172a', borderRadius: 6, padding: '4px 10px', cursor: 'pointer' }}>
                        Close
                      </button>
                    </div>

                    <div style={{ display: 'grid', gap: 12, marginBottom: 18, background: '#f8fafc', padding: 12, borderRadius: 8, border: '1px solid #e2e8f0' }}>
                      <div style={{ display: 'flex', gap: 8, alignItems: 'center', flexWrap: 'wrap' }}>
                        <strong style={{ fontSize: 12, minWidth: 92 }}>Set Plan:</strong>
                        <select value={targetPlan} onChange={e => setTargetPlan(e.target.value)} style={{ padding: '6px 8px', borderRadius: 6, border: '1px solid #cbd5e1' }}>
                          {PLAN_OPTIONS.map(p => <option key={p} value={p}>{p}</option>)}
                        </select>
                        <button
                          type="button"
                          disabled={actionBusy}
                          onClick={() => void runFirmAction(async () => (await opsApi.setPlan(firmDetail.summary.id, targetPlan)).message)}
                          style={{ padding: '6px 12px', borderRadius: 6, border: 'none', background: '#0284c7', color: '#fff', fontWeight: 600, cursor: 'pointer' }}
                        >
                          Apply Plan
                        </button>
                      </div>

                      <div style={{ display: 'flex', gap: 8, alignItems: 'center', flexWrap: 'wrap' }}>
                        <strong style={{ fontSize: 12, minWidth: 92 }}>Extend Trial:</strong>
                        <input
                          type="number"
                          min={1}
                          max={365}
                          value={extendDays}
                          onChange={e => setExtendDays(e.target.value)}
                          style={{ width: 80, padding: '6px 8px', borderRadius: 6, border: '1px solid #cbd5e1' }}
                        />
                        <span style={{ fontSize: 12, color: '#64748b' }}>days</span>
                        <button
                          type="button"
                          disabled={actionBusy}
                          onClick={() => void runFirmAction(async () => {
                            const days = Math.max(1, Math.min(365, Number.parseInt(extendDays || '14', 10) || 14))
                            return (await opsApi.extendTrial(firmDetail.summary.id, days)).message
                          })}
                          style={{ padding: '6px 12px', borderRadius: 6, border: 'none', background: '#0f172a', color: '#fff', fontWeight: 600, cursor: 'pointer' }}
                        >
                          Extend Trial
                        </button>
                      </div>

                      <div style={{ display: 'flex', gap: 8, alignItems: 'center', flexWrap: 'wrap' }}>
                        <strong style={{ fontSize: 12, minWidth: 92 }}>Firm Access:</strong>
                        <input
                          type="text"
                          value={suspendReason}
                          onChange={e => setSuspendReason(e.target.value)}
                          placeholder="Reason for audit log..."
                          style={{ flex: 1, minWidth: 160, padding: '6px 8px', borderRadius: 6, border: '1px solid #cbd5e1' }}
                        />
                        {firmDetail.summary.status !== 'suspended' ? (
                          <button
                            type="button"
                            disabled={actionBusy || firmDetail.summary.status === 'closed'}
                            onClick={() => void runFirmAction(async () => (await opsApi.suspendFirm(firmDetail.summary.id, suspendReason || undefined)).message)}
                            style={{ padding: '6px 12px', borderRadius: 6, border: 'none', background: '#dc2626', color: '#fff', fontWeight: 600, cursor: 'pointer' }}
                          >
                            Suspend
                          </button>
                        ) : (
                          <button
                            type="button"
                            disabled={actionBusy}
                            onClick={() => void runFirmAction(async () => (await opsApi.unsuspendFirm(firmDetail.summary.id, suspendReason || undefined)).message)}
                            style={{ padding: '6px 12px', borderRadius: 6, border: 'none', background: '#16a34a', color: '#fff', fontWeight: 600, cursor: 'pointer' }}
                          >
                            Unsuspend
                          </button>
                        )}
                      </div>
                    </div>

                    <h3 style={{ fontSize: 14, margin: '0 0 8px' }}>Firm Users ({firmDetail.users.length})</h3>
                    <div style={{ overflowX: 'auto', marginBottom: 18 }}>
                      <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: 12 }}>
                        <thead>
                          <tr style={{ background: '#f1f5f9', textAlign: 'left', borderBottom: '1px solid #cbd5e1' }}>
                            <th style={{ padding: '6px 8px' }}>User</th>
                            <th style={{ padding: '6px 8px' }}>Verified</th>
                            <th style={{ padding: '6px 8px' }}>2FA</th>
                            <th style={{ padding: '6px 8px', textAlign: 'right' }}>Support Actions</th>
                          </tr>
                        </thead>
                        <tbody>
                          {firmDetail.users.map(u => (
                            <tr key={u.id} style={{ borderBottom: '1px solid #e2e8f0' }}>
                              <td style={{ padding: '6px 8px' }}>
                                <div style={{ fontWeight: 600 }}>{u.name}</div>
                                <div style={{ color: '#64748b' }}>{u.email} · {u.roles.join(', ')}</div>
                              </td>
                              <td style={{ padding: '6px 8px' }}>{u.emailVerified ? 'Yes' : 'Pending'}</td>
                              <td style={{ padding: '6px 8px' }}>{u.mfaEnabled ? 'Enabled' : 'Off'}</td>
                              <td style={{ padding: '6px 8px', textAlign: 'right', whiteSpace: 'nowrap' }}>
                                {!u.emailVerified && (
                                  <button
                                    type="button"
                                    disabled={actionBusy}
                                    onClick={() => void runFirmAction(async () => (await opsApi.resendVerification(firmDetail.summary.id, u.id)).message)}
                                    style={{ marginRight: 6, padding: '4px 8px', borderRadius: 4, border: '1px solid #0284c7', background: '#fff', color: '#0284c7', fontSize: 11, fontWeight: 600, cursor: 'pointer' }}
                                  >
                                    Resend Verification
                                  </button>
                                )}
                                <button
                                  type="button"
                                  disabled={actionBusy || !u.mfaEnabled}
                                  onClick={() => void runFirmAction(async () => (await opsApi.resetUserMfa(firmDetail.summary.id, u.id)).message)}
                                  style={{ padding: '4px 8px', borderRadius: 4, border: '1px solid #dc2626', background: '#fff', color: '#dc2626', fontSize: 11, fontWeight: 600, cursor: 'pointer', opacity: u.mfaEnabled ? 1 : 0.45 }}
                                >
                                  Reset 2FA
                                </button>
                              </td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>

                    <h3 style={{ fontSize: 14, margin: '0 0 8px' }}>Platform Admin Audit Trail</h3>
                    {firmDetail.recentAudits.length === 0 ? (
                      <p style={{ fontSize: 12, color: '#64748b', margin: 0 }}>No operator actions recorded for this firm yet.</p>
                    ) : (
                      <div style={{ maxHeight: 190, overflowY: 'auto', border: '1px solid #e2e8f0', borderRadius: 6 }}>
                        {firmDetail.recentAudits.map(a => (
                          <div key={a.id} style={{ padding: '6px 10px', borderBottom: '1px solid #f1f5f9', fontSize: 11 }}>
                            <div style={{ display: 'flex', justifyContent: 'space-between', color: '#334155', fontWeight: 600 }}>
                              <span>{a.entity}.{a.action}</span>
                              <span>{fmtDateTime(a.at)}</span>
                            </div>
                            {a.newValuesJson && <code style={{ color: '#64748b', display: 'block', marginTop: 2 }}>{a.newValuesJson}</code>}
                          </div>
                        ))}
                      </div>
                    )}
                  </div>
                )}
              </section>
            )}
          </div>
        ) : (
          <section style={{ background: '#fff', border: '1px solid #e2e8f0', borderRadius: 8, padding: 18 }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 14, gap: 12, flexWrap: 'wrap' }}>
              <h2 style={{ margin: 0, fontSize: 18 }}>Cross-Firm Problem Reports</h2>
              <div style={{ display: 'flex', gap: 8 }}>
                {(['open', 'resolved', ''] as const).map(s => (
                  <button
                    key={s || 'all'}
                    type="button"
                    onClick={() => setReportFilter(s)}
                    style={{
                      padding: '6px 12px',
                      borderRadius: 6,
                      border: '1px solid #cbd5e1',
                      background: reportFilter === s ? '#0f172a' : '#fff',
                      color: reportFilter === s ? '#fff' : '#0f172a',
                      fontWeight: 600,
                      cursor: 'pointer'
                    }}
                  >
                    {s === 'open' ? 'Open' : s === 'resolved' ? 'Resolved' : 'All'}
                  </button>
                ))}
              </div>
            </div>

            {loadingReports ? (
              <p style={{ color: '#64748b', fontSize: 13 }}>Loading problem reports...</p>
            ) : reports.length === 0 ? (
              <p style={{ color: '#64748b', fontSize: 13 }}>No problem reports in this view.</p>
            ) : (
              <div style={{ overflowX: 'auto' }}>
                <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: 13 }}>
                  <thead>
                    <tr style={{ background: '#f1f5f9', textAlign: 'left', borderBottom: '1px solid #cbd5e1' }}>
                      <th style={{ padding: '8px 10px' }}>Firm</th>
                      <th style={{ padding: '8px 10px' }}>Kind &amp; Page</th>
                      <th style={{ padding: '8px 10px' }}>Message</th>
                      <th style={{ padding: '8px 10px', textAlign: 'right' }}>Count</th>
                      <th style={{ padding: '8px 10px' }}>Last Seen</th>
                      <th style={{ padding: '8px 10px', textAlign: 'right' }}>Action</th>
                    </tr>
                  </thead>
                  <tbody>
                    {reports.map(r => (
                      <tr key={r.id} style={{ borderBottom: '1px solid #e2e8f0' }}>
                        <td style={{ padding: '8px 10px', fontWeight: 600 }}>{r.firmName}</td>
                        <td style={{ padding: '8px 10px', fontSize: 12 }}>
                          <div>{r.kind}</div>
                          {r.page && <code style={{ color: '#64748b' }}>{r.page}</code>}
                        </td>
                        <td style={{ padding: '8px 10px' }}>
                          <div>{r.message}</div>
                          {r.detail && <pre style={{ margin: '4px 0 0', fontSize: 11, color: '#64748b', whiteSpace: 'pre-wrap' }}>{r.detail}</pre>}
                        </td>
                        <td style={{ padding: '8px 10px', textAlign: 'right' }}>{r.occurrences}</td>
                        <td style={{ padding: '8px 10px', fontSize: 12 }}>{fmtDateTime(r.lastSeenAt)}</td>
                        <td style={{ padding: '8px 10px', textAlign: 'right' }}>
                          <button
                            type="button"
                            onClick={() => void handleToggleReport(r)}
                            style={{
                              padding: '5px 10px',
                              borderRadius: 6,
                              border: 'none',
                              background: r.status === 'open' ? '#16a34a' : '#475569',
                              color: '#fff',
                              fontWeight: 600,
                              cursor: 'pointer'
                            }}
                          >
                            {r.status === 'open' ? 'Mark Resolved' : 'Reopen'}
                          </button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>
        )}
      </main>
    </div>
  )
}
