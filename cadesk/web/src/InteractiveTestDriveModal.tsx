import { useEffect, useMemo, useState } from 'react'

interface InteractiveTestDriveModalProps {
  isOpen: boolean
  onClose: () => void
  onStartTrial: () => void
}

type DatasetId = 'tally' | 'busy' | 'sap'
type SandboxTab = 'tb' | 'forensics' | 'sa700'

type SampleLedger = {
  id: string
  ledger: string
  balanceCr: number
  suggestedGroup: 'Current Assets' | 'Fixed Assets' | 'Direct Expenses' | 'Trade Payables'
}

type ForensicItem = {
  id: string
  date: string
  narration: string
  amount: number
  rule: string
}

const DATASETS: Record<DatasetId, {
  name: string
  erp: string
  turnover: string
  ledgers: SampleLedger[]
  anomalies: ForensicItem[]
  entityName: string
}> = {
  tally: {
    name: 'Apex Global Manufacturing Pvt Ltd',
    erp: 'Tally Prime XML (₹46.5 Cr)',
    turnover: '₹46.50 Cr',
    entityName: 'Apex Global Manufacturing Pvt Ltd',
    ledgers: [
      { id: 't1', ledger: 'HDFC Current A/c - 0042', balanceCr: 1.45, suggestedGroup: 'Current Assets' },
      { id: 't2', ledger: 'Sundry Debtors - Domestic', balanceCr: 8.42, suggestedGroup: 'Current Assets' },
      { id: 't3', ledger: 'CNC Plant & Machinery', balanceCr: 11.20, suggestedGroup: 'Fixed Assets' },
      { id: 't4', ledger: 'Site Labour Cash Expenses', balanceCr: 0.38, suggestedGroup: 'Direct Expenses' },
    ],
    anomalies: [
      { id: 'f1', date: '14-Aug-2025', narration: 'Cash paid - Site Contractor #12', amount: 45_000, rule: 'Sec 40A(3) > ₹10,000/day' },
      { id: 'f2', date: '03-Nov-2025', narration: 'Cash receipt against Inv #441', amount: 2_35_000, rule: 'Sec 269ST >= ₹2,00,000' },
      { id: 'f3', date: '19-Jan-2026', narration: 'Vendor Advance Cash Settlement', amount: 28_500, rule: 'Sec 40A(3) > ₹10,000/day' },
    ],
  },
  busy: {
    name: 'Bharat Steel & Infra Traders',
    erp: 'Busy Accounting CSV (₹18.2 Cr)',
    turnover: '₹18.20 Cr',
    entityName: 'Bharat Steel & Infra Traders',
    ledgers: [
      { id: 'b1', ledger: 'ICICI CC Overdraft', balanceCr: 2.15, suggestedGroup: 'Trade Payables' },
      { id: 'b2', ledger: 'Steel Inventory Closing Stock', balanceCr: 4.80, suggestedGroup: 'Current Assets' },
      { id: 'b3', ledger: 'Warehouse Forklifts', balanceCr: 1.65, suggestedGroup: 'Fixed Assets' },
      { id: 'b4', ledger: 'Freight Inward Unbilled', balanceCr: 0.62, suggestedGroup: 'Direct Expenses' },
    ],
    anomalies: [
      { id: 'bf1', date: '22-Sep-2025', narration: 'Split cash payout (3x ₹9,500 same day)', amount: 28_500, rule: 'Smurfing / Sec 40A(3)' },
      { id: 'bf2', date: '12-Dec-2025', narration: 'Director loan repayment in cash', amount: 1_50_000, rule: 'Sec 269T > ₹20,000' },
    ],
  },
  sap: {
    name: 'Vanguard Healthcare Services Ltd',
    erp: 'SAP ERP GL Export (₹85.0 Cr)',
    turnover: '₹85.00 Cr',
    entityName: 'Vanguard Healthcare Services Ltd',
    ledgers: [
      { id: 's1', ledger: 'Axis Bank Escrow Collections', balanceCr: 6.10, suggestedGroup: 'Current Assets' },
      { id: 's2', ledger: 'Diagnostic MRI Equipment', balanceCr: 29.40, suggestedGroup: 'Fixed Assets' },
      { id: 's3', ledger: 'Medical Consumables Vendor', balanceCr: 4.95, suggestedGroup: 'Trade Payables' },
      { id: 's4', ledger: 'Lab Reagent Purchases', balanceCr: 12.30, suggestedGroup: 'Direct Expenses' },
    ],
    anomalies: [
      { id: 'sf1', date: '08-Oct-2025', narration: 'Round-trip RTGS & same-day reversal', amount: 5_00_000, rule: 'Round-Tripping Pattern' },
      { id: 'sf2', date: '27-Feb-2026', narration: 'Petty cash lump-sum reimbursement', amount: 18_400, rule: 'Sec 40A(3) > ₹10,000/day' },
    ],
  },
}

const UDIN_REGEX = /^\d{12}[A-Z]{4}\d{2}$|^\d{2}\d{6}[A-Z]{4}[A-Z0-9]{6}$/

/** Hands-on interactive sandbox modal separate from the slide walkthrough tour. */
export function InteractiveTestDriveModal({ isOpen, onClose, onStartTrial }: InteractiveTestDriveModalProps) {
  const [datasetId, setDatasetId] = useState<DatasetId>('tally')
  const [tab, setTab] = useState<SandboxTab>('tb')
  const [groupOverrides, setGroupOverrides] = useState<Record<string, SampleLedger['suggestedGroup']>>({})
  const [flaggedIds, setFlaggedIds] = useState<Record<string, boolean>>({})
  const [opinion, setOpinion] = useState<'Unmodified' | 'Qualified'>('Unmodified')
  const [udin, setUdin] = useState('25054321AAAA123456')

  useEffect(() => {
    if (!isOpen) return
    setTab('tb')
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [isOpen, onClose])

  const dataset = DATASETS[datasetId]

  const summary = useMemo(() => {
    let currentAssets = 0
    let fixedAssets = 0
    let payables = 0
    for (const row of dataset.ledgers) {
      const grp = groupOverrides[row.id] ?? row.suggestedGroup
      if (grp === 'Current Assets') currentAssets += row.balanceCr
      else if (grp === 'Fixed Assets') fixedAssets += row.balanceCr
      else if (grp === 'Trade Payables') payables += row.balanceCr
    }
    const disallowedAmount = dataset.anomalies.reduce((acc, item) => {
      const isFlagged = flaggedIds[item.id] ?? true
      return isFlagged ? acc + item.amount : acc
    }, 0)
    return { currentAssets, fixedAssets, payables, disallowedAmount }
  }, [dataset, groupOverrides, flaggedIds])

  useEffect(() => {
    if (!isOpen) return
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [isOpen, onClose])

  if (!isOpen) return null

  const normalizedUdin = udin.trim().toUpperCase()
  const isUdinValid = /^[0-9A-Z]{18}$/.test(normalizedUdin) && (UDIN_REGEX.test(normalizedUdin) || /^\d{8}[A-Z0-9]{10}$/.test(normalizedUdin))

  return (
    <div
      style={{ position: 'fixed', inset: 0, background: 'rgba(15, 23, 42, 0.75)', zIndex: 9999, display: 'flex', alignItems: 'center', justifyContent: 'center', padding: '20px' }}
      onMouseDown={e => { if (e.target === e.currentTarget) onClose() }}
    >
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="test-drive-title"
        style={{ background: '#ffffff', color: '#16191d', width: '100%', maxWidth: '780px', borderRadius: '12px', boxShadow: '0 25px 50px -12px rgba(0, 0, 0, 0.25)', overflow: 'hidden', display: 'flex', flexDirection: 'column', maxHeight: '90vh' }}
      >
        {/* Header */}
        <div style={{ padding: '18px 24px', background: '#16191d', color: '#ffffff', display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
          <div>
            <div style={{ fontSize: '11px', fontWeight: 700, color: '#5eead4', textTransform: 'uppercase', letterSpacing: '0.8px' }}>
              CaDesk • Live Interactive Sandbox
            </div>
            <h2 id="test-drive-title" style={{ fontSize: '19px', fontWeight: 700, margin: '4px 0 0 0', color: '#ffffff' }}>
              3-Minute Interactive Test Drive (No Sign-Up Needed)
            </h2>
          </div>
          <button onClick={onClose} aria-label="Close" style={{ background: 'none', border: 'none', fontSize: '20px', cursor: 'pointer', color: '#a0a6ae' }}>✕</button>
        </div>

        {/* Dataset Selector */}
        <div style={{ padding: '12px 24px', background: '#f8fafc', borderBottom: '1px solid #e2e8f0', display: 'flex', gap: '8px', flexWrap: 'wrap', alignItems: 'center' }}>
          <span style={{ fontSize: '12px', fontWeight: 700, color: '#475569' }}>Sample Client:</span>
          {(['tally', 'busy', 'sap'] as DatasetId[]).map(id => (
            <button
              key={id}
              type="button"
              onClick={() => setDatasetId(id)}
              style={{
                padding: '6px 12px',
                borderRadius: '6px',
                fontSize: '12px',
                fontWeight: 600,
                cursor: 'pointer',
                border: datasetId === id ? '1px solid #0f766e' : '1px solid #cbd5e1',
                background: datasetId === id ? '#e6f4f2' : '#ffffff',
                color: datasetId === id ? '#0f766e' : '#334155',
              }}
            >
              {DATASETS[id].erp}
            </button>
          ))}
        </div>

        {/* Workbench Tabs */}
        <div role="tablist" aria-label="Interactive sandbox desks" style={{ padding: '10px 24px 0', borderBottom: '1px solid #e2e8f0', display: 'flex', gap: '16px', background: '#ffffff' }}>
          {([
            ['tb', '1. Schedule III TB Mapper'],
            ['forensics', '2. Sec 40A(3) Cash Forensics'],
            ['sa700', '3. SA 700 & UDIN Preview'],
          ] as [SandboxTab, string][]).map(([id, label]) => (
            <button
              key={id}
              type="button"
              role="tab"
              aria-selected={tab === id}
              onClick={() => setTab(id)}
              style={{
                padding: '8px 4px',
                border: 'none',
                borderBottom: tab === id ? '2px solid #0f766e' : '2px solid transparent',
                background: 'none',
                fontSize: '13px',
                fontWeight: tab === id ? 700 : 500,
                color: tab === id ? '#0f766e' : '#64748b',
                cursor: 'pointer',
              }}
            >
              {label}
            </button>
          ))}
        </div>

        {/* Interactive Body */}
        <div style={{ padding: '20px 24px', overflowY: 'auto', flex: 1 }}>
          <div style={{ fontSize: '12px', color: '#475569', marginBottom: '12px' }}>
            Auditing <strong>{dataset.entityName}</strong> · Turnover: <strong>{dataset.turnover}</strong>
          </div>

          {tab === 'tb' && (
            <div>
              <p style={{ fontSize: '13px', color: '#475569', margin: '0 0 12px 0' }}>
                Change any ledger&apos;s Schedule III grouping below to see the audited totals update in real time:
              </p>
              <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '12px', marginBottom: '14px' }}>
                <thead>
                  <tr style={{ background: '#f1f5f9', textAlign: 'left' }}>
                    <th style={{ padding: '8px' }}>Imported Ledger</th>
                    <th style={{ padding: '8px', textAlign: 'right' }}>Balance (₹ Cr)</th>
                    <th style={{ padding: '8px' }}>Schedule III Group</th>
                  </tr>
                </thead>
                <tbody>
                  {dataset.ledgers.map(row => (
                    <tr key={row.id} style={{ borderBottom: '1px solid #e2e8f0' }}>
                      <td style={{ padding: '8px', fontWeight: 500 }}>{row.ledger}</td>
                      <td style={{ padding: '8px', textAlign: 'right', fontFamily: 'monospace' }}>{row.balanceCr.toFixed(2)}</td>
                      <td style={{ padding: '8px' }}>
                        <select
                          aria-label={`Schedule III group for ${row.ledger}`}
                          value={groupOverrides[row.id] ?? row.suggestedGroup}
                          onChange={e => setGroupOverrides(prev => ({ ...prev, [row.id]: e.target.value as SampleLedger['suggestedGroup'] }))}
                          style={{ padding: '4px 8px', borderRadius: '4px', border: '1px solid #cbd5e1', fontSize: '12px' }}
                        >
                          <option value="Current Assets">Current Assets</option>
                          <option value="Fixed Assets">Fixed Assets</option>
                          <option value="Trade Payables">Trade Payables</option>
                          <option value="Direct Expenses">Direct Expenses</option>
                        </select>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: '10px', fontSize: '12px' }}>
                <div style={{ padding: '10px', background: '#f0fdf4', borderRadius: '6px', border: '1px solid #bbf7d0' }}>
                  <div style={{ color: '#166534' }}>Current Assets</div>
                  <strong style={{ fontSize: '15px', color: '#14532d' }}>₹{summary.currentAssets.toFixed(2)} Cr</strong>
                </div>
                <div style={{ padding: '10px', background: '#eff6ff', borderRadius: '6px', border: '1px solid #bfdbfe' }}>
                  <div style={{ color: '#1e40af' }}>Fixed Assets (Net)</div>
                  <strong style={{ fontSize: '15px', color: '#1e3a8a' }}>₹{summary.fixedAssets.toFixed(2)} Cr</strong>
                </div>
                <div style={{ padding: '10px', background: '#fefce8', borderRadius: '6px', border: '1px solid #fde68a' }}>
                  <div style={{ color: '#854d0e' }}>Trade Payables</div>
                  <strong style={{ fontSize: '15px', color: '#713f12' }}>₹{summary.payables.toFixed(2)} Cr</strong>
                </div>
              </div>
            </div>
          )}

          {tab === 'forensics' && (
            <div>
              <p style={{ fontSize: '13px', color: '#475569', margin: '0 0 12px 0' }}>
                Toggle whether each detected bank anomaly is marked for Form 3CD Clause 21(d) / CARO reporting:
              </p>
              <div style={{ display: 'flex', flexDirection: 'column', gap: '8px', marginBottom: '14px' }}>
                {dataset.anomalies.map(item => {
                  const checked = flaggedIds[item.id] ?? true
                  return (
                    <label key={item.id} style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', padding: '10px 12px', borderRadius: '6px', border: '1px solid #e2e8f0', background: checked ? '#fef2f2' : '#f8fafc', cursor: 'pointer', fontSize: '12px' }}>
                      <div style={{ display: 'flex', alignItems: 'center', gap: '10px' }}>
                        <input
                          type="checkbox"
                          checked={checked}
                          onChange={e => setFlaggedIds(prev => ({ ...prev, [item.id]: e.target.checked }))}
                        />
                        <div>
                          <div style={{ fontWeight: 700, color: '#0f172a' }}>{item.narration}</div>
                          <div style={{ color: '#64748b' }}>{item.date} · {item.rule}</div>
                        </div>
                      </div>
                      <strong style={{ fontFamily: 'monospace', color: checked ? '#b91c1c' : '#64748b' }}>
                        ₹{item.amount.toLocaleString('en-IN')}
                      </strong>
                    </label>
                  )
                })}
              </div>
              <div style={{ padding: '12px', borderRadius: '6px', background: '#f8fafc', border: '1px solid #cbd5e1', display: 'flex', justifyContent: 'space-between', fontSize: '13px' }}>
                <span>Quantified Disallowance Fed into Form 3CD:</span>
                <strong style={{ color: '#b91c1c' }}>₹{summary.disallowedAmount.toLocaleString('en-IN')}</strong>
              </div>
            </div>
          )}

          {tab === 'sa700' && (
            <div>
              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '12px', marginBottom: '14px' }}>
                <div>
                  <label style={{ display: 'block', fontSize: '12px', fontWeight: 700, marginBottom: '4px' }}>Audit Opinion Type</label>
                  <select
                    value={opinion}
                    onChange={e => setOpinion(e.target.value as 'Unmodified' | 'Qualified')}
                    style={{ width: '100%', padding: '8px', borderRadius: '6px', border: '1px solid #cbd5e1', fontSize: '13px' }}
                  >
                    <option value="Unmodified">SA 700 — Unmodified (Clean) Opinion</option>
                    <option value="Qualified">SA 705 — Qualified Opinion (Exception)</option>
                  </select>
                </div>
                <div>
                  <label style={{ display: 'block', fontSize: '12px', fontWeight: 700, marginBottom: '4px' }}>18-Character ICAI UDIN Check</label>
                  <input
                    type="text"
                    maxLength={18}
                    value={udin}
                    onChange={e => setUdin(e.target.value.toUpperCase())}
                    style={{ width: '100%', padding: '8px', borderRadius: '6px', border: '1px solid #cbd5e1', fontSize: '13px', fontFamily: 'monospace' }}
                  />
                  <div style={{ fontSize: '11px', marginTop: '4px', color: isUdinValid ? '#15803d' : '#b91c1c', fontWeight: 600 }}>
                    {isUdinValid ? '✓ Valid 18-character UDIN format' : 'Enter 18-character UDIN (e.g. 25054321AAAA123456)'}
                  </div>
                </div>
              </div>
              <div style={{ padding: '14px', borderRadius: '6px', border: '1px solid #cbd5e1', background: '#f8fafc', fontSize: '12px', lineHeight: 1.6 }}>
                <div style={{ fontWeight: 700, textTransform: 'uppercase', marginBottom: '6px' }}>
                  Independent Auditor&apos;s Report — {dataset.entityName} ({opinion})
                </div>
                <p style={{ margin: '0 0 8px 0' }}>
                  {opinion === 'Unmodified'
                    ? 'In our opinion and to the best of our information and according to the explanations given to us, the aforesaid financial statements give a true and fair view in conformity with Indian Accounting Standards.'
                    : 'In our opinion and to the best of our information, except for the effects of the statutory cash disallowance noted in Form 3CD Clause 21(d), the financial statements give a true and fair view.'}
                </p>
                <div style={{ fontSize: '11px', color: '#0f766e', fontWeight: 700 }}>
                  MCA Rule 11(g) Audit Trail: Verified · Bound UDIN: {normalizedUdin || '—'}
                </div>
              </div>
            </div>
          )}
        </div>

        {/* Footer */}
        <div style={{ padding: '14px 24px', background: '#f8fafc', borderTop: '1px solid #e2e8f0', display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
          <button
            type="button"
            onClick={onClose}
            style={{ padding: '8px 16px', background: 'none', border: '1px solid #cbd5e1', borderRadius: '6px', fontSize: '13px', fontWeight: 600, color: '#475569', cursor: 'pointer' }}
          >
            Close Sandbox
          </button>
          <button
            type="button"
            onClick={() => { onClose(); onStartTrial(); }}
            style={{ padding: '9px 20px', background: 'var(--accent)', color: 'var(--on-accent)', border: 'none', borderRadius: '6px', fontSize: '13px', fontWeight: 700, cursor: 'pointer' }}
          >
            🚀 Launch Full Demo Workspace (Free 14-Day Trial)
          </button>
        </div>
      </div>
    </div>
  )
}
