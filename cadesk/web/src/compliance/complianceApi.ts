// API for the compliance modules added in December 2026: nil-TDS declarations (Form 121 / 15G / 15H),
// updated returns (ITR-U), trust / NPO audit reports (Form 10B / 10BB / 112) and LLP Forms 8 / 11.
// Kept out of api.ts on purpose (that file is being split by desk).
import { api, apiText } from '../api'

// ---------------------------------------------------------------- nil-TDS declarations

export const DECLARANT_STATUSES = ['Individual', 'HUF', 'Trust', 'AOP/BOI', 'Company', 'Firm/LLP'] as const

export type NilTdsDeclarationRequest = {
  clientId: string
  taxYearStart: number
  declarantName: string
  declarantPan: string
  declarantStatus: string
  isResident: boolean
  dateOfBirth: string | null
  estimatedTotalIncome: number
  estimatedTax: number
  incomeCovered: number
  incomeNature: string | null
  receivedOn: string
  basicExemptionLimit?: number | null
}

export type NilTdsAssessment = {
  form: string
  eligible: boolean
  ageDuringYear: number | null
  basicExemptionLimit: number
  errors: string[]
  warnings: string[]
  lawReference: string
}

export type NilTdsDeclaration = {
  id: string
  clientId: string
  clientName: string
  payerTan: string | null
  taxYearStart: number
  form: string
  uin: string
  declarantName: string
  declarantPan: string
  declarantStatus: string
  dateOfBirth: string | null
  estimatedTotalIncome: number
  incomeCovered: number
  incomeNature: string | null
  receivedOn: string
  statementDueDate: string
  reportedOn: string | null
  status: 'received' | 'reported'
  overdue: boolean
  warnings: string[]
}

export type NilTdsStatementDue = {
  clientId: string
  clientName: string
  form: string
  dueDate: string
  declarations: number
  overdue: boolean
}

export const declarationsApi = {
  check: (req: NilTdsDeclarationRequest) =>
    api<NilTdsAssessment>('/api/tds/declarations/check', { method: 'POST', body: JSON.stringify(req) }),
  list: (clientId?: string, taxYear?: number) => {
    const q = new URLSearchParams()
    if (clientId) q.set('clientId', clientId)
    if (taxYear) q.set('taxYear', String(taxYear))
    return api<NilTdsDeclaration[]>(`/api/tds/declarations?${q.toString()}`)
  },
  create: (req: NilTdsDeclarationRequest) =>
    api<NilTdsDeclaration>('/api/tds/declarations', { method: 'POST', body: JSON.stringify(req) }),
  markReported: (ids: string[], reportedOn: string) =>
    api<{ updated: number }>('/api/tds/declarations/reported', { method: 'POST', body: JSON.stringify({ ids, reportedOn }) }),
  pendingStatements: () => api<NilTdsStatementDue[]>('/api/tds/declarations/pending-statements'),
  exportCsv: (clientId: string, taxYear: number, form?: string) =>
    apiText(`/api/tds/declarations/export?clientId=${clientId}&taxYear=${taxYear}${form ? `&form=${form}` : ''}`),
}

// ---------------------------------------------------------------- updated return (ITR-U)

export type UpdatedReturnInput = {
  assessmentYearStart: number
  filingDate: string
  originalReturnFiled: boolean
  taxOnUpdatedIncome: number
  interestOnUpdatedReturn: number
  interestPaidEarlier: number
  taxesPaid: number
  refundIssued: number
  lateFee234F: number
  updatedReturnIsLoss: boolean
  originalLossReturnWithinDueDate: boolean
  inResponseToReassessmentNotice: boolean
  searchOrSurveyOrRequisition: boolean
  assessmentPendingOrCompleted: boolean
  updatedReturnAlreadyFiled: boolean
  prosecutionOrOtherBar: boolean
  showCauseNoticeAfter36Months: boolean
}

export type UpdatedReturnResult = {
  canFile: boolean
  band: number
  bandLabel: string
  additionalTaxRate: number
  reassessmentSurchargeRate: number
  aggregateTaxAndInterest: number
  additionalIncomeTax: number
  totalPayable: number
  earliestFilingDate: string
  currentBandEndsOn: string
  lastDateToFile: string
  blockers: string[]
  notes: string[]
  lawReference: string
}

export type CaseStatus = 'draft' | 'tax_paid' | 'filed'

export type UpdatedReturnCase = {
  id: string
  clientId: string
  clientName: string
  assessmentYearStart: number
  plannedFilingDate: string
  result: UpdatedReturnResult
  input: UpdatedReturnInput
  status: CaseStatus
  acknowledgementNo: string | null
  filedOn: string | null
  createdAt: string
}

export type CaseStatusUpdate = { status: CaseStatus; acknowledgementNo: string | null; filedOn: string | null }

export const updatedReturnApi = {
  calculate: (input: UpdatedReturnInput) =>
    api<UpdatedReturnResult>('/api/tax/updated-returns/calculate', { method: 'POST', body: JSON.stringify(input) }),
  list: (clientId?: string) => api<UpdatedReturnCase[]>(`/api/tax/updated-returns${clientId ? `?clientId=${clientId}` : ''}`),
  save: (clientId: string, input: UpdatedReturnInput) =>
    api<UpdatedReturnCase>('/api/tax/updated-returns', { method: 'POST', body: JSON.stringify({ clientId, input }) }),
  updateStatus: (id: string, req: CaseStatusUpdate) =>
    api<UpdatedReturnCase>(`/api/tax/updated-returns/${id}/status`, { method: 'PUT', body: JSON.stringify(req) }),
}

// ---------------------------------------------------------------- trust / NPO audit report

export type NpoAuditInput = {
  taxYearStart: number
  totalIncomeBeforeExemption: number
  regularIncome: number
  foreignContribution: number
  incomeAppliedOutsideIndia: number
  incomeAppliedInIndia: number
  accumulatedOrDeemedApplied: number
  totalDonations: number
  anonymousDonations: number
  whollyReligious: boolean
  maxAmountNotChargeable?: number | null
}

export type NpoAuditResult = {
  auditRequired: boolean
  form: string
  size: string
  reasons: string[]
  dueDate: string
  requiredApplication: number
  applicationShortfall: number
  applicationPercent: number
  anonymousDonationsTaxable: number
  taxOnAnonymousDonations: number
  lawReference: string
}

export type NpoAuditAssessment = {
  id: string
  clientId: string
  clientName: string
  taxYearStart: number
  result: NpoAuditResult
  input: NpoAuditInput
  status: CaseStatus
  acknowledgementNo: string | null
  filedOn: string | null
  createdAt: string
}

export const npoAuditApi = {
  evaluate: (input: NpoAuditInput) =>
    api<NpoAuditResult>('/api/tax/npo-audit/evaluate', { method: 'POST', body: JSON.stringify(input) }),
  list: (clientId?: string) => api<NpoAuditAssessment[]>(`/api/tax/npo-audit${clientId ? `?clientId=${clientId}` : ''}`),
  save: (clientId: string, input: NpoAuditInput) =>
    api<NpoAuditAssessment>('/api/tax/npo-audit', { method: 'POST', body: JSON.stringify({ clientId, input }) }),
  updateStatus: (id: string, req: CaseStatusUpdate) =>
    api<NpoAuditAssessment>(`/api/tax/npo-audit/${id}/status`, { method: 'PUT', body: JSON.stringify(req) }),
}

// ---------------------------------------------------------------- LLP Forms 8 / 11

export type LlpAnnualCompliance = {
  isSmallLlp: boolean
  auditRequired: boolean
  form11NeedsCsCertificate: boolean
  normalFeePerForm: number
  form11DueDate: string
  form8DueDate: string
  notes: string[]
}

export type LlpFiling = {
  id: string
  formType: string
  financialYear: string
  dueDate: string
  filingDate: string | null
  status: string
  normalFee: number
  lateFee: number
  totalFee: number
  remarks: string | null
}

export type LlpAnnualFilingsResult = {
  companyId: string
  llpin: string
  financialYear: string
  compliance: LlpAnnualCompliance
  filings: LlpFiling[]
}

export const llpApi = {
  generateAnnualFilings: (companyId: string, financialYearStart: number, turnover: number | null) =>
    api<LlpAnnualFilingsResult>(`/api/mca/companies/${companyId}/llp-annual-filings`, {
      method: 'POST',
      body: JSON.stringify({ financialYearStart, turnover }),
    }),
}

// ---------------------------------------------------------------- shared helpers

export const inr = (n: number) =>
  new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR', maximumFractionDigits: 0 }).format(n)

export const shortDate = (iso: string | null | undefined) =>
  iso ? new Date(`${iso.slice(0, 10)}T00:00:00`).toLocaleDateString('en-IN', { day: '2-digit', month: 'short', year: 'numeric' }) : '—'

/** Today in India as yyyy-mm-dd. */
export const todayIso = () => new Date(Date.now() + 5.5 * 3600_000).toISOString().slice(0, 10)

/** Current financial / tax year's first year (April-March) in India. */
export const currentFyStart = () => {
  const d = new Date(Date.now() + 5.5 * 3600_000)
  return d.getUTCMonth() >= 3 ? d.getUTCFullYear() : d.getUTCFullYear() - 1
}

export const fyLabel = (start: number) => `${start}-${String((start + 1) % 100).padStart(2, '0')}`
