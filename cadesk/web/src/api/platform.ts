import { api, apiText, download, opsFetch } from './client.ts'
import type { NotificationItem } from './core.ts'

// -------------------------------------------------------------
// Sprint 47: Commercial SaaS Monetization, Subscriptions & Demo Seeder
// -------------------------------------------------------------

export type SubscriptionStatusDto = {
  planTier: string
  displayName: string
  status: string
  billingInterval: string
  trialStartsAt: string
  trialEndsAt: string
  daysRemainingInTrial: number
  isTrialActive: boolean
  currentPeriodEnd: string
  cancelAtPeriodEnd: boolean
  currentUsersCount: number
  userLimit: number
  currentClientsCount: number
  clientLimit: number
  activeAuditsCount: number
  activeAuditsLimit: number
  isDemoDataSeeded: boolean
  includedFeatures: string[]
  lastPaymentAmount: number
  lastPaymentDate?: string | null
  lastPaymentInvoiceNumber?: string | null
  isReadOnly?: boolean
  accessReason?: string | null
  isOverUserLimit?: boolean
  isOverClientLimit?: boolean
  onlinePayment?: boolean
  paymentTestMode?: boolean
}

export type PlanPricingOptionDto = {
  tierCode: string
  displayName: string
  description: string
  monthlyPrice: number
  annualPrice: number
  userLimit: number
  clientLimit: number
  activeAuditsLimit: number
  includedFeatures: string[]
  isPopular: boolean
}

export type UpgradePlanRequest = {
  targetTier: string
  billingInterval?: string
  paymentMethod?: string
  firmGstin?: string | null
  transactionReference?: string | null
}

export type UpgradePlanResponseDto = {
  success: boolean
  planTier: string
  status: string
  invoiceNumber: string
  totalAmountPaid: number
  cgstAmount: number
  sgstAmount: number
  igstAmount: number
  message: string
  invoiceId?: string | null
  paymentUrl?: string | null
  checkoutReady?: boolean
}

export type SubscriptionInvoiceDto = {
  id: string
  invoiceNumber: string
  invoiceDate: string
  planTier: string
  billingInterval: string
  baseAmount: number
  cgstAmount: number
  sgstAmount: number
  igstAmount: number
  totalAmount: number
  sacCode: string
  paymentStatus: string
  paymentMethod: string
  transactionReference: string
  createdAt: string
  paymentUrl?: string | null
  firmGstin?: string | null
  isInterState?: boolean
  supplierStateCode?: string | null
  recipientStateCode?: string | null
  paidAt?: string | null
}

export type SeedDemoDataResultDto = {
  success: boolean
  clientsCreated: number
  auditEngagementsCreated: number
  bankTransactionsCreated: number
  confirmationsCreated: number
  message: string
}

export type PurgeDemoDataResultDto = {
  success: boolean
  clientsPurged: number
  message: string
}

export const subscriptionApi = {
  getStatus: () => api<SubscriptionStatusDto>('/api/subscriptions/status'),
  getPlans: () => api<PlanPricingOptionDto[]>('/api/subscriptions/plans'),
  upgradePlan: (req: UpgradePlanRequest) =>
    api<UpgradePlanResponseDto>('/api/subscriptions/upgrade', { method: 'POST', body: JSON.stringify(req) }),
  confirmPayment: (invoiceId: string) =>
    api<UpgradePlanResponseDto>(`/api/subscriptions/invoices/${encodeURIComponent(invoiceId)}/confirm-payment`, { method: 'POST' }),
  downgradePlan: (targetTier: string) =>
    api<SubscriptionStatusDto>('/api/subscriptions/downgrade', {
      method: 'POST',
      body: JSON.stringify({ targetTier })
    }),
  getInvoices: () => api<SubscriptionInvoiceDto[]>('/api/subscriptions/invoices'),
  downloadInvoicePdf: (id: string, invoiceNumber: string, paid: boolean) => {
    const safe = invoiceNumber.replace(/[^a-zA-Z0-9]+/g, '-').replace(/^-+|-+$/g, '')
    return download(`/api/subscriptions/invoices/${encodeURIComponent(id)}/pdf`, `CaDesk-${paid ? 'Tax-Invoice' : 'Pro-forma'}-${safe || id}.pdf`)
  },
  seedDemoData: () => api<SeedDemoDataResultDto>('/api/subscriptions/seed-demo', { method: 'POST' }),
  purgeDemoData: () => api<PurgeDemoDataResultDto>('/api/subscriptions/purge-demo', { method: 'POST' })
}

// -----------------------------------------------------------------------------
// Platform Operator Console (/ops — Sprint 78.4)
// -----------------------------------------------------------------------------


export type OpsOperatorDto = {
  id: string
  email: string
  name: string
  mfaEnabled: boolean
  lastLoginAt?: string | null
}

export type OpsLoginResponse = {
  status: 'mfa_setup_required' | 'mfa_required'
  mfaToken: string
  otpAuthUri?: string | null
  secret?: string | null
  operator: OpsOperatorDto
}

export type OpsAuthSessionResponse = {
  status: 'ok'
  accessToken: string
  expiresIn: number
  operator: OpsOperatorDto
  recoveryCodes?: string[] | null
}

export type OpsFirmSummary = {
  id: string
  name: string
  countryCode: string
  planCode: string
  status: string
  trialEndsAt?: string | null
  createdAt: string
  activeUsers: number
  activeClients: number
  openProblemReports: number
}

export type OpsFirmUserRow = {
  id: string
  name: string
  email: string
  isActive: boolean
  mfaEnabled: boolean
  emailVerified: boolean
  lastLoginAt?: string | null
  roles: string[]
}

export type OpsSubscriptionSnapshot = {
  planTier: string
  status: string
  billingInterval: string
  trialEndsAt?: string | null
  currentPeriodEnd: string
  lastPaymentAmount: number
  lastPaymentDate?: string | null
  lastPaymentInvoiceNumber?: string | null
}

export type OpsAuditRow = {
  id: string
  actorType: string
  entity: string
  entityId?: string | null
  action: string
  newValuesJson?: string | null
  at: string
}

export type OpsFirmDetail = {
  summary: OpsFirmSummary
  legalName?: string | null
  subdomain?: string | null
  closureReason?: string | null
  closedAt?: string | null
  deletionDueAt?: string | null
  subscription?: OpsSubscriptionSnapshot | null
  users: OpsFirmUserRow[]
  recentAudits: OpsAuditRow[]
}

export type OpsProblemReportRow = {
  id: string
  firmId: string
  firmName: string
  userId?: string | null
  kind: string
  message: string
  page?: string | null
  detail?: string | null
  occurrences: number
  status: string
  createdAt: string
  lastSeenAt: string
}

export const opsApi = {
  login: (email: string, password: string) =>
    opsFetch<OpsLoginResponse>('/api/ops/auth/login', {
      method: 'POST',
      body: JSON.stringify({ email, password })
    }),
  verifyMfa: (mfaToken: string, code: string) =>
    opsFetch<OpsAuthSessionResponse>('/api/ops/auth/verify-mfa', {
      method: 'POST',
      body: JSON.stringify({ mfaToken, code })
    }),
  me: () => opsFetch<OpsOperatorDto>('/api/ops/auth/me'),
  searchFirms: (params: { q?: string; status?: string; plan?: string; limit?: number } = {}) => {
    const qs = new URLSearchParams()
    if (params.q) qs.set('q', params.q)
    if (params.status) qs.set('status', params.status)
    if (params.plan) qs.set('plan', params.plan)
    if (params.limit) qs.set('limit', String(params.limit))
    const suffix = qs.toString()
    return opsFetch<OpsFirmSummary[]>(`/api/ops/firms${suffix ? `?${suffix}` : ''}`)
  },
  getFirm: (firmId: string) => opsFetch<OpsFirmDetail>(`/api/ops/firms/${encodeURIComponent(firmId)}`),
  setPlan: (firmId: string, planCode: string, extendTrialDays?: number) =>
    opsFetch<{ message: string }>(`/api/ops/firms/${encodeURIComponent(firmId)}/set-plan`, {
      method: 'POST',
      body: JSON.stringify({ planCode, extendTrialDays })
    }),
  extendTrial: (firmId: string, days: number) =>
    opsFetch<{ firmId: string; trialEndsAt: string; message: string }>(`/api/ops/firms/${encodeURIComponent(firmId)}/extend-trial`, {
      method: 'POST',
      body: JSON.stringify({ days })
    }),
  suspendFirm: (firmId: string, reason?: string) =>
    opsFetch<{ firmId: string; status: string; message: string }>(`/api/ops/firms/${encodeURIComponent(firmId)}/suspend`, {
      method: 'POST',
      body: JSON.stringify({ reason })
    }),
  unsuspendFirm: (firmId: string, reason?: string) =>
    opsFetch<{ firmId: string; status: string; message: string }>(`/api/ops/firms/${encodeURIComponent(firmId)}/unsuspend`, {
      method: 'POST',
      body: JSON.stringify({ reason })
    }),
  resetUserMfa: (firmId: string, userId: string) =>
    opsFetch<{ message: string }>(`/api/ops/firms/${encodeURIComponent(firmId)}/users/${encodeURIComponent(userId)}/reset-mfa`, {
      method: 'POST'
    }),
  resendVerification: (firmId: string, userId: string) =>
    opsFetch<{ message: string }>(`/api/ops/firms/${encodeURIComponent(firmId)}/users/${encodeURIComponent(userId)}/resend-verification`, {
      method: 'POST'
    }),
  listProblemReports: (status?: string, limit = 50) => {
    const qs = new URLSearchParams()
    if (status) qs.set('status', status)
    qs.set('limit', String(limit))
    return opsFetch<OpsProblemReportRow[]>(`/api/ops/problem-reports?${qs.toString()}`)
  },
  setProblemReportStatus: (reportId: string, status: 'open' | 'resolved') =>
    opsFetch<{ message: string }>(`/api/ops/problem-reports/${encodeURIComponent(reportId)}/status`, {
      method: 'POST',
      body: JSON.stringify({ status })
    })
}


// ---------------------------------------------------------------- Communications & Gateway Types (Sprint 51)

export type MetaWhatsAppGatewayStatus = {
  isConnected: boolean
  mode: string
  phoneNumberId: string
  displayPhoneNumber: string
  wabaId: string
  webhookUrl: string
  templateLanguage: string
  activeTemplatesCount: number
  sentCount: number
  deliveredCount: number
  failedCount: number
}

export type TransactionalEmailGatewayStatus = {
  provider: string
  fromAddress: string
  host: string
  port: number
  sslEnabled: boolean
  apiKeyConfigured: boolean
  sentCount: number
  failedCount: number
}

export type CommunicationsOverviewDto = {
  whatsAppStatus: MetaWhatsAppGatewayStatus
  emailStatus: TransactionalEmailGatewayStatus
  totalDispatched: number
  deliverySuccessRate: number | null
  recentDispatches: NotificationItem[]
}

export type StatutoryDispatchFilter = {
  regime: 'GST' | 'AdvanceTax' | 'ITR' | 'All'
  daysHorizon?: number
  sendWhatsApp: boolean
  sendEmail: boolean
}

export type StatutoryDispatchResult = {
  deadlinesEvaluated: number
  clientsNotified: number
  whatsAppMessagesQueued: number
  emailMessagesQueued: number
  dispatchedItems: string[]
}

export type Sa505DispatchFilter = {
  campaignId: string
  requestIds?: string[]
  sendWhatsApp: boolean
  sendEmail: boolean
}

export type Sa505DispatchResult = {
  totalProcessed: number
  whatsAppSent: number
  emailSent: number
  dispatchedParties: string[]
}

export type SendPortalOtpRequest = {
  destination: string
  channel: 'whatsapp' | 'email'
}

export type SendPortalOtpResult = {
  success: boolean
  channel: string
  maskedDestination: string
  message: string
  expiresAtUtc: string
}

export type DispatchInvoiceNotificationRequest = {
  invoiceId: string
  sendEmailWithAttachment?: boolean
  sendWhatsApp?: boolean
}

export type DispatchInvoiceNotificationResult = {
  success: boolean
  invoiceNumber: string
  totalAmount: number
  recipientEmail: string
  recipientPhone?: string
  message: string
}

export const communicationsApi = {
  getGatewayStatus: () => api<CommunicationsOverviewDto>('/api/communications/gateway/status'),
  testWhatsApp: (data: { toPhone: string; templateKey?: string; customMessage?: string }) =>
    api<{ success: boolean; providerMessageId?: string; normalizedPhone: string; message: string }>('/api/communications/gateway/test-whatsapp', {
      method: 'POST',
      body: JSON.stringify(data)
    }),
  testEmail: (data: { toEmail: string; subject?: string; body?: string }) =>
    api<{ success: boolean; providerMessageId?: string; message: string }>('/api/communications/gateway/test-email', {
      method: 'POST',
      body: JSON.stringify(data)
    }),
  dispatchStatutoryDeadlines: (filter: StatutoryDispatchFilter) =>
    api<StatutoryDispatchResult>('/api/communications/deadlines/dispatch', {
      method: 'POST',
      body: JSON.stringify(filter)
    }),
  dispatchSa505Confirmations: (filter: Sa505DispatchFilter) =>
    api<Sa505DispatchResult>('/api/communications/sa505/dispatch', {
      method: 'POST',
      body: JSON.stringify(filter)
    }),
  sendPortalOtp: (req: SendPortalOtpRequest) =>
    api<SendPortalOtpResult>('/api/communications/portal/otp', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  dispatchInvoice: (req: DispatchInvoiceNotificationRequest) =>
    api<DispatchInvoiceNotificationResult>('/api/communications/invoices/dispatch', {
      method: 'POST',
      body: JSON.stringify(req)
    })
}

// ---------------------------------------------------------------- Security & Compliance Vault Types (Sprint 52)

export type SecurityAssessmentSummaryDto = {
  id: string
  assessmentPeriod: string
  status: string
  overallScorePercentage: number
  totalControlsCount: number
  compliantControlsCount: number
  partiallyCompliantCount: number
  underReviewCount: number
  accessControlScore: number
  cryptographyScore: number
  operationsScore: number
  physicalScore: number
  privacyScore: number
  certifiedByPartner?: string
  partnerMembershipNo?: string
  lastEvaluatedAt?: string
  certifiedAt?: string
}

export type SecurityControlEvidenceDto = {
  id: string
  assessmentId: string
  controlCode: string
  title: string
  category: string
  frameworkMapping: string
  description: string
  verificationMethod: string
  status: string
  isAutomatedTelemetry: boolean
  telemetrySignal?: string
  evidenceNotes?: string
  lastTestedAt?: string
}

export type TelemetryScanResultDto = {
  overallScore: number
  compliantCount: number
  evaluatedSignals: string[]
  scanTimestamp: string
}

export const securityComplianceApi = {
  getSummary: (period?: string) =>
    api<SecurityAssessmentSummaryDto>(`/api/security-compliance/assessment${period ? `?period=${encodeURIComponent(period)}` : ''}`),
  getControls: (period?: string, category?: string) => {
    const params = new URLSearchParams()
    if (period) params.set('period', period)
    if (category) params.set('category', category)
    const qs = params.toString() ? `?${params.toString()}` : ''
    return api<SecurityControlEvidenceDto[]>(`/api/security-compliance/controls${qs}`)
  },
  runTelemetryAudit: (period?: string) =>
    api<TelemetryScanResultDto>(`/api/security-compliance/telemetry/evaluate${period ? `?period=${encodeURIComponent(period)}` : ''}`, {
      method: 'POST'
    }),
  updateEvidence: (controlCode: string, req: { status?: string; evidenceNotes?: string; assessmentPeriod?: string }) =>
    api<SecurityControlEvidenceDto>(`/api/security-compliance/controls/${controlCode}`, {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  certify: (req: { partnerName: string; membershipNumber: string; assessmentPeriod?: string }) =>
    api<SecurityAssessmentSummaryDto>('/api/security-compliance/certify', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  getWhitepaperHtml: (period?: string) =>
    apiText(`/api/security-compliance/whitepaper${period ? `?period=${encodeURIComponent(period)}` : ''}`),
}

// Sprint 53: Partner Mobile Companion Desk & PWA
export type PartnerPulseSummary = {
  /** null when this user may not see billing */
  todayCollections: number | null
  monthCollections: number | null
  unbilledWipAmount: number | null
  billableHoursThisWeek: number
  activeStaffCount: number
  criticalDeadlinesCount: number
  pendingAuditSignoffsCount: number
  pendingTimesheetApprovalsCount: number
  pendingInvoiceApprovalsCount: number
  unresolvedForensicAlertsCount: number
}

export type PendingAuditItem = {
  id: string
  clientId: string
  clientName: string
  financialYear: string
  auditType: string
  overallMateriality: number
  auditOpinion: string
  completedSchedulesCount: number
  totalSchedulesCount: number
  status: string
  plannedEndDate?: string | null
}

export type PendingTimesheetItem = {
  id: string
  staffName: string
  clientName: string
  date: string
  hours: number
  hourlyRate: number
  amount: number
  description: string
}

export type PendingInvoiceItem = {
  id: string
  invoiceNumber: string
  clientName: string
  issueDate: string
  dueDate: string
  totalAmount: number
  status: string
}

export type ForensicAlertItem = {
  id: string
  clientName: string
  anomalyType: string
  riskLevel: string
  amount: number
  exposureAmount: number
  counterparty: string
  narration: string
  statutorySection: string
  status: string
  transactionDate: string
}

export type DeadlineCountdownItem = {
  id: string
  title: string
  dueDate: string
  daysRemaining: number
  category: string
  status: string
}

export type PartnerMobileSecurity = {
  hasQuickPin: boolean
  biometricEnabled: boolean
  autoLockMinutes: number
}

export type PartnerActionCenterData = {
  pulse: PartnerPulseSummary
  pendingAudits: PendingAuditItem[]
  pendingTimesheets: PendingTimesheetItem[]
  pendingInvoices: PendingInvoiceItem[]
  forensicAlerts: ForensicAlertItem[]
  deadlines: DeadlineCountdownItem[]
  security: PartnerMobileSecurity
}

export const partnerCompanionApi = {
  getActionCenter: () => api<PartnerActionCenterData>('/api/partner-companion/pulse'),
  quickSignAudit: (id: string, req: { partnerMembershipNo?: string; udin?: string; remarks?: string }) =>
    api<{ success: boolean; message: string }>(`/api/partner-companion/audit/${id}/quick-sign`, {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  quickApproveTimesheets: (timeEntryIds: string[]) =>
    api<{ success: boolean; approvedCount: number }>('/api/partner-companion/timesheet/quick-approve', {
      method: 'POST',
      body: JSON.stringify({ timeEntryIds })
    }),
  quickApproveInvoice: (id: string) =>
    api<{ success: boolean; message: string }>(`/api/partner-companion/invoice/${id}/quick-approve`, {
      method: 'POST'
    }),
  triageForensicAlert: (id: string, req: { status: string; auditorNotes?: string }) =>
    api<{ success: boolean; message: string }>(`/api/partner-companion/forensic-alert/${id}/triage`, {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  setupQuickPin: (pin: string, biometricEnabled: boolean = false) =>
    api<{ success: boolean; message: string }>('/api/partner-companion/quick-pin/setup', {
      method: 'POST',
      body: JSON.stringify({ pin, biometricEnabled })
    }),
  verifyQuickPin: (pin: string) =>
    api<{ success: boolean; message?: string }>('/api/partner-companion/quick-pin/verify', {
      method: 'POST',
      body: JSON.stringify({ pin })
    })
}

// ---------------------------------------------------------------- CA Practice Health, Succession & Valuation Desk
export type ValuationMethod = 'BlendedWeight' | 'DiscountedCashFlow' | 'RevenueMultiple' | 'EbitdaMultiple'
export type ValuationStatus = 'Draft' | 'Finalized' | 'ApprovedByPartners'
export type PartnerVestingStatus = 'FullyVested' | 'VestingInProgress' | 'Retired'
export type PartnerTransitionRole = 'SeniorPartner' | 'ManagingPartner' | 'JuniorPartner' | 'SuccessorInTraining' | 'RetiredHonorary'
export type RetirementPlanStatus = 'Draft' | 'ApprovedByPartnership' | 'ActivePayout' | 'FullySettled'
export type TransitionStage = 'Identified' | 'IntroductoryMeetingDone' | 'ShadowingAudit' | 'JointSignOff' | 'FullyHandedOver'
export type ClientRetentionRisk = 'Low' | 'Medium' | 'High'
export type FirmTierBenchmark = 'Tier1MetroBig10' | 'Tier2MidSizedMultiPartner' | 'Tier3BoutiqueSmall'

export type FirmTelemetryDto = {
  annualGrossBillings: number
  annualCollections: number
  activeClientsCount: number
  activePartnersCount: number
  activeStaffCount: number
  totalOutstandingReceivables: number
  estimatedDsoDays: number
  estimatedRealizationRate: number
  staffLeverageRatio: number
}

export type ProjectedCashFlowItem = {
  year: number
  projectedRevenue: number
  projectedEbitda: number
  freeCashFlow: number
  presentValue: number
}

export type PracticeValuationResultDto = {
  dcfEnterpriseValue: number
  multipleEnterpriseValue: number
  blendedFirmFairMarketValue: number
  firmGoodwillValue: number
  valuePerEquityPoint: number
  effectiveRevenueMultiple: number
  effectiveEbitdaMultiple: number
  projectedCashFlows: ProjectedCashFlowItem[]
}

export type CalculateValuationRequest = {
  annualGrossRevenue: number
  recurringComplianceRevenue: number
  advisoryAndOneOffRevenue: number
  ebitda: number
  partnerNormalizedCompensation: number
  netWorkingCapital: number
  netTangibleAssets: number
  projectedRevenueGrowthRate: number
  discountRateWacc: number
  terminalGrowthRate: number
  forecastYears: number
  revenueMultipleBase: number
  ebitdaMultipleBase: number
  auditFranchiseStickinessPremiumPct: number
  partnerConcentrationDiscountPct: number
  recurringRevenuePremiumPct: number
  method: ValuationMethod
}

export type SaveValuationRequest = {
  valuationName: string
  valuationDate: string
  method: ValuationMethod
  annualGrossRevenue: number
  recurringComplianceRevenue: number
  advisoryAndOneOffRevenue: number
  ebitda: number
  partnerNormalizedCompensation: number
  netWorkingCapital: number
  netTangibleAssets: number
  projectedRevenueGrowthRate: number
  discountRateWacc: number
  terminalGrowthRate: number
  forecastYears: number
  revenueMultipleBase: number
  ebitdaMultipleBase: number
  auditFranchiseStickinessPremiumPct: number
  partnerConcentrationDiscountPct: number
  recurringRevenuePremiumPct: number
  notes?: string
}

export type PracticeValuationDto = {
  id: string
  valuationName: string
  valuationDate: string
  method: ValuationMethod
  status: ValuationStatus
  annualGrossRevenue: number
  recurringComplianceRevenue: number
  advisoryAndOneOffRevenue: number
  ebitda: number
  partnerNormalizedCompensation: number
  netWorkingCapital: number
  netTangibleAssets: number
  projectedRevenueGrowthRate: number
  discountRateWacc: number
  terminalGrowthRate: number
  forecastYears: number
  revenueMultipleBase: number
  ebitdaMultipleBase: number
  auditFranchiseStickinessPremiumPct: number
  partnerConcentrationDiscountPct: number
  recurringRevenuePremiumPct: number
  dcfEnterpriseValue: number
  multipleEnterpriseValue: number
  blendedFirmFairMarketValue: number
  firmGoodwillValue: number
  valuePerEquityPoint: number
  projectedCashFlows: ProjectedCashFlowItem[]
  preparedByName?: string | null
  approvedByName?: string | null
  approvedAt?: string | null
  notes?: string | null
  createdAt: string
}

export type PartnerEquityDto = {
  id: string
  userId: string
  partnerName: string
  partnerEmail: string
  partnerMembershipNo: string
  equityPercentage: number
  capitalAccountBalance: number
  joiningDate: string
  targetRetirementDate?: string | null
  vestingStatus: PartnerVestingStatus
  vestedPercentage: number
  annualDrawShare: number
  role: PartnerTransitionRole
  isActive: boolean
  createdAt: string
}

export type SavePartnerEquityRequest = {
  id?: string
  userId: string
  partnerName: string
  partnerEmail: string
  partnerMembershipNo: string
  equityPercentage: number
  capitalAccountBalance: number
  joiningDate: string
  targetRetirementDate?: string | null
  vestingStatus: PartnerVestingStatus
  vestedPercentage: number
  annualDrawShare: number
  role: PartnerTransitionRole
}

export type AmortizationInstallment = {
  year: number
  beginningBalance: number
  principalPaid: number
  interestPaid: number
  totalInstallment: number
  endingBalance: number
}

export type CreateRetirementPlanRequest = {
  partnerEquityId: string
  retirementDate: string
  agreedFirmValuationAtRetirement: number
  capitalAccountRefundAmount: number
  payoutPeriodYears: number
  annualInterestRatePct: number
  partnershipNotes?: string
}

export type PartnerRetirementPlanDto = {
  id: string
  partnerEquityId: string
  partnerName: string
  retirementDate: string
  agreedFirmValuationAtRetirement: number
  partnerEquityPct: number
  grossEquityValue: number
  capitalAccountRefundAmount: number
  goodwillBuyoutAmount: number
  payoutPeriodYears: number
  annualInterestRatePct: number
  annualInstallmentAmount: number
  status: RetirementPlanStatus
  amortizationSchedule: AmortizationInstallment[]
  partnershipNotes?: string | null
  createdAt: string
}

export type SaveClientTransitionRequest = {
  id?: string
  retiringPartnerId: string
  successorPartnerId: string
  clientId: string
  annualClientFees: number
  stage: TransitionStage
  risk: ClientRetentionRisk
  targetHandoverDate: string
  handoverNotes?: string
}

export type ClientSuccessionTransitionDto = {
  id: string
  retiringPartnerId: string
  retiringPartnerName: string
  successorPartnerId: string
  successorPartnerName: string
  clientId: string
  clientName: string
  annualClientFees: number
  stage: TransitionStage
  risk: ClientRetentionRisk
  targetHandoverDate: string
  handoverNotes?: string | null
  createdAt: string
}

export type GenerateBenchmarkRequest = {
  benchmarkYear: number
  firmTier: FirmTierBenchmark
  overrideActualRevenuePerPartner?: number
  overrideActualRealizationRate?: number
  overrideActualDsoDays?: number
  overrideActualStaffLeverage?: number
  overrideActualEbitdaMargin?: number
}

export type PracticeBenchmarkDto = {
  id: string
  benchmarkYear: number
  firmTier: FirmTierBenchmark
  actualRevenuePerPartner: number
  actualRevenuePerEmployee: number
  actualRealizationRate: number
  actualDsoDays: number
  actualStaffLeverageRatio: number
  actualWipLockupDays: number
  actualEbitdaMarginPct: number
  benchmarkRevenuePerPartner: number
  benchmarkRevenuePerEmployee: number
  benchmarkRealizationRate: number
  benchmarkDsoDays: number
  benchmarkStaffLeverageRatio: number
  benchmarkWipLockupDays: number
  benchmarkEbitdaMarginPct: number
  overallHealthScore: number
  healthGrade: string
  insightsChecklist: string[]
  createdAt: string
}

export const practiceHealthApi = {
  getTelemetry: () =>
    api<FirmTelemetryDto>('/api/practice-health/telemetry'),
  calculateValuation: (req: CalculateValuationRequest) =>
    api<PracticeValuationResultDto>('/api/practice-health/valuation/calculate', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  saveValuation: (req: SaveValuationRequest) =>
    api<PracticeValuationDto>('/api/practice-health/valuation', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  getValuations: () =>
    api<PracticeValuationDto[]>('/api/practice-health/valuation'),
  getValuation: (id: string) =>
    api<PracticeValuationDto>(`/api/practice-health/valuation/${id}`),
  approveValuation: (id: string) =>
    api<PracticeValuationDto>(`/api/practice-health/valuation/${id}/approve`, {
      method: 'POST'
    }),
  getEquities: () =>
    api<PartnerEquityDto[]>('/api/practice-health/equity'),
  saveEquity: (req: SavePartnerEquityRequest) =>
    api<PartnerEquityDto>('/api/practice-health/equity', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  deleteEquity: (id: string) =>
    api<void>(`/api/practice-health/equity/${id}`, {
      method: 'DELETE'
    }),
  getRetirementPlans: () =>
    api<PartnerRetirementPlanDto[]>('/api/practice-health/retirement-plans'),
  createRetirementPlan: (req: CreateRetirementPlanRequest) =>
    api<PartnerRetirementPlanDto>('/api/practice-health/retirement-plans', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  updateRetirementStatus: (id: string, status: RetirementPlanStatus) =>
    api<PartnerRetirementPlanDto>(`/api/practice-health/retirement-plans/${id}/status?status=${status}`, {
      method: 'PATCH'
    }),
  getTransitions: () =>
    api<ClientSuccessionTransitionDto[]>('/api/practice-health/transitions'),
  saveTransition: (req: SaveClientTransitionRequest) =>
    api<ClientSuccessionTransitionDto>('/api/practice-health/transitions', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  deleteTransition: (id: string) =>
    api<void>(`/api/practice-health/transitions/${id}`, {
      method: 'DELETE'
    }),
  generateBenchmark: (req: GenerateBenchmarkRequest) =>
    api<PracticeBenchmarkDto>('/api/practice-health/benchmarks/generate', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  getBenchmarks: () =>
    api<PracticeBenchmarkDto[]>('/api/practice-health/benchmarks')
}

export const featuresApi = {
  getFeatures: () => api<Record<string, boolean>>('/api/features'),
  getFeature: (key: string) => api<{ key: string; isEnabled: boolean }>(`/api/features/${key}`),
  setFeature: (key: string, enabled: boolean) =>
    api<{ key: string; isEnabled: boolean }>(`/api/features/${key}`, {
      method: 'POST',
      body: JSON.stringify({ enabled })
    })
}

export type StatutorySchemaStatusDto = {
  key: string
  formName: string
  authority: string
  builtInVersion: string
  verifiedThroughPeriod: string
  periodIsAssessmentYear: boolean
  refreshSchedule: string
  ownerRole: string
  refreshNotes: string
  isStale: boolean
  warning?: string | null
}

export type StatutorySchemaCatalogDto = {
  generatedAtUtc: string
  currentFy: string
  currentAy: string
  schemas: StatutorySchemaStatusDto[]
}

export const systemApi = {
  getSchemas: (period?: string) =>
    api<StatutorySchemaCatalogDto>(`/api/system/schemas${period ? `?period=${encodeURIComponent(period)}` : ''}`),
}























