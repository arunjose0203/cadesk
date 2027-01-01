import { useCallback, useEffect, useRef, useState } from 'react'
import { HtmlPreviewModal } from './components/HtmlPreview'
import {
  securityComplianceApi,
  type SecurityAssessmentSummaryDto,
  type SecurityControlEvidenceDto
} from './api'
import { currentFinancialYear } from './shell/prefs'

const CURRENT_YEAR = currentFinancialYear().fy

/** The current year first, back to 2024-25, the first year kept here. */
const YEARS = Array.from({ length: Math.max(1, Number(CURRENT_YEAR.slice(0, 4)) - 2023) }, (_, i) => {
  const start = Number(CURRENT_YEAR.slice(0, 4)) - i
  return `${start}-${String((start + 1) % 100).padStart(2, '0')}`
})

const STATUS_LABELS: Record<string, string> = {
  Compliant: 'MET',
  PartiallyCompliant: 'PARTLY MET',
  UnderReview: 'NOT REVIEWED',
  NotApplicable: 'NOT APPLICABLE'
}

export default function SecurityComplianceVaultPage() {
  const [summary, setSummary] = useState<SecurityAssessmentSummaryDto | null>(null)
  const [controls, setControls] = useState<SecurityControlEvidenceDto[]>([])
  const [year, setYear] = useState<string>(CURRENT_YEAR)
  const latestLoad = useRef(0)
  const [selectedCategory, setSelectedCategory] = useState<string>('All')
  const [loading, setLoading] = useState<boolean>(true)
  const [busy, setBusy] = useState<boolean>(false)
  const [actionMessage, setActionMessage] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  // Edit Evidence Modal State
  const [editingControl, setEditingControl] = useState<SecurityControlEvidenceDto | null>(null)
  const [editStatus, setEditStatus] = useState<string>('Compliant')
  const [editNotes, setEditNotes] = useState<string>('')

  // Partner Attestation Modal State
  const [showCertifyModal, setShowCertifyModal] = useState<boolean>(false)
  const [partnerName, setPartnerName] = useState<string>('')
  const [membershipNo, setMembershipNo] = useState<string>('')
  const [whitepaperHtml, setWhitepaperHtml] = useState<string | null>(null)

  const loadData = useCallback(async () => {
    const load = ++latestLoad.current // a slower answer for a year left behind is dropped
    try {
      setLoading(true)
      const sum = await securityComplianceApi.getSummary(year)
      const list = await securityComplianceApi.getControls(year, selectedCategory)
      if (load !== latestLoad.current) return
      setSummary(sum)
      setControls(list)
      setError(null)
    } catch (err: unknown) {
      if (load !== latestLoad.current) return
      setSummary(null)
      setError(err instanceof Error ? err.message : 'Failed to load security compliance vault data.')
    } finally {
      if (load === latestLoad.current) setLoading(false)
    }
  }, [selectedCategory, year])

  useEffect(() => {
    loadData()
  }, [loadData])

  async function handleRunContinuousAudit() {
    try {
      setBusy(true)
      setActionMessage(null)
      const res = await securityComplianceApi.runTelemetryAudit(year)
      setActionMessage(`Checked ${res.evaluatedSignals.length} controls automatically. Overall score: ${res.overallScore}%.`)
      await loadData()
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'The automatic checks failed.')
    } finally {
      setBusy(false)
    }
  }

  async function handleSaveEvidence(e: React.FormEvent) {
    e.preventDefault()
    if (!editingControl) return
    try {
      setBusy(true)
      await securityComplianceApi.updateEvidence(editingControl.controlCode, {
        status: editStatus,
        evidenceNotes: editNotes,
        assessmentPeriod: year
      })
      setEditingControl(null)
      setActionMessage(`Updated evidence notes for control ${editingControl.controlCode}.`)
      await loadData()
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Failed to update control evidence.')
    } finally {
      setBusy(false)
    }
  }

  async function handleCertify(e: React.FormEvent) {
    e.preventDefault()
    try {
      setBusy(true)
      await securityComplianceApi.certify({
        partnerName: partnerName.trim(),
        membershipNumber: membershipNo.trim(),
        assessmentPeriod: year
      })
      setShowCertifyModal(false)
      setActionMessage(`Signed off by ${partnerName} (ICAI #${membershipNo}).`)
      await loadData()
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Certification failed.')
    } finally {
      setBusy(false)
    }
  }

  async function handleExportWhitepaper() {
    try {
      setBusy(true)
      const html = await securityComplianceApi.getWhitepaperHtml(year)
      setWhitepaperHtml(html)
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Failed to generate security whitepaper.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div style={{ maxWidth: '1280px', margin: '0 auto', padding: '24px 16px', fontFamily: "'Inter', sans-serif" }}>
      {/* Top Header */}
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', marginBottom: '24px' }}>
        <div>
          <div style={{ display: 'flex', alignItems: 'center', gap: '10px', marginBottom: '6px' }}>
            <span style={{ fontSize: '26px' }}>🛡️</span>
            <h1 style={{ fontSize: '24px', fontWeight: 800, margin: 0, color: 'var(--text)' }}>
              Security Controls &amp; Data Protection Vault
            </h1>
            <span style={{ fontSize: '11px', background: 'var(--success-bg)', color: 'var(--success)', padding: '3px 8px', borderRadius: '4px', fontWeight: 700 }}>
              CONTROLS ALIGNED TO ISO/IEC 27001
            </span>
            <span style={{ fontSize: '11px', background: 'var(--accent-subtle)', color: 'var(--accent)', padding: '3px 8px', borderRadius: '4px', fontWeight: 700 }}>
              SOC 2 ALIGNED
            </span>
            <span style={{ fontSize: '11px', background: 'var(--warning-bg)', color: 'var(--warning-text)', padding: '3px 8px', borderRadius: '4px', fontWeight: 700 }}>
              DPDP ACT 2023
            </span>
          </div>
          <p style={{ margin: 0, color: 'var(--muted)', fontSize: '14px' }}>
            Record how each security control is met, check what can be checked automatically, and export the result for client vendor assessments and peer review.
          </p>
        </div>

        <div style={{ display: 'flex', gap: '10px', alignItems: 'center' }}>
          <select
            aria-label="Assessment year"
            value={year}
            onChange={e => { setYear(e.target.value); setActionMessage(null) }}
            disabled={busy}
            style={{ padding: '8px 10px', background: 'var(--card)', color: 'var(--text)', border: '1px solid var(--border-subtle)', borderRadius: '6px', fontSize: '13px', fontWeight: 600, width: 'auto' }}
          >
            {YEARS.map(y => <option key={y} value={y}>{y}</option>)}
          </select>
          <button
            onClick={handleRunContinuousAudit}
            disabled={loading || busy}
            style={{ padding: '9px 16px', background: '#0284c7', color: '#fff', border: 'none', borderRadius: '6px', fontSize: '13px', fontWeight: 700, cursor: 'pointer', display: 'flex', alignItems: 'center', gap: '6px' }}
          >
            <span>⚡ Run Automatic Checks</span>
          </button>

          <button
            onClick={handleExportWhitepaper}
            disabled={loading || busy}
            style={{ padding: '9px 16px', background: '#0f172a', color: '#fff', border: 'none', borderRadius: '6px', fontSize: '13px', fontWeight: 700, cursor: 'pointer', display: 'flex', alignItems: 'center', gap: '6px' }}
          >
            <span>📄 Export Security Whitepaper</span>
          </button>

          <button
            onClick={() => setShowCertifyModal(true)}
            disabled={loading || busy}
            style={{ padding: '9px 16px', background: 'var(--card-subtle)', border: '1px solid var(--border-subtle)', borderRadius: '6px', fontSize: '13px', fontWeight: 600, color: 'var(--text-secondary)', cursor: 'pointer' }}
          >
            <span>✍️ Partner Sign-Off</span>
          </button>
        </div>
      </div>

      {/* Notifications */}
      {actionMessage && (
        <div style={{ background: 'var(--success-bg)', border: '1px solid var(--success-border)', color: 'var(--success-text)', padding: '12px 16px', borderRadius: '6px', marginBottom: '20px', fontSize: '13px', display: 'flex', justifyContent: 'space-between' }}>
          <span>✓ {actionMessage}</span>
          <button onClick={() => setActionMessage(null)} style={{ background: 'none', border: 'none', color: 'var(--success-text)', cursor: 'pointer', fontWeight: 700 }}>✕</button>
        </div>
      )}

      {error && (
        <div style={{ background: 'var(--error-bg)', border: '1px solid var(--error-border)', color: 'var(--error-text)', padding: '12px 16px', borderRadius: '6px', marginBottom: '20px', fontSize: '13px', display: 'flex', justifyContent: 'space-between' }}>
          <span>⚠️ {error}</span>
          <button onClick={() => setError(null)} style={{ background: 'none', border: 'none', color: 'var(--error-text)', cursor: 'pointer', fontWeight: 700 }}>✕</button>
        </div>
      )}

      {/* High-Level Scorecards */}
      <div style={{ display: 'grid', gridTemplateColumns: '1.2fr 2fr', gap: '20px', marginBottom: '28px' }}>
        {/* Overall Score Box */}
        <div style={{ background: 'var(--card)', border: '1px solid var(--border)', borderRadius: '8px', padding: '24px', display: 'flex', flexDirection: 'column', justifyContent: 'space-between' }}>
          <div>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '12px' }}>
              <span style={{ fontSize: '12px', fontWeight: 700, color: 'var(--muted)', textTransform: 'uppercase' }}>Overall Enterprise Posture</span>
              <span style={{
                padding: '3px 8px',
                borderRadius: '4px',
                fontSize: '11px',
                fontWeight: 700,
                background: summary?.status === 'Certified' ? 'var(--success-bg)' : 'var(--accent-subtle)',
                color: summary?.status === 'Certified' ? 'var(--success)' : 'var(--accent)'
              }}>
                {summary?.status === 'Certified' ? 'PARTNER SIGNED OFF' : 'NOT SIGNED OFF'}
              </span>
            </div>

            <div style={{ display: 'flex', alignItems: 'baseline', gap: '8px', marginBottom: '6px' }}>
              <span style={{ fontSize: '48px', fontWeight: 900, color: 'var(--text)', letterSpacing: '-1px' }}>
                {summary ? `${summary.overallScorePercentage}%` : '–'}
              </span>
              <span style={{ fontSize: '14px', color: 'var(--muted)', fontWeight: 600 }}>Compliance Rating</span>
            </div>

            <div style={{ fontSize: '13px', color: 'var(--text-secondary)', marginBottom: '16px' }}>
              {summary
                ? `${summary.compliantControlsCount} of ${summary.totalControlsCount} controls met · ${summary.partiallyCompliantCount} partly met · ${summary.underReviewCount} not reviewed`
                : loading ? 'Loading scores…' : 'Scores could not be loaded'}
            </div>
          </div>

          <div style={{ borderTop: '1px solid var(--border)', paddingTop: '14px', fontSize: '12px', color: 'var(--muted)' }}>
            <div>Last checked: <b>{summary?.lastEvaluatedAt ? new Date(summary.lastEvaluatedAt).toLocaleString() : summary ? 'not yet' : '–'}</b></div>
            {summary?.status === 'Certified' && summary.certifiedByPartner && (
              <div style={{ marginTop: '4px' }}>
                Signed off by: <b>{summary.certifiedByPartner}</b> (ICAI #{summary.partnerMembershipNo})
              </div>
            )}
          </div>
        </div>

        {/* 5 Pillar Meters */}
        <div style={{ background: 'var(--card)', border: '1px solid var(--border)', borderRadius: '8px', padding: '24px' }}>
          <div style={{ fontSize: '13px', fontWeight: 700, color: 'var(--text)', marginBottom: '16px' }}>
            Scores by area (a control that has not been reviewed scores zero)
          </div>

          <div style={{ display: 'flex', flexDirection: 'column', gap: '14px' }}>
            {[
              { label: 'Access Control (ISO A.5/A.9, SOC 2 CC6.1)', score: summary?.accessControlScore },
              { label: 'Cryptography (ISO A.8.24, SOC 2 CC6.6)', score: summary?.cryptographyScore },
              { label: 'Operations Security (ISO A.8.7, SOC 2 CC7.1)', score: summary?.operationsScore },
              { label: 'Physical & Cloud Infrastructure (ISO A.7, SOC 2 CC6.4)', score: summary?.physicalScore },
              { label: 'Privacy & DPDP 2023 (SOC 2 Privacy P1)', score: summary?.privacyScore }
            ].map((p, idx) => (
              <div key={idx}>
                <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '12px', fontWeight: 600, marginBottom: '4px' }}>
                  <span style={{ color: 'var(--text-secondary)' }}>{p.label}</span>
                  <span style={{ color: 'var(--accent)' }}>{p.score === undefined ? '–' : `${p.score}%`}</span>
                </div>
                <div style={{ height: '7px', background: 'var(--card-subtle)', borderRadius: '4px', overflow: 'hidden' }}>
                  <div style={{ width: `${p.score ?? 0}%`, height: '100%', background: 'var(--accent)', borderRadius: '4px' }}></div>
                </div>
              </div>
            ))}
          </div>
        </div>
      </div>

      {/* Controls Workbench Header & Category Filter */}
      <div style={{ background: 'var(--card)', border: '1px solid var(--border)', borderRadius: '8px', padding: '20px', marginBottom: '24px' }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '18px' }}>
          <div>
            <h3 style={{ fontSize: '16px', fontWeight: 700, margin: 0, color: 'var(--text)' }}>
              Statement of Applicability (SoA) &amp; Controls Matrix
            </h3>
            <p style={{ margin: '4px 0 0 0', fontSize: '13px', color: 'var(--muted)' }}>
              Three controls are checked automatically: data isolation, two-step sign-in and virus scanning. Record the rest with Edit.
            </p>
          </div>

          <div style={{ display: 'flex', gap: '8px' }}>
            {[
              { id: 'All', label: 'All Controls' },
              { id: 'Access Control & Tenant Isolation', label: 'Access Control' },
              { id: 'Cryptography & Key Management', label: 'Cryptography' },
              { id: 'Operations & Vulnerability Defense', label: 'Operations' },
              { id: 'Physical & Cloud Infrastructure', label: 'Physical & Cloud' },
              { id: 'Privacy, DPDP & Data Governance', label: 'Privacy & DPDP' }
            ].map(cat => (
              <button
                key={cat.id}
                onClick={() => setSelectedCategory(cat.id)}
                style={{
                  padding: '6px 12px',
                  borderRadius: '6px',
                  fontSize: '12px',
                  fontWeight: 600,
                  border: selectedCategory === cat.id ? '1px solid var(--accent)' : '1px solid var(--border)',
                  background: selectedCategory === cat.id ? '#f0f9ff' : 'var(--card)',
                  color: selectedCategory === cat.id ? 'var(--accent)' : 'var(--text-secondary)',
                  cursor: 'pointer'
                }}
              >
                {cat.label}
              </button>
            ))}
          </div>
        </div>

        {/* Controls Table */}
        <div style={{ overflowX: 'auto' }}>
          <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '13px' }}>
            <thead>
              <tr style={{ background: 'var(--card-subtle)', borderBottom: '1px solid var(--border)', textAlign: 'left' }}>
                <th style={{ padding: '10px 12px', color: 'var(--text-secondary)', width: '90px' }}>Code</th>
                <th style={{ padding: '10px 12px', color: 'var(--text-secondary)', width: '220px' }}>Control Title</th>
                <th style={{ padding: '10px 12px', color: 'var(--text-secondary)', width: '160px' }}>Standards Mapping</th>
                <th style={{ padding: '10px 12px', color: 'var(--text-secondary)' }}>Evidence</th>
                <th style={{ padding: '10px 12px', color: 'var(--text-secondary)', width: '100px' }}>Status</th>
                <th style={{ padding: '10px 12px', color: 'var(--text-secondary)', width: '70px', textAlign: 'center' }}>Action</th>
              </tr>
            </thead>
            <tbody>
              {controls.map(c => (
                <tr key={c.controlCode} style={{ borderBottom: '1px solid var(--border)' }}>
                  <td style={{ padding: '12px', fontWeight: 800, color: 'var(--text)', fontFamily: 'monospace' }}>
                    {c.controlCode}
                  </td>
                  <td style={{ padding: '12px' }}>
                    <div style={{ fontWeight: 700, color: 'var(--text)' }}>{c.title}</div>
                    <div style={{ fontSize: '11px', color: 'var(--muted)', marginTop: '2px' }}>{c.category}</div>
                  </td>
                  <td style={{ padding: '12px', fontSize: '11px', color: 'var(--text-secondary)', fontWeight: 600 }}>
                    {c.frameworkMapping}
                  </td>
                  <td style={{ padding: '12px' }}>
                    <div style={{ fontSize: '11px', color: 'var(--muted)' }}>{c.description}</div>
                    {c.telemetrySignal && (
                      <div style={{ fontSize: '12px', color: 'var(--text)', background: 'var(--card-subtle)', border: '1px solid var(--border)', padding: '6px 10px', borderRadius: '4px', marginTop: '6px' }}>
                        Checked automatically: {c.telemetrySignal}
                      </div>
                    )}
                    {c.evidenceNotes && (
                      <div style={{ fontSize: '11px', color: 'var(--muted)', marginTop: '4px', fontStyle: 'italic' }}>
                        Notes: {c.evidenceNotes}
                      </div>
                    )}
                  </td>
                  <td style={{ padding: '12px' }}>
                    <span style={{
                      padding: '3px 8px',
                      borderRadius: '4px',
                      fontSize: '11px',
                      fontWeight: 700,
                      background: c.status === 'Compliant' ? 'var(--success-bg)' : 'var(--warning-bg)',
                      color: c.status === 'Compliant' ? 'var(--success)' : '#854d0e'
                    }}>
                      {STATUS_LABELS[c.status] ?? c.status}
                    </span>
                  </td>
                  <td style={{ padding: '12px', textAlign: 'center' }}>
                    <button
                      onClick={() => {
                        setEditingControl(c)
                        setEditStatus(c.status)
                        setEditNotes(c.evidenceNotes || '')
                      }}
                      style={{ padding: '4px 8px', background: 'none', border: '1px solid var(--border-subtle)', borderRadius: '4px', fontSize: '11px', fontWeight: 600, color: 'var(--text-secondary)', cursor: 'pointer' }}
                    >
                      Edit
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      {/* Edit Control Modal */}
      {editingControl && (
        <div style={{ position: 'fixed', inset: 0, background: 'rgba(15, 23, 42, 0.6)', display: 'flex', alignItems: 'center', justifyContent: 'center', zIndex: 1000, padding: '16px' }}>
          <div style={{ background: 'var(--card)', borderRadius: '8px', maxWidth: '540px', width: '100%', padding: '24px', boxShadow: '0 20px 25px -5px rgba(0, 0, 0, 0.1)' }}>
            <h3 style={{ margin: '0 0 8px 0', fontSize: '16px', fontWeight: 800, color: 'var(--text)' }}>
              Edit Control: {editingControl.controlCode} - {editingControl.title}
            </h3>
            <p style={{ margin: '0 0 16px 0', fontSize: '12px', color: 'var(--muted)' }}>
              {editingControl.frameworkMapping} · {editingControl.category}
            </p>

            <form onSubmit={handleSaveEvidence}>
              <div style={{ marginBottom: '14px' }}>
                <label style={{ display: 'block', fontSize: '12px', fontWeight: 700, color: 'var(--text-secondary)', marginBottom: '4px' }}>
                  Compliance Status:
                </label>
                <select
                  value={editStatus}
                  onChange={e => setEditStatus(e.target.value)}
                  style={{ width: '100%', padding: '8px 12px', borderRadius: '6px', border: '1px solid var(--border-subtle)', fontSize: '13px' }}
                >
                  <option value="Compliant">Compliant (Fully Met)</option>
                  <option value="PartiallyCompliant">Partially Compliant (Under Implementation)</option>
                  <option value="UnderReview">Not Reviewed</option>
                  <option value="NotApplicable">Not Applicable</option>
                </select>
              </div>

              <div style={{ marginBottom: '18px' }}>
                <label style={{ display: 'block', fontSize: '12px', fontWeight: 700, color: 'var(--text-secondary)', marginBottom: '4px' }}>
                  Auditor Remarks / Evidence Notes:
                </label>
                <textarea
                  rows={4}
                  value={editNotes}
                  onChange={e => setEditNotes(e.target.value)}
                  placeholder="Document specific evidence, policies, or manual verification references..."
                  style={{ width: '100%', padding: '8px 12px', borderRadius: '6px', border: '1px solid var(--border-subtle)', fontSize: '13px' }}
                />
              </div>

              <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '10px' }}>
                <button
                  type="button"
                  onClick={() => setEditingControl(null)}
                  style={{ padding: '8px 16px', background: 'none', border: '1px solid var(--border-subtle)', borderRadius: '6px', fontSize: '13px', fontWeight: 600, color: 'var(--muted)', cursor: 'pointer' }}
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  disabled={busy}
                  style={{ padding: '8px 18px', background: '#0f172a', color: '#fff', border: 'none', borderRadius: '6px', fontSize: '13px', fontWeight: 700, cursor: 'pointer' }}
                >
                  Save Changes
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* Partner Attestation Modal */}
      {showCertifyModal && (
        <div style={{ position: 'fixed', inset: 0, background: 'rgba(15, 23, 42, 0.6)', display: 'flex', alignItems: 'center', justifyContent: 'center', zIndex: 1000, padding: '16px' }}>
          <div style={{ background: 'var(--card)', borderRadius: '8px', maxWidth: '480px', width: '100%', padding: '24px', boxShadow: '0 20px 25px -5px rgba(0, 0, 0, 0.1)' }}>
            <h3 style={{ margin: '0 0 6px 0', fontSize: '16px', fontWeight: 800, color: 'var(--text)' }}>
              Managing Partner Security Attestation
            </h3>
            <p style={{ margin: '0 0 16px 0', fontSize: '12px', color: 'var(--muted)' }}>
              Confirm that you have reviewed the controls and the evidence recorded for each. Controls marked Not Reviewed are shown that way in the export.
            </p>

            <form onSubmit={handleCertify}>
              <div style={{ marginBottom: '14px' }}>
                <label style={{ display: 'block', fontSize: '12px', fontWeight: 700, color: 'var(--text-secondary)', marginBottom: '4px' }}>
                  Managing Partner Name: *
                </label>
                <input
                  type="text"
                  required
                  value={partnerName}
                  onChange={e => setPartnerName(e.target.value)}
                  style={{ width: '100%', padding: '8px 12px', borderRadius: '6px', border: '1px solid var(--border-subtle)', fontSize: '13px' }}
                />
              </div>

              <div style={{ marginBottom: '18px' }}>
                <label style={{ display: 'block', fontSize: '12px', fontWeight: 700, color: 'var(--text-secondary)', marginBottom: '4px' }}>
                  ICAI Membership Number: *
                </label>
                <input
                  type="text"
                  required
                  value={membershipNo}
                  onChange={e => setMembershipNo(e.target.value)}
                  style={{ width: '100%', padding: '8px 12px', borderRadius: '6px', border: '1px solid var(--border-subtle)', fontSize: '13px', fontFamily: 'monospace' }}
                />
              </div>

              <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '10px' }}>
                <button
                  type="button"
                  onClick={() => setShowCertifyModal(false)}
                  style={{ padding: '8px 16px', background: 'none', border: '1px solid var(--border-subtle)', borderRadius: '6px', fontSize: '13px', fontWeight: 600, color: 'var(--muted)', cursor: 'pointer' }}
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  disabled={busy}
                  style={{ padding: '8px 18px', background: '#15803d', color: '#fff', border: 'none', borderRadius: '6px', fontSize: '13px', fontWeight: 700, cursor: 'pointer' }}
                >
                  Sign &amp; Certify
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
      <HtmlPreviewModal
        isOpen={Boolean(whitepaperHtml)}
        title={`Security Compliance Whitepaper (${summary?.assessmentPeriod || year})`}
        html={whitepaperHtml}
        onClose={() => setWhitepaperHtml(null)}
      />
    </div>
  )
}
