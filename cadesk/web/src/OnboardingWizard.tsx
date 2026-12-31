import { useState, type FormEvent } from 'react'
import { api, friendlyErrorMessage, setAccessToken, subscriptionApi, type AuthResult } from './api'
import { SIGNUP_ACCEPTED_KEY } from './legal/legal'
import {
  summarizeFieldErrors,
  validateOnboardingStep1,
  validateOnboardingStep2,
  type FieldErrors,
} from './onboardingValidation'

interface OnboardingWizardProps {
  onSignedIn: (r: AuthResult) => void
  onCancel: () => void
  onSignIn?: () => void
}

const labelStyle = {
  display: 'block',
  fontSize: '12px',
  fontWeight: 700,
  color: 'var(--text-secondary)',
  marginBottom: '4px',
} as const

function inputStyle(hasError: boolean, mono = false) {
  return {
    width: '100%',
    padding: '8px 12px',
    borderRadius: '6px',
    border: hasError ? '1px solid #dc2626' : '1px solid var(--border)',
    background: 'var(--card)',
    color: 'var(--text)',
    fontSize: '13px',
    fontFamily: mono ? 'monospace' : 'inherit',
  } as const
}

function FieldError({ message }: { message?: string }) {
  if (!message) return null
  return (
    <div role="alert" style={{ color: '#b91c1c', fontSize: '11px', marginTop: '4px', fontWeight: 500 }}>
      {message}
    </div>
  )
}

export function OnboardingWizard({ onSignedIn, onCancel, onSignIn }: OnboardingWizardProps) {
  const [step, setStep] = useState<1 | 2 | 3>(1)
  const [busy, setBusy] = useState<boolean>(false)
  const [error, setError] = useState<string | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({})
  const [agreed, setAgreed] = useState<boolean>(false)

  // Step 1: Firm Info
  const [firmName, setFirmName] = useState<string>('')
  const [frn, setFrn] = useState<string>('')
  const [firmPan, setFirmPan] = useState<string>('')
  const [firmGstin, setFirmGstin] = useState<string>('')
  const [city, setCity] = useState<string>('')
  const [state, setState] = useState<string>('')

  // Step 2: Managing Partner Info
  const [partnerName, setPartnerName] = useState<string>('')
  const [membershipNo, setMembershipNo] = useState<string>('')
  const [email, setEmail] = useState<string>('')
  const [password, setPassword] = useState<string>('')
  const [mobile, setMobile] = useState<string>('')
  const [designation, setDesignation] = useState<string>('Senior Partner')

  // Step 3: Practice Setup & Demo Pre-loader
  const [practiceSize, setPracticeSize] = useState<string>('MidFirm')
  const [primaryFocus, setPrimaryFocus] = useState<string>('StatutoryAudit')
  const [seedDemoData, setSeedDemoData] = useState<boolean>(true)

  function clearFieldError(field: string) {
    if (!fieldErrors[field]) return
    setFieldErrors(prev => {
      const next = { ...prev }
      delete next[field]
      return next
    })
  }

  function handleStep1Next(e: FormEvent) {
    e.preventDefault()
    const errs = validateOnboardingStep1({ firmName, frn, firmPan, firmGstin })
    if (Object.keys(errs).length > 0) {
      setFieldErrors(errs)
      setError(summarizeFieldErrors(errs))
      return
    }
    setFieldErrors({})
    setError(null)
    setStep(2)
  }

  function handleStep2Next(e: FormEvent) {
    e.preventDefault()
    const errs = validateOnboardingStep2({ partnerName, membershipNo, email, password })
    if (Object.keys(errs).length > 0) {
      setFieldErrors(errs)
      setError(summarizeFieldErrors(errs))
      return
    }
    setFieldErrors({})
    setError(null)
    setStep(3)
  }

  async function handleCompleteRegistration(e: FormEvent) {
    e.preventDefault()
    const step1Errs = validateOnboardingStep1({ firmName, frn, firmPan, firmGstin })
    if (Object.keys(step1Errs).length > 0) {
      setFieldErrors(step1Errs)
      setError(summarizeFieldErrors(step1Errs))
      setStep(1)
      return
    }
    const step2Errs = validateOnboardingStep2({ partnerName, membershipNo, email, password })
    if (Object.keys(step2Errs).length > 0) {
      setFieldErrors(step2Errs)
      setError(summarizeFieldErrors(step2Errs))
      setStep(2)
      return
    }

    setBusy(true)
    setError(null)

    try {
      const signupPayload = {
        firmName: firmName.trim(),
        countryCode: 'IN',
        name: partnerName.trim(),
        email: email.trim().toLowerCase(),
        password: password,
      }

      const res = await api<AuthResult>('/api/auth/signup', {
        method: 'POST',
        body: JSON.stringify(signupPayload),
      })

      if (res.status === 'ok' && res.accessToken) {
        setAccessToken(res.accessToken)
        if (agreed) {
          try { sessionStorage.setItem(SIGNUP_ACCEPTED_KEY, '1') } catch { /* storage off */ }
        }

        if (seedDemoData) {
          try {
            await subscriptionApi.seedDemoData()
          } catch {
            // Non-fatal if demo seeder encounters an edge case
          }
        }

        onSignedIn(res)
      } else {
        setError('Sign up succeeded but token was not returned. Please sign in.')
      }
    } catch (err: unknown) {
      setError(friendlyErrorMessage(err, 'Registration failed. Please check your details and try again.'))
    } finally {
      setBusy(false)
    }
  }

  return (
    <main id="main-content" tabIndex={-1}>
      <a href="#main-content" className="skip-link">Skip to main content</a>
    <div style={{ maxWidth: '640px', margin: '40px auto', background: 'var(--card)', border: '1px solid var(--border)', borderRadius: '14px', boxShadow: '0 20px 30px -10px rgba(9, 21, 46, 0.14)', overflow: 'hidden' }}>
      {/* Wizard Header */}
      <div style={{ padding: '24px', background: 'linear-gradient(135deg, #09152e 0%, #102a5c 60%, #1d4ed8 100%)', color: '#ffffff' }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '12px', gap: '12px' }}>
          <div style={{ fontSize: '11px', fontWeight: 700, letterSpacing: '0.08em', textTransform: 'uppercase', color: '#7dd3fc' }}>
            CaDesk • Firm Onboarding Wizard
          </div>
          <div style={{ display: 'flex', alignItems: 'center', gap: '12px' }}>
            {onSignIn && (
              <button
                type="button"
                onClick={onSignIn}
                style={{ background: 'none', border: '1px solid rgba(255, 255, 255, 0.28)', borderRadius: '6px', color: '#e2e8f0', fontSize: '12px', fontWeight: 600, padding: '4px 10px', cursor: 'pointer' }}
              >
                Already registered? Sign in
              </button>
            )}
            <button type="button" onClick={onCancel} aria-label="Close signup wizard" style={{ background: 'none', border: 'none', color: 'rgba(255, 255, 255, 0.72)', fontSize: '18px', cursor: 'pointer' }}>✕</button>
          </div>
        </div>
        <h2 style={{ fontSize: '20px', fontWeight: 700, margin: '0 0 6px 0', color: '#ffffff' }}>
          {step === 1 && 'Step 1 of 3: Chartered Accountant Firm Profile'}
          {step === 2 && 'Step 2 of 3: Managing Partner & Signing Authority'}
          {step === 3 && 'Step 3 of 3: Practice Customization & Instant Demo Workspace'}
        </h2>
        <p style={{ fontSize: '13px', color: 'rgba(255, 255, 255, 0.78)', margin: 0 }}>
          {step === 1 && 'Register your CA firm with ICAI Firm Registration details to establish two-lock isolated tenancy.'}
          {step === 2 && 'Set up your primary partner account for signing audit workpapers, UDIN reports, and tax filings.'}
          {step === 3 && 'Tailor your workspace modules and pre-load sample audit clients for an instant test drive.'}
        </p>

        {/* Step Indicator Bar */}
        <div style={{ display: 'flex', gap: '8px', marginTop: '16px' }}>
          <div style={{ flex: 1, height: '4px', borderRadius: '2px', background: step >= 1 ? '#38bdf8' : 'rgba(255, 255, 255, 0.2)' }} />
          <div style={{ flex: 1, height: '4px', borderRadius: '2px', background: step >= 2 ? '#38bdf8' : 'rgba(255, 255, 255, 0.2)' }} />
          <div style={{ flex: 1, height: '4px', borderRadius: '2px', background: step >= 3 ? '#38bdf8' : 'rgba(255, 255, 255, 0.2)' }} />
        </div>
      </div>

      {/* Wizard Body */}
      <div style={{ padding: '28px', color: 'var(--text)' }}>
        {error && (
          <div role="alert" style={{ padding: '12px 16px', background: 'rgba(220, 38, 38, 0.08)', border: '1px solid rgba(220, 38, 38, 0.35)', borderRadius: '6px', color: 'var(--error)', fontSize: '13px', marginBottom: '20px' }}>
            {error}
          </div>
        )}

        {/* STEP 1 */}
        {step === 1 && (
          <form onSubmit={handleStep1Next} noValidate>
            <div style={{ marginBottom: '16px' }}>
              <label htmlFor="wizard-firm-name" style={labelStyle}>
                Full Legal Name of CA Firm: *
              </label>
              <input
                id="wizard-firm-name"
                type="text"
                required
                value={firmName}
                onChange={e => { setFirmName(e.target.value); clearFieldError('firmName') }}
                placeholder="e.g. M/s K. S. Sharma &amp; Associates, Chartered Accountants"
                style={inputStyle(Boolean(fieldErrors.firmName))}
              />
              <FieldError message={fieldErrors.firmName} />
            </div>

            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '14px', marginBottom: '16px' }}>
              <div>
                <label htmlFor="wizard-frn" style={labelStyle}>
                  ICAI Firm Registration No (FRN): *
                </label>
                <input
                  id="wizard-frn"
                  type="text"
                  required
                  maxLength={7}
                  value={frn}
                  onChange={e => { setFrn(e.target.value.toUpperCase()); clearFieldError('frn') }}
                  placeholder="e.g. 104523W or 012345N"
                  style={inputStyle(Boolean(fieldErrors.frn), true)}
                />
                <FieldError message={fieldErrors.frn} />
              </div>
              <div>
                <label htmlFor="wizard-pan" style={labelStyle}>
                  Firm PAN (Permanent Account No): *
                </label>
                <input
                  id="wizard-pan"
                  type="text"
                  required
                  maxLength={10}
                  value={firmPan}
                  onChange={e => { setFirmPan(e.target.value.toUpperCase()); clearFieldError('firmPan') }}
                  placeholder="e.g. AAAFR1234A"
                  style={inputStyle(Boolean(fieldErrors.firmPan), true)}
                />
                <FieldError message={fieldErrors.firmPan} />
              </div>
            </div>

            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 1fr', gap: '14px', marginBottom: '24px' }}>
              <div>
                <label htmlFor="wizard-city" style={labelStyle}>
                  City / Location:
                </label>
                <input
                  id="wizard-city"
                  type="text"
                  value={city}
                  onChange={e => setCity(e.target.value)}
                  placeholder="e.g. Mumbai, New Delhi"
                  style={inputStyle(false)}
                />
              </div>
              <div>
                <label htmlFor="wizard-state" style={labelStyle}>
                  State / Jurisdiction:
                </label>
                <input
                  id="wizard-state"
                  type="text"
                  value={state}
                  onChange={e => setState(e.target.value)}
                  placeholder="e.g. Maharashtra"
                  style={inputStyle(false)}
                />
              </div>
              <div>
                <label htmlFor="wizard-gstin" style={labelStyle}>
                  Firm GSTIN (Optional):
                </label>
                <input
                  id="wizard-gstin"
                  type="text"
                  maxLength={15}
                  value={firmGstin}
                  onChange={e => { setFirmGstin(e.target.value.toUpperCase()); clearFieldError('firmGstin') }}
                  placeholder="e.g. 27AAAFR1234A1Z5"
                  style={inputStyle(Boolean(fieldErrors.firmGstin), true)}
                />
                <FieldError message={fieldErrors.firmGstin} />
              </div>
            </div>

            <div style={{ display: 'flex', justifyContent: 'flex-end' }}>
              <button
                type="submit"
                style={{ padding: '10px 24px', background: 'var(--accent)', color: 'var(--on-accent)', border: 'none', borderRadius: '6px', fontWeight: 700, fontSize: '13px', cursor: 'pointer' }}
              >
                Next: Partner Identity →
              </button>
            </div>
          </form>
        )}

        {/* STEP 2 */}
        {step === 2 && (
          <form onSubmit={handleStep2Next} noValidate>
            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 1fr', gap: '14px', marginBottom: '16px' }}>
              <div>
                <label htmlFor="wizard-partner-name" style={labelStyle}>
                  Partner Full Name: *
                </label>
                <input
                  id="wizard-partner-name"
                  type="text"
                  required
                  value={partnerName}
                  onChange={e => { setPartnerName(e.target.value); clearFieldError('partnerName') }}
                  placeholder="e.g. CA Rajesh Kumar"
                  style={inputStyle(Boolean(fieldErrors.partnerName))}
                />
                <FieldError message={fieldErrors.partnerName} />
              </div>
              <div>
                <label htmlFor="wizard-membership-no" style={labelStyle}>
                  ICAI Membership Number: *
                </label>
                <input
                  id="wizard-membership-no"
                  type="text"
                  required
                  maxLength={6}
                  value={membershipNo}
                  onChange={e => { setMembershipNo(e.target.value); clearFieldError('membershipNo') }}
                  placeholder="e.g. 054321 (FCA / ACA)"
                  style={inputStyle(Boolean(fieldErrors.membershipNo), true)}
                />
                <FieldError message={fieldErrors.membershipNo} />
              </div>
              <div>
                <label htmlFor="wizard-designation" style={labelStyle}>
                  Partner Designation:
                </label>
                <select
                  id="wizard-designation"
                  value={designation}
                  onChange={e => setDesignation(e.target.value)}
                  style={inputStyle(false)}
                >
                  <option value="Senior Partner">Senior Partner</option>
                  <option value="Managing Partner">Managing Partner</option>
                  <option value="Sole Proprietor">Sole Proprietor</option>
                  <option value="Audit Partner">Audit Partner</option>
                </select>
              </div>
            </div>

            <div style={{ marginBottom: '16px' }}>
              <label htmlFor="wizard-email" style={labelStyle}>
                Official Work Email Address: *
              </label>
              <input
                id="wizard-email"
                type="email"
                required
                value={email}
                onChange={e => { setEmail(e.target.value); clearFieldError('email') }}
                placeholder="rajesh@yourfirm.in"
                style={inputStyle(Boolean(fieldErrors.email))}
              />
              <FieldError message={fieldErrors.email} />
            </div>

            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '14px', marginBottom: '24px' }}>
              <div>
                <label htmlFor="wizard-password" style={labelStyle}>
                  Account Password (Min. 10 characters): *
                </label>
                <input
                  id="wizard-password"
                  type="password"
                  required
                  minLength={10}
                  value={password}
                  onChange={e => { setPassword(e.target.value); clearFieldError('password') }}
                  placeholder="Min. 10 characters"
                  style={inputStyle(Boolean(fieldErrors.password))}
                />
                <FieldError message={fieldErrors.password} />
              </div>
              <div>
                <label htmlFor="wizard-mobile" style={labelStyle}>
                  Mobile (For OTP &amp; Alerts):
                </label>
                <input
                  id="wizard-mobile"
                  type="tel"
                  value={mobile}
                  onChange={e => setMobile(e.target.value)}
                  placeholder="+91 98765 43210"
                  style={inputStyle(false)}
                />
              </div>
            </div>

            <div style={{ display: 'flex', justifyContent: 'space-between' }}>
              <button
                type="button"
                onClick={() => { setError(null); setFieldErrors({}); setStep(1) }}
                style={{ padding: '8px 18px', background: 'none', border: '1px solid var(--border)', borderRadius: '6px', fontSize: '13px', fontWeight: 600, color: 'var(--text-secondary)', cursor: 'pointer' }}
              >
                ← Back
              </button>
              <button
                type="submit"
                style={{ padding: '10px 24px', background: 'var(--accent)', color: 'var(--on-accent)', border: 'none', borderRadius: '6px', fontWeight: 700, fontSize: '13px', cursor: 'pointer' }}
              >
                Next: Practice Customization →
              </button>
            </div>
          </form>
        )}

        {/* STEP 3 */}
        {step === 3 && (
          <form onSubmit={handleCompleteRegistration}>
            <div style={{ marginBottom: '18px' }}>
              <label style={{ display: 'block', fontSize: '12px', fontWeight: 700, color: 'var(--text-secondary)', marginBottom: '8px' }}>
                Firm Scale &amp; Practice Structure:
              </label>
              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: '10px' }}>
                {[
                  { id: 'Solo', label: 'Sole Practitioner', desc: '1 CA + 2-3 Articles' },
                  { id: 'MidFirm', label: 'Mid-Sized Firm', desc: '2-6 Partners + Audit Team' },
                  { id: 'Large', label: 'Large / Multi-Branch', desc: '7+ Partners & Corporate Desk' }
                ].map(opt => (
                  <div
                    key={opt.id}
                    onClick={() => setPracticeSize(opt.id)}
                    style={{ padding: '12px', borderRadius: '6px', border: practiceSize === opt.id ? '2px solid var(--accent)' : '1px solid var(--border-subtle)', background: practiceSize === opt.id ? 'var(--accent-subtle)' : 'var(--card)', cursor: 'pointer' }}
                  >
                    <div style={{ fontWeight: 700, fontSize: '13px', color: 'var(--text)' }}>{opt.label}</div>
                    <div style={{ fontSize: '11px', color: 'var(--muted)', marginTop: '2px' }}>{opt.desc}</div>
                  </div>
                ))}
              </div>
            </div>

            <div style={{ marginBottom: '20px' }}>
              <label htmlFor="wizard-primary-focus" style={{ display: 'block', fontSize: '12px', fontWeight: 700, color: 'var(--text-secondary)', marginBottom: '8px' }}>
                Primary Practice Domain:
              </label>
              <select
                id="wizard-primary-focus"
                value={primaryFocus}
                onChange={e => setPrimaryFocus(e.target.value)}
                style={inputStyle(false)}
              >
                <option value="StatutoryAudit">Statutory Audit &amp; CARO 2020 Focus (Companies Act / ICAI)</option>
                <option value="TaxPractice">Direct Tax, Form 3CD &amp; TDS Practice (Income Tax Act)</option>
                <option value="FullService">Full-Service Practice (Audit, Tax, GST, MCA, Payroll, AQMM)</option>
                <option value="CrossBorder">Cross-Border, Transfer Pricing (3CEB) &amp; Foreign Remittance (15CA/CB)</option>
              </select>
            </div>

            {/* Instant Demo Firm Pre-loader Toggle */}
            <div style={{ background: 'rgba(22, 163, 74, 0.08)', border: '1px solid rgba(22, 163, 74, 0.35)', borderRadius: '8px', padding: '16px', marginBottom: '24px' }}>
              <label style={{ display: 'flex', alignItems: 'flex-start', gap: '10px', cursor: 'pointer' }}>
                <input
                  type="checkbox"
                  checked={seedDemoData}
                  onChange={e => setSeedDemoData(e.target.checked)}
                  style={{ marginTop: '3px' }}
                />
                <div>
                  <span style={{ fontWeight: 700, color: 'var(--success)', fontSize: '13px' }}>
                    Pre-load Sample CA Firm Workspace (Recommended for New Signups)
                  </span>
                  <p style={{ margin: '4px 0 0 0', fontSize: '12px', color: 'var(--text-secondary)', lineHeight: 1.5 }}>
                    Instantly populates your workspace with 3 realistic client entities (Apex Global Technologies ₹46.5 Cr turnover, Bharat Steel ₹18.2 Cr with bank forensics, Vanguard Healthcare) with active statutory audits, lead schedules, and bank statement anomaly logs so you can explore immediately. You can clear them in 1-click at any time.
                  </p>
                </div>
              </label>
            </div>

            <label className="legal-signup-check" style={{ marginBottom: '18px' }}>
              <input type="checkbox" checked={agreed} onChange={e => setAgreed(e.target.checked)} required />
              <span>
                I accept the <a href="/legal/terms.html" target="_blank" rel="noopener noreferrer">Terms of Service</a>,
                the <a href="/legal/privacy.html" target="_blank" rel="noopener noreferrer">Privacy Notice</a> and,
                for my firm, the <a href="/legal/dpa.html" target="_blank" rel="noopener noreferrer">Data Processing Terms</a>.
              </span>
            </label>

            <div style={{ display: 'flex', justifyContent: 'space-between' }}>
              <button
                type="button"
                onClick={() => { setError(null); setStep(2) }}
                style={{ padding: '8px 18px', background: 'none', border: '1px solid var(--border-subtle)', borderRadius: '6px', fontSize: '13px', fontWeight: 600, color: 'var(--text-secondary)', cursor: 'pointer' }}
              >
                ← Back
              </button>
              <button
                type="submit"
                disabled={busy || !agreed}
                style={{ padding: '10px 28px', background: 'var(--accent)', color: 'var(--on-accent)', border: 'none', borderRadius: '6px', fontWeight: 700, fontSize: '14px', cursor: 'pointer', opacity: busy || !agreed ? 0.6 : 1 }}
              >
                {busy ? 'Creating Your CaDesk Workspace...' : '🚀 Launch My 14-Day Free Trial'}
              </button>
            </div>
          </form>
        )}
      </div>
    </div>
    </main>
  )
}
