import { api, apiText } from './client.ts'
import type { ExportForm3CdJsonRequest, IncomeTaxJsonExportResult } from './tax.ts'

// -------------------------------------------------------------
// Sprint 15: Statutory Audit & Working Papers Types (ICAI SA)
// -------------------------------------------------------------

export type AuditEngagementDto = {
  id: string
  clientId: string
  clientName?: string | null
  financialYear: string
  auditType: string
  title: string
  leadPartnerId?: string | null
  leadPartnerName?: string | null
  managerId?: string | null
  managerName?: string | null
  plannedStartDate?: string | null
  plannedEndDate?: string | null
  status: string
  benchmarkType: string
  benchmarkAmount: number
  overallMateriality: number
  performanceMateriality: number
  trivialThreshold: number
  auditOpinion?: string | null
  notes?: string | null
  auditReportDate?: string | null
  archivalDeadline?: string | null
  isArchived: boolean
  archivedAt?: string | null
  archivedBy?: string | null
  archivedByName?: string | null
  eqrRequired: boolean
  eqrPartnerId?: string | null
  eqrPartnerName?: string | null
  eqrStatus: string
  archivalStatus: string
  openReviewNotesCount: number
  canSignOff: boolean
  signOffValidationMessage: string
  totalWorkingPapers: number
  reviewedWorkingPapers: number
  createdAt: string
  updatedAt?: string | null
}

export type AuditWorkingPaperDto = {
  id: string
  engagementId: string
  refCode: string
  area: string
  title: string
  assertion: string
  objective: string
  proceduresPerformed: string
  samplingMethod: string
  populationValue: number
  sampleValue: number
  itemsTestedCount: number
  exceptionsNoted?: string | null
  conclusion: string
  status: string
  preparerId?: string | null
  preparerName?: string | null
  preparedAt?: string | null
  reviewerId?: string | null
  reviewerName?: string | null
  reviewedAt?: string | null
  reviewNotes?: string | null
  attachments: string[]
  reviewNotesCount: number
  openReviewNotesCount: number
  createdAt: string
  updatedAt?: string | null
}

export type PreIssuanceChecklistItemDto = {
  code: string
  description: string
  required: boolean
  isVerified: boolean
  comments?: string | null
  verifiedAt?: string | null
}

export type AuditEqrReviewDto = {
  id: string
  engagementId: string
  reviewType: string
  eqrPartnerId: string
  eqrPartnerName?: string | null
  reviewStatus: string
  evaluationMateriality?: string | null
  evaluationSignificantRisks?: string | null
  evaluationGoingConcern?: string | null
  evaluationAuditOpinion?: string | null
  preIssuanceChecklist: PreIssuanceChecklistItemDto[]
  eqrSignoffDate?: string | null
  eqrConclusionRemarks?: string | null
  createdAt: string
  updatedAt?: string | null
}

export type AuditReviewNoteDto = {
  id: string
  engagementId: string
  workingPaperId?: string | null
  workingPaperRef?: string | null
  workingPaperTitle?: string | null
  raisedByUserId: string
  raisedByName?: string | null
  raisedByRole: string
  category: string
  priority: string
  query: string
  status: string
  response?: string | null
  responseByUserId?: string | null
  responseByName?: string | null
  responseAt?: string | null
  clearedByUserId?: string | null
  clearedByName?: string | null
  clearedAt?: string | null
  createdAt: string
  updatedAt?: string | null
}

export type CreateAuditEngagementRequest = {
  clientId: string
  financialYear: string
  auditType?: string | null
  title: string
  leadPartnerId?: string | null
  managerId?: string | null
  plannedStartDate?: string | null
  plannedEndDate?: string | null
  benchmarkType?: string | null
  benchmarkAmount: number
  eqrRequired: boolean
  eqrPartnerId?: string | null
  notes?: string | null
}

export type SignOffAuditReportRequest = {
  auditReportDate: string
  auditOpinion: string
  notes?: string | null
}

export type ArchiveEngagementRequest = {
  notes?: string | null
}

export type CreateEqrReviewRequest = {
  reviewType: string
  eqrPartnerId: string
}

export type UpdateEqrReviewRequest = {
  evaluationMateriality?: string | null
  evaluationSignificantRisks?: string | null
  evaluationGoingConcern?: string | null
  evaluationAuditOpinion?: string | null
  preIssuanceChecklist?: PreIssuanceChecklistItemDto[] | null
  eqrConclusionRemarks?: string | null
}

export type ClearEqrReviewRequest = {
  eqrConclusionRemarks: string
  preIssuanceChecklist: PreIssuanceChecklistItemDto[]
}

export type CreateReviewNoteRequest = {
  workingPaperId?: string | null
  raisedByRole: string
  category: string
  priority: string
  query: string
}

export type RespondReviewNoteRequest = {
  response: string
}

export type ReopenReviewNoteRequest = {
  remarks: string
}

export type UpdateMaterialityRequest = {
  benchmarkType: string
  benchmarkAmount: number
  overallMaterialityPercent?: number | null
  performanceMaterialityPercent?: number | null
  trivialThresholdPercent?: number | null
}

export type SaveWorkingPaperRequest = {
  refCode: string
  area: string
  title: string
  assertion?: string | null
  objective: string
  proceduresPerformed?: string | null
  samplingMethod?: string | null
  populationValue: number
  sampleValue: number
  itemsTestedCount: number
  exceptionsNoted?: string | null
  conclusion?: string | null
}

export type ReviewWorkingPaperRequest = {
  status: string
  reviewNotes?: string | null
}

export type UpdateEngagementStatusRequest = {
  status: string
  auditOpinion?: string | null
}

export type AuditSummaryDto = {
  totalEngagements: number
  planningCount: number
  fieldworkCount: number
  reviewCount: number
  signedOffCount: number
  archivedCount: number
  archivalDueSoonCount: number
  archivalOverdueCount: number
  eqrPendingCount: number
  totalWorkingPapers: number
  openReviewNotesCount: number
  exceptionsFlaggedCount: number
}

export type LeadScheduleDto = {
  id: string
  engagementId: string
  leadCode: string
  leadTitle: string
  scheduleCategory: string
  unadjustedBookBalance: number
  auditAdjustmentsDebit: number
  auditAdjustmentsCredit: number
  auditedBalance: number
  priorYearBalance: number
  varianceAmount: number
  variancePercentage: number
  isMaterialVariance: boolean
  auditProceduresSummary?: string | null
  exceptionsNoted?: string | null
  status: string
  signedOffByUserId?: string | null
  signedOffByName?: string | null
  signedOffAt?: string | null
  createdAt: string
  updatedAt?: string | null
}

export type UpdateLeadScheduleRequest = {
  auditAdjustmentsDebit: number
  auditAdjustmentsCredit: number
  priorYearBalance: number
  auditProceduresSummary?: string | null
  exceptionsNoted?: string | null
  status: string
  signOff: boolean
}

export type GenerateLeadSchedulesRequest = {
  trialBalanceImportId?: string | null
}

export type DossierIndexSectionDto = {
  indexCode: string
  sectionTitle: string
  saStandard: string
  mandatory: boolean
  status: string
  itemsCount: number
  summaryNotes: string
}

export type AuditDossierDto = {
  id: string
  engagementId: string
  dossierType: string
  version: number
  status: string
  integritySha256: string
  nfraInspectionReady: boolean
  totalWorkingPapersIncluded: number
  leadSchedulesCount: number
  totalExceptionsNoted: number
  totalOpenNotes: number
  partnerSignoffRemarks?: string | null
  indexSections: DossierIndexSectionDto[]
  compiledAt: string
  compiledBy?: string | null
  compiledByName?: string | null
  sealedAt?: string | null
  sealedBy?: string | null
  sealedByName?: string | null
  createdAt: string
}

export type CompileDossierRequest = {
  dossierType?: string
  notes?: string | null
}

export type SealDossierRequest = {
  partnerSignoffRemarks: string
}

export type DossierExportHtmlDto = {
  htmlContent: string
  integritySha256: string
  generatedAt: string
}

// -------------------------------------------------------------
// Sprint 45: SA 505 External Confirmation Types
// -------------------------------------------------------------

export type ConfirmationCampaignDto = {
  id: string
  auditEngagementId: string
  title: string
  description?: string | null
  asOfDate: string
  cutoffDate: string
  status: string
  totalRequestsCount: number
  confirmedAgreedCount: number
  disputedCount: number
  pendingCount: number
  totalBookBalanceAmount: number
  totalConfirmedAmount: number
  varianceAmountTotal: number
  createdAt: string
  updatedAt?: string | null
}

export type ExternalConfirmationRequestDto = {
  id: string
  campaignId: string
  auditEngagementId: string
  leadScheduleRef: string
  partyType: string
  partyName: string
  partyContactEmail: string
  partyContactPhone?: string | null
  partyPanGstin?: string | null
  confirmationType: string
  bookBalanceAmount: number
  currency: string
  asOfDate: string
  secureAccessToken: string
  tokenExpiresAt: string
  status: string
  sentAt?: string | null
  respondedAt?: string | null
  confirmedBalanceAmount?: number | null
  varianceAmount?: number | null
  disputeReason: string
  thirdPartyRemarks?: string | null
  thirdPartySignatoryName?: string | null
  thirdPartyDesignation?: string | null
  alternativeProceduresPerformed?: string | null
  auditorConclusion: string
  proposedAdjustmentAmount?: number | null
  auditorNotes?: string | null
  reviewedBy?: string | null
  reviewedAt?: string | null
  createdAt: string
}

export type CreateConfirmationCampaignRequest = {
  title: string
  description?: string | null
  asOfDate: string
  cutoffDate: string
}

export type CreateConfirmationRequest = {
  leadScheduleRef: string
  partyType: string
  partyName: string
  partyContactEmail: string
  partyContactPhone?: string | null
  partyPanGstin?: string | null
  confirmationType: string
  bookBalanceAmount: number
  asOfDate: string
}

export type AutoPopulateConfirmationsRequest = {
  trialBalanceImportId?: string | null
  minimumDebtorBalance?: number
  minimumCreditorBalance?: number
  topNCount?: number
}

export type SubmitConfirmationResponseRequest = {
  confirmedBalanceAmount: number
  disputeReason: string
  thirdPartyRemarks?: string | null
  thirdPartySignatoryName?: string | null
  thirdPartyDesignation?: string | null
}

export type UpdateConfirmationAuditorEvaluationRequest = {
  status: string
  alternativeProceduresPerformed?: string | null
  auditorConclusion: string
  proposedAdjustmentAmount?: number | null
  auditorNotes?: string | null
}

export type PublicConfirmationDetailsDto = {
  clientName: string
  auditorFirmName: string
  partyName: string
  partyType: string
  confirmationType: string
  bookBalanceAmount?: number | null
  asOfDate: string
  isExpired: boolean
  alreadyResponded: boolean
  currentStatus: string
}

export type ConfirmationSummaryExportHtmlDto = {
  htmlContent: string
  generatedAt: string
}

// -------------------------------------------------------------
// Sprint 46: 1-Click ICAI Independent Auditor's Report & Schedule III Notes
// -------------------------------------------------------------

export type KeyAuditMatterDto = {
  id: string
  reportId: string
  category: string
  title: string
  descriptionOfMatter: string
  whyConsideredSignificant: string
  howAddressedInAudit: string
  keyDocumentationRef?: string | null
}

export type IndependentAuditorReportDto = {
  id: string
  auditEngagementId: string
  reportTitle: string
  opinionType: string
  reportDate: string
  placeOfSignature: string
  auditorFirmName: string
  firmRegistrationNumber: string
  partnerName: string
  partnerMembershipNumber: string
  udin?: string | null
  opinionParagraph: string
  basisForOpinionParagraph: string
  materialUncertaintyGoingConcernParagraph?: string | null
  emphasisOfMatterParagraph?: string | null
  otherMatterParagraph?: string | null
  includeKeyAuditMatters: boolean
  keyAuditMattersIntro?: string | null
  responsibilitiesOfManagementParagraph: string
  auditorResponsibilitiesParagraph: string
  clause143_3_a_InformationObtained: boolean
  clause143_3_b_ProperBooksKept: boolean
  clause143_3_c_AgreementWithBooks: boolean
  clause143_3_d_ComplianceWithAS: boolean
  clause143_3_e_AdverseFunctioningRemarks?: string | null
  clause143_3_f_DirectorsDisqualified: boolean
  clause143_3_g_MaintenanceAccountsQualifications?: string | null
  clause143_3_h_InternalFinancialControlsAnnexure: boolean
  rule11_a_PendingLitigations: string
  rule11_b_ForeseeableLosses: string
  rule11_c_IepfTransfers: string
  rule11_e_IntermediaryFunds: string
  rule11_f_DividendCompliance: string
  rule11_g_AuditTrailStatus: string
  rule11_g_AuditTrailRemarks: string
  hasCaro2020Annexure: boolean
  status: string
  keyAuditMatters: KeyAuditMatterDto[]
  createdAt: string
  updatedAt?: string | null
}

export type GenerateAuditorReportRequest = {
  opinionType?: string
  placeOfSignature?: string
  qualificationDetails?: string | null
  includeKeyAuditMatters?: boolean
  emphasisOfMatter?: string | null
  materialUncertaintyGoingConcern?: string | null
}

export type UpdateAuditorReportRequest = {
  opinionType: string
  placeOfSignature: string
  opinionParagraph: string
  basisForOpinionParagraph: string
  materialUncertaintyGoingConcernParagraph?: string | null
  emphasisOfMatterParagraph?: string | null
  otherMatterParagraph?: string | null
  includeKeyAuditMatters: boolean
  keyAuditMattersIntro?: string | null
  responsibilitiesOfManagementParagraph: string
  auditorResponsibilitiesParagraph: string
  rule11_g_AuditTrailStatus: string
  rule11_g_AuditTrailRemarks: string
  keyAuditMatters?: KeyAuditMatterDto[]
}

export type IssueReportWithUdinRequest = {
  udin: string
  reportDate: string
}

export type AuditorReportHtmlExportDto = {
  htmlContent: string
  opinionType: string
  udin?: string | null
  generatedAt: string
}

export type NotesToAccountsDto = {
  id: string
  auditEngagementId: string
  financialYear: string
  note1CorporateInformation: string
  note2AccountingPolicies: string
  balanceSheetNotesJson: string
  profitAndLossNotesJson: string
  regulatoryRatiosJson: string
  additionalRegulatoryDisclosures: string
  status: string
  createdAt: string
  updatedAt?: string | null
}

export type GenerateNotesToAccountsRequest = {
  trialBalanceImportId?: string | null
}

export type UpdateNotesToAccountsRequest = {
  note1CorporateInformation: string
  note2AccountingPolicies: string
  additionalRegulatoryDisclosures: string
  status: string
}

export type NotesToAccountsHtmlExportDto = {
  htmlContent: string
  generatedAt: string
}

export const auditApi = {
  summary: () => api<AuditSummaryDto>('/api/audit/summary'),
  listEngagements: (clientId?: string, fy?: string, status?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (fy) p.set('financialYear', fy)
    if (status) p.set('status', status)
    const qs = p.toString()
    return api<AuditEngagementDto[]>(`/api/audit/engagements${qs ? `?${qs}` : ''}`)
  },
  getEngagement: (id: string) => api<AuditEngagementDto>(`/api/audit/engagements/${id}`),
  createEngagement: (req: CreateAuditEngagementRequest) => api<AuditEngagementDto>('/api/audit/engagements', { method: 'POST', body: JSON.stringify(req) }),
  updateMateriality: (id: string, req: UpdateMaterialityRequest) => api<AuditEngagementDto>(`/api/audit/engagements/${id}/materiality`, { method: 'PUT', body: JSON.stringify(req) }),
  updateStatus: (id: string, req: UpdateEngagementStatusRequest) => api<AuditEngagementDto>(`/api/audit/engagements/${id}/status`, { method: 'PUT', body: JSON.stringify(req) }),
  deleteEngagement: (id: string) => api<void>(`/api/audit/engagements/${id}`, { method: 'DELETE' }),

  signOffAudit: (id: string, req: SignOffAuditReportRequest) => api<AuditEngagementDto>(`/api/audit/engagements/${id}/signoff`, { method: 'POST', body: JSON.stringify(req) }),
  archiveEngagement: (id: string, req: ArchiveEngagementRequest) => api<AuditEngagementDto>(`/api/audit/engagements/${id}/archive`, { method: 'POST', body: JSON.stringify(req) }),

  getEqrReview: (engagementId: string) => api<AuditEqrReviewDto>(`/api/audit/engagements/${engagementId}/eqr`),
  assignEqr: (engagementId: string, req: CreateEqrReviewRequest) => api<AuditEqrReviewDto>(`/api/audit/engagements/${engagementId}/eqr/assign`, { method: 'POST', body: JSON.stringify(req) }),
  updateEqr: (id: string, req: UpdateEqrReviewRequest) => api<AuditEqrReviewDto>(`/api/audit/eqr/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  clearEqr: (id: string, req: ClearEqrReviewRequest) => api<AuditEqrReviewDto>(`/api/audit/eqr/${id}/clear`, { method: 'POST', body: JSON.stringify(req) }),

  listReviewNotes: (engagementId: string, workingPaperId?: string, status?: string, priority?: string) => {
    const p = new URLSearchParams()
    if (workingPaperId) p.set('workingPaperId', workingPaperId)
    if (status) p.set('status', status)
    if (priority) p.set('priority', priority)
    const qs = p.toString()
    return api<AuditReviewNoteDto[]>(`/api/audit/engagements/${engagementId}/review-notes${qs ? `?${qs}` : ''}`)
  },
  createReviewNote: (engagementId: string, req: CreateReviewNoteRequest) => api<AuditReviewNoteDto>(`/api/audit/engagements/${engagementId}/review-notes`, { method: 'POST', body: JSON.stringify(req) }),
  respondReviewNote: (id: string, req: RespondReviewNoteRequest) => api<AuditReviewNoteDto>(`/api/audit/review-notes/${id}/respond`, { method: 'POST', body: JSON.stringify(req) }),
  clearReviewNote: (id: string) => api<AuditReviewNoteDto>(`/api/audit/review-notes/${id}/clear`, { method: 'POST', body: JSON.stringify({}) }),
  reopenReviewNote: (id: string, req: ReopenReviewNoteRequest) => api<AuditReviewNoteDto>(`/api/audit/review-notes/${id}/reopen`, { method: 'POST', body: JSON.stringify(req) }),
  getChecklistTemplate: () => api<PreIssuanceChecklistItemDto[]>('/api/audit/checklist-template'),

  listWorkingPapers: (engagementId: string, area?: string, status?: string) => {
    const p = new URLSearchParams()
    if (area) p.set('area', area)
    if (status) p.set('status', status)
    const qs = p.toString()
    return api<AuditWorkingPaperDto[]>(`/api/audit/engagements/${engagementId}/working-papers${qs ? `?${qs}` : ''}`)
  },
  getWorkingPaper: (id: string) => api<AuditWorkingPaperDto>(`/api/audit/working-papers/${id}`),
  createWorkingPaper: (engagementId: string, req: SaveWorkingPaperRequest) => api<AuditWorkingPaperDto>(`/api/audit/engagements/${engagementId}/working-papers`, { method: 'POST', body: JSON.stringify(req) }),
  updateWorkingPaper: (id: string, req: SaveWorkingPaperRequest) => api<AuditWorkingPaperDto>(`/api/audit/working-papers/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  reviewWorkingPaper: (id: string, req: ReviewWorkingPaperRequest) => api<AuditWorkingPaperDto>(`/api/audit/working-papers/${id}/review`, { method: 'PUT', body: JSON.stringify(req) }),
  deleteWorkingPaper: (id: string) => api<void>(`/api/audit/working-papers/${id}`, { method: 'DELETE' }),

  // Lead Schedules (A to Q) & SA 230
  getLeadSchedules: (engagementId: string) => api<LeadScheduleDto[]>(`/api/audit/engagements/${engagementId}/lead-schedules`),
  generateLeadSchedules: (engagementId: string, req: GenerateLeadSchedulesRequest = {}) => api<LeadScheduleDto[]>(`/api/audit/engagements/${engagementId}/lead-schedules/generate`, { method: 'POST', body: JSON.stringify(req) }),
  updateLeadSchedule: (id: string, req: UpdateLeadScheduleRequest) => api<LeadScheduleDto>(`/api/audit/lead-schedules/${id}`, { method: 'PUT', body: JSON.stringify(req) }),

  // SA 230 / SQC 1 Digital Audit Dossier & NFRA Defense Vault
  getDossier: (engagementId: string) => api<AuditDossierDto>(`/api/audit/engagements/${engagementId}/dossier`),
  compileDossier: (engagementId: string, req: CompileDossierRequest = {}) => api<AuditDossierDto>(`/api/audit/engagements/${engagementId}/dossier/compile`, { method: 'POST', body: JSON.stringify(req) }),
  sealDossier: (dossierId: string, req: SealDossierRequest) => api<AuditDossierDto>(`/api/audit/dossier/${dossierId}/seal`, { method: 'POST', body: JSON.stringify(req) }),
  exportDossierHtml: (engagementId: string) => api<DossierExportHtmlDto>(`/api/audit/engagements/${engagementId}/dossier/export-html`),

  // SA 505 External Confirmations Desk
  getConfirmationCampaigns: (engagementId: string) =>
    api<ConfirmationCampaignDto[]>(`/api/audit/engagements/${engagementId}/confirmation-campaigns`),
  createConfirmationCampaign: (engagementId: string, req: CreateConfirmationCampaignRequest) =>
    api<ConfirmationCampaignDto>(`/api/audit/engagements/${engagementId}/confirmation-campaigns`, { method: 'POST', body: JSON.stringify(req) }),
  getConfirmationRequests: (campaignId: string) =>
    api<ExternalConfirmationRequestDto[]>(`/api/audit/confirmation-campaigns/${campaignId}/requests`),
  createConfirmationRequest: (campaignId: string, req: CreateConfirmationRequest) =>
    api<ExternalConfirmationRequestDto>(`/api/audit/confirmation-campaigns/${campaignId}/requests`, { method: 'POST', body: JSON.stringify(req) }),
  autoPopulateConfirmations: (campaignId: string, req: AutoPopulateConfirmationsRequest = {}) =>
    api<ExternalConfirmationRequestDto[]>(`/api/audit/confirmation-campaigns/${campaignId}/auto-populate`, { method: 'POST', body: JSON.stringify(req) }),
  sendConfirmationRequests: (campaignId: string, requestIds?: string[]) =>
    api<{ sentCount: number }>(`/api/audit/confirmation-campaigns/${campaignId}/send`, { method: 'POST', body: JSON.stringify(requestIds || null) }),
  updateConfirmationEvaluation: (requestId: string, req: UpdateConfirmationAuditorEvaluationRequest) =>
    api<ExternalConfirmationRequestDto>(`/api/audit/confirmations/${requestId}/evaluate`, { method: 'PUT', body: JSON.stringify(req) }),
  exportConfirmationSummaryHtml: (campaignId: string) =>
    api<ConfirmationSummaryExportHtmlDto>(`/api/audit/confirmation-campaigns/${campaignId}/export-summary`),
  getConfirmationLetterHtml: (requestId: string) =>
    apiText(`/api/audit/confirmations/${requestId}/letter-html`),
  getPublicConfirmation: (token: string) =>
    api<PublicConfirmationDetailsDto>(`/api/audit/confirmations/public/${token}`),
  submitPublicConfirmation: (token: string, req: SubmitConfirmationResponseRequest) =>
    api<ExternalConfirmationRequestDto>(`/api/audit/confirmations/public/${token}/respond`, { method: 'POST', body: JSON.stringify(req) }),

  // 1-Click ICAI Independent Auditor's Report (SA 700/701/705/706) & Schedule III Notes (Sprint 46)
  getAuditorReport: (engagementId: string) =>
    api<IndependentAuditorReportDto>(`/api/audit/engagements/${engagementId}/auditor-report`),
  generateAuditorReport: (engagementId: string, req: GenerateAuditorReportRequest = {}) =>
    api<IndependentAuditorReportDto>(`/api/audit/engagements/${engagementId}/auditor-report/generate`, { method: 'POST', body: JSON.stringify(req) }),
  updateAuditorReport: (id: string, req: UpdateAuditorReportRequest) =>
    api<IndependentAuditorReportDto>(`/api/audit/auditor-reports/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  issueReportWithUdin: (id: string, req: IssueReportWithUdinRequest) =>
    api<IndependentAuditorReportDto>(`/api/audit/auditor-reports/${id}/issue-udin`, { method: 'POST', body: JSON.stringify(req) }),
  exportAuditorReportHtml: (engagementId: string) =>
    api<AuditorReportHtmlExportDto>(`/api/audit/engagements/${engagementId}/auditor-report/export-html`),

  getNotesToAccounts: (engagementId: string) =>
    api<NotesToAccountsDto>(`/api/audit/engagements/${engagementId}/notes-to-accounts`),
  generateNotesToAccounts: (engagementId: string, req: GenerateNotesToAccountsRequest = {}) =>
    api<NotesToAccountsDto>(`/api/audit/engagements/${engagementId}/notes-to-accounts/generate`, { method: 'POST', body: JSON.stringify(req) }),
  updateNotesToAccounts: (id: string, req: UpdateNotesToAccountsRequest) =>
    api<NotesToAccountsDto>(`/api/audit/notes-to-accounts/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  exportNotesToAccountsHtml: (engagementId: string) =>
    api<NotesToAccountsHtmlExportDto>(`/api/audit/engagements/${engagementId}/notes-to-accounts/export-html`),
}


// -------------------------------------------------------------
// Sprint 30: CARO 2020 Automated Audit Checklist & Disclosures Generator
// -------------------------------------------------------------

export type CaroClauseResponseDto = {
  id: string
  assessmentId: string
  clauseNumber: string
  clauseTitle: string
  category: string
  status: string
  auditorRemark: string
  hasDiscrepancy: boolean
  discrepancyAmount?: number | null
  supportingWpsRef?: string | null
  verifiedByUserId?: string | null
  verifiedByName?: string | null
  verifiedAt?: string | null
  updatedAt?: string | null
}

export type CaroAssessmentDto = {
  id: string
  clientId: string
  clientName?: string | null
  engagementId?: string | null
  engagementTitle?: string | null
  financialYear: string
  companyType: string
  isHoldingOrSubsidiaryOfPublic: boolean
  paidUpCapitalAndReserves: number
  totalBorrowings: number
  totalRevenue: number
  isCaroApplicable: boolean
  exemptionReason?: string | null
  status: string
  qualificationsCount: number
  adverseRemarksCount: number
  generatedAnnexureText?: string | null
  auditorConclusion?: string | null
  finalizedByUserId?: string | null
  finalizedByName?: string | null
  finalizedAt?: string | null
  createdAt: string
  updatedAt?: string | null
  clauseResponses: CaroClauseResponseDto[]
}

export type SaveCaroAssessmentRequest = {
  clientId: string
  engagementId?: string | null
  financialYear: string
  companyType: string
  isHoldingOrSubsidiaryOfPublic: boolean
  paidUpCapitalAndReserves: number
  totalBorrowings: number
  totalRevenue: number
  auditorConclusion?: string | null
}

export type UpdateClauseResponseRequest = {
  status: string
  auditorRemark: string
  hasDiscrepancy: boolean
  discrepancyAmount?: number | null
  supportingWpsRef?: string | null
}

export type CaroSummaryDto = {
  totalAssessments: number
  applicableCount: number
  exemptCount: number
  finalizedCount: number
  totalQualifications: number
  totalAdverseRemarks: number
}

export type CaroClauseTemplateDto = {
  clauseNumber: string
  title: string
  category: string
  standardRemark: string
}

export const caroApi = {
  getAssessments: (clientId?: string, fy?: string, status?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (fy) p.set('fy', fy)
    if (status) p.set('status', status)
    const qs = p.toString()
    return api<CaroAssessmentDto[]>(`/api/caro/assessments${qs ? `?${qs}` : ''}`)
  },
  getAssessmentById: (id: string) => api<CaroAssessmentDto>(`/api/caro/assessments/${id}`),
  createAssessment: (req: SaveCaroAssessmentRequest) =>
    api<CaroAssessmentDto>('/api/caro/assessments', { method: 'POST', body: JSON.stringify(req) }),
  updateAssessment: (id: string, req: SaveCaroAssessmentRequest) =>
    api<CaroAssessmentDto>(`/api/caro/assessments/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  updateClause: (assessmentId: string, clauseId: string, req: UpdateClauseResponseRequest) =>
    api<CaroAssessmentDto>(`/api/caro/assessments/${assessmentId}/clauses/${clauseId}`, { method: 'PUT', body: JSON.stringify(req) }),
  generateAnnexure: (assessmentId: string) =>
    api<{ annexureText: string }>(`/api/caro/assessments/${assessmentId}/generate-annexure`, { method: 'POST' }),
  finalizeAssessment: (assessmentId: string, conclusion?: string) =>
    api<CaroAssessmentDto>(`/api/caro/assessments/${assessmentId}/finalize`, { method: 'POST', body: JSON.stringify({ conclusion }) }),
  getClauseTemplates: () =>
    api<CaroClauseTemplateDto[]>('/api/caro/clauses-template'),
  getSummary: () =>
    api<CaroSummaryDto>('/api/caro/summary')
}

// -------------------------------------------------------------
// Sprint 31: Form 3CD Tax Audit Statement & Clause Disclosures
// -------------------------------------------------------------

export type Form3CdClauseResponseDto = {
  id: string
  assessmentId: string
  clauseNumber: string
  clauseTitle: string
  category: string
  status: string // Clean, Disallowed, Qualified, NotApplicable
  reportedAmount: number
  auditorRemarks: string
  hasDiscrepancy: boolean
  particularsJson?: string | null
  workpaperRef?: string | null
  verifiedByUserId?: string | null
  verifiedByName?: string | null
  verifiedAt?: string | null
  updatedAt?: string | null
}

export type Form3CdAssessmentDto = {
  id: string
  clientId: string
  clientName?: string | null
  auditEngagementId?: string | null
  auditEngagementTitle?: string | null
  financialYear: string
  assessmentYear: string
  auditType: string // Form3CA, Form3CB
  section44AbClause: string
  totalTurnoverOrGrossReceipts: number
  totalCashReceipts: number
  totalPayments: number
  totalCashPayments: number
  cashReceiptPercentage: number
  cashPaymentPercentage: number
  isTaxAuditMandatory: boolean
  applicabilityReason?: string | null
  assesseeName: string
  pan: string
  address: string
  gstin?: string | null
  status: string
  methodOfAccounting: string
  optedSpecialTaxRegime: string
  totalDisallowanceSec40a: number
  totalDisallowanceSec40A3: number
  totalDisallowanceSec43B: number
  totalDisallowanceSec43Bh: number
  totalDisallowanceSec361va: number
  totalSec269Violations: number
  totalIcdsNetAdjustment: number
  totalNetIncomeAdjustment: number
  assessmentStatus: string // draft, in_review, completed, finalized
  qualificationsCount: number
  discrepanciesCount: number
  auditorObservations?: string | null
  generatedReportText?: string | null
  finalizedByUserId?: string | null
  finalizedByName?: string | null
  finalizedAt?: string | null
  createdAt: string
  updatedAt?: string | null
  clauseResponses: Form3CdClauseResponseDto[]
}

export type SaveForm3CdAssessmentRequest = {
  clientId: string
  auditEngagementId?: string | null
  financialYear: string
  assessmentYear: string
  auditType: string
  section44AbClause?: string | null
  totalTurnoverOrGrossReceipts: number
  totalCashReceipts: number
  totalPayments: number
  totalCashPayments: number
  assesseeName: string
  pan: string
  address: string
  gstin?: string | null
  status: string
  methodOfAccounting: string
  optedSpecialTaxRegime: string
  auditorObservations?: string | null
  declaresLowerPresumptiveProfit: boolean
  is44AdLockout: boolean
  /** professional offering income under 44ADA (s.58 Sl. No. 3) at not less than the deemed 50% */
  optsPresumptive44Ada?: boolean
  isAuditedUnderOtherLaw: boolean
  isBusiness: boolean
}

export type UpdateForm3CdClauseRequest = {
  status: string
  reportedAmount: number
  auditorRemarks: string
  hasDiscrepancy: boolean
  particularsJson?: string | null
  workpaperRef?: string | null
}

export type EvaluateApplicabilityRequest = {
  entityType: string
  isBusiness: boolean
  turnoverOrGrossReceipts: number
  cashReceipts: number
  totalPayments: number
  cashPayments: number
  isAuditedUnderOtherLaw: boolean
  declaresLowerPresumptiveProfit: boolean
  is44AdLockout: boolean
  /** professional offering income under 44ADA (s.58 Sl. No. 3) at not less than the deemed 50% */
  optsPresumptive44Ada?: boolean
  /** "2026-27": decides whether the 1961 or the 2025 Act is cited */
  financialYear?: string
}

export type Form3CdApplicabilityEvaluation = {
  isMandatory: boolean
  recommendedAuditType: string
  applicableClause: string
  cashReceiptPercent: number
  cashPaymentPercent: number
  rationale: string
  statutoryTurnoverThreshold: number
}

export type Form3CdClauseTemplateDto = {
  clauseNumber: string
  clauseTitle: string
  category: string
  description: string
}

export type Form3CdSummaryDto = {
  totalAssessments: number
  mandatoryCount: number
  exemptCount: number
  finalizedCount: number
  totalNetDisallowances: number
  total43BhMsmeDisallowances: number
  total269Violations: number
}

export const taxAuditApi = {
  getSummary: () => api<Form3CdSummaryDto>('/api/taxaudit/summary'),
  getClauseTemplates: () => api<Form3CdClauseTemplateDto[]>('/api/taxaudit/clauses-template'),
  evaluateApplicability: (req: EvaluateApplicabilityRequest) =>
    api<Form3CdApplicabilityEvaluation>('/api/taxaudit/evaluate-applicability', { method: 'POST', body: JSON.stringify(req) }),
  getAssessments: (clientId?: string, fy?: string, status?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (fy) p.set('fy', fy)
    if (status) p.set('status', status)
    const qs = p.toString()
    return api<Form3CdAssessmentDto[]>(`/api/taxaudit/assessments${qs ? `?${qs}` : ''}`)
  },
  getAssessmentById: (id: string) => api<Form3CdAssessmentDto>(`/api/taxaudit/assessments/${id}`),
  createAssessment: (req: SaveForm3CdAssessmentRequest) =>
    api<Form3CdAssessmentDto>('/api/taxaudit/assessments', { method: 'POST', body: JSON.stringify(req) }),
  updateAssessment: (id: string, req: SaveForm3CdAssessmentRequest) =>
    api<Form3CdAssessmentDto>(`/api/taxaudit/assessments/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  updateClause: (assessmentId: string, clauseId: string, req: UpdateForm3CdClauseRequest) =>
    api<Form3CdAssessmentDto>(`/api/taxaudit/assessments/${assessmentId}/clauses/${clauseId}`, { method: 'PUT', body: JSON.stringify(req) }),
  generateReport: (id: string) =>
    api<{ reportText: string }>(`/api/taxaudit/assessments/${id}/generate-report`, { method: 'POST' }),
  finalizeAssessment: (id: string, auditorObservations?: string) =>
    api<Form3CdAssessmentDto>(`/api/taxaudit/assessments/${id}/finalize`, { method: 'POST', body: JSON.stringify({ auditorObservations }) }),
  exportJson: (id: string, req: ExportForm3CdJsonRequest = {}) =>
    api<IncomeTaxJsonExportResult>(`/api/taxaudit/assessments/${id}/export-json`, { method: 'POST', body: JSON.stringify(req) }),
}

// -------------------------------------------------------------
// Sprint 32: Schedule III 11 Analytical Ratios & Disclosures
// -------------------------------------------------------------

export type Schedule3RatioItemDto = {
  id: string
  assessmentId: string
  ratioCode: string
  ratioName: string
  numeratorDescription: string
  denominatorDescription: string
  currentYearValue: number
  precedingYearValue: number
  variancePercent: number
  isVarianceSignificant: boolean
  varianceExplanation?: string | null
  isExplanationProvided: boolean
}

export type Schedule3AgeingItemDto = {
  id: string
  assessmentId: string
  scheduleType: string
  particularsCategory: string
  less6MonthsOr1Year: number
  oneToTwoYears: number
  twoToThreeYears: number
  moreThanThreeYears: number
  unbilledDues: number
  total: number
}

export type Schedule3AssessmentDto = {
  id: string
  clientId: string
  clientName?: string | null
  auditEngagementId?: string | null
  auditEngagementTitle?: string | null
  financialYear: string
  precedingFinancialYear: string
  accountingStandard: string
  roundingUnit: string

  totalIncomeCurrent: number
  totalIncomePreceding: number
  currentAssetsCurrent: number
  currentAssetsPreceding: number
  currentLiabilitiesCurrent: number
  currentLiabilitiesPreceding: number
  totalDebtCurrent: number
  totalDebtPreceding: number
  shareholdersEquityCurrent: number
  shareholdersEquityPreceding: number
  netProfitAfterTaxesCurrent: number
  netProfitAfterTaxesPreceding: number
  ebitCurrent: number
  ebitPreceding: number
  debtServiceCurrent: number
  debtServicePreceding: number
  costOfGoodsSoldCurrent: number
  costOfGoodsSoldPreceding: number
  averageInventoryCurrent: number
  averageInventoryPreceding: number
  revenueFromOperationsCurrent: number
  revenueFromOperationsPreceding: number
  averageTradeReceivablesCurrent: number
  averageTradeReceivablesPreceding: number
  netCreditPurchasesCurrent: number
  netCreditPurchasesPreceding: number
  averageTradePayablesCurrent: number
  averageTradePayablesPreceding: number
  capitalEmployedCurrent: number
  capitalEmployedPreceding: number
  incomeFromInvestmentsCurrent: number
  incomeFromInvestmentsPreceding: number
  averageInvestmentsCurrent: number
  averageInvestmentsPreceding: number

  isRoundingRuleCompliant: boolean
  roundingRuleRecommendation?: string | null
  significantVariancesCount: number
  missingExplanationsCount: number
  assessmentStatus: string
  auditorRemarks?: string | null
  generatedDisclosureNoteText?: string | null
  finalizedByUserId?: string | null
  finalizedByName?: string | null
  finalizedAt?: string | null
  createdAt: string
  updatedAt?: string | null
  ratios: Schedule3RatioItemDto[]
  ageingItems: Schedule3AgeingItemDto[]
}

export type SaveSchedule3AssessmentRequest = {
  clientId: string
  auditEngagementId?: string | null
  financialYear: string
  precedingFinancialYear: string
  accountingStandard: string
  roundingUnit: string

  totalIncomeCurrent: number
  totalIncomePreceding: number
  currentAssetsCurrent: number
  currentAssetsPreceding: number
  currentLiabilitiesCurrent: number
  currentLiabilitiesPreceding: number
  totalDebtCurrent: number
  totalDebtPreceding: number
  shareholdersEquityCurrent: number
  shareholdersEquityPreceding: number
  netProfitAfterTaxesCurrent: number
  netProfitAfterTaxesPreceding: number
  ebitCurrent: number
  ebitPreceding: number
  debtServiceCurrent: number
  debtServicePreceding: number
  costOfGoodsSoldCurrent: number
  costOfGoodsSoldPreceding: number
  averageInventoryCurrent: number
  averageInventoryPreceding: number
  revenueFromOperationsCurrent: number
  revenueFromOperationsPreceding: number
  averageTradeReceivablesCurrent: number
  averageTradeReceivablesPreceding: number
  netCreditPurchasesCurrent: number
  netCreditPurchasesPreceding: number
  averageTradePayablesCurrent: number
  averageTradePayablesPreceding: number
  capitalEmployedCurrent: number
  capitalEmployedPreceding: number
  incomeFromInvestmentsCurrent: number
  incomeFromInvestmentsPreceding: number
  averageInvestmentsCurrent: number
  averageInvestmentsPreceding: number
  auditorRemarks?: string | null
}

export type UpdateRatioExplanationRequest = {
  varianceExplanation?: string | null
}

export type UpdateAgeingItemRequest = {
  less6MonthsOr1Year: number
  oneToTwoYears: number
  twoToThreeYears: number
  moreThanThreeYears: number
  unbilledDues: number
}

export type Schedule3SummaryDto = {
  totalAssessments: number
  inReviewCount: number
  finalizedCount: number
  totalSignificantVariances: number
  totalMissingExplanations: number
  roundingCompliantCount: number
}

export const schedule3Api = {
  getSummary: () => api<Schedule3SummaryDto>('/api/schedule3/summary'),
  getAssessments: (clientId?: string, fy?: string, status?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (fy) p.set('fy', fy)
    if (status) p.set('status', status)
    const qs = p.toString()
    return api<Schedule3AssessmentDto[]>(`/api/schedule3/assessments${qs ? `?${qs}` : ''}`)
  },
  getAssessmentById: (id: string) => api<Schedule3AssessmentDto>(`/api/schedule3/assessments/${id}`),
  createAssessment: (req: SaveSchedule3AssessmentRequest) =>
    api<Schedule3AssessmentDto>('/api/schedule3/assessments', { method: 'POST', body: JSON.stringify(req) }),
  updateAssessment: (id: string, req: SaveSchedule3AssessmentRequest) =>
    api<Schedule3AssessmentDto>(`/api/schedule3/assessments/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  updateRatioExplanation: (assessmentId: string, ratioId: string, req: UpdateRatioExplanationRequest) =>
    api<Schedule3AssessmentDto>(`/api/schedule3/assessments/${assessmentId}/ratios/${ratioId}`, { method: 'PUT', body: JSON.stringify(req) }),
  updateAgeingItem: (assessmentId: string, ageingId: string, req: UpdateAgeingItemRequest) =>
    api<Schedule3AssessmentDto>(`/api/schedule3/assessments/${assessmentId}/ageing/${ageingId}`, { method: 'PUT', body: JSON.stringify(req) }),
  generateNote: (id: string) =>
    api<{ disclosureNoteText: string }>(`/api/schedule3/assessments/${id}/generate-note`, { method: 'POST' }),
  finalizeAssessment: (id: string, auditorRemarks?: string) =>
    api<Schedule3AssessmentDto>(`/api/schedule3/assessments/${id}/finalize`, { method: 'POST', body: JSON.stringify({ auditorRemarks }) }),
  getFinancialPackData: (id: string) =>
    api<Schedule3FinancialPackDto>(`/api/schedule3/assessments/${id}/financial-pack-data`),
}

export type Schedule3LineSnapshot = {
  shareCapital: number
  reservesAndSurplus: number
  longTermBorrowings: number
  deferredTaxLiabilities: number
  otherLongTermLiabilities: number
  longTermProvisions: number
  shortTermBorrowings: number
  tradePayablesMsme: number
  tradePayablesOthers: number
  otherCurrentLiabilities: number
  shortTermProvisions: number
  propertyPlantEquipment: number
  capitalWip: number
  nonCurrentInvestments: number
  deferredTaxAssets: number
  longTermLoansAndAdvances: number
  otherNonCurrentAssets: number
  currentInvestments: number
  inventories: number
  tradeReceivables: number
  cashAndBank: number
  shortTermLoansAndAdvances: number
  otherCurrentAssets: number
  revenueFromOperations: number
  otherIncome: number
  costOfMaterialsConsumed: number
  purchasesOfStockInTrade: number
  changesInInventories: number
  employeeBenefitsExpense: number
  financeCosts: number
  depreciationAndAmortization: number
  otherExpenses: number
  taxExpense: number
}

export type Schedule3FinancialPackDto = {
  assessmentId: string
  clientId: string
  clientName: string
  cin?: string | null
  pan?: string | null
  financialYear: string
  precedingFinancialYear: string
  accountingStandard: string
  roundingUnit: string
  derivedFromTrialBalance: boolean
  sourceNote: string
  currentYear: Schedule3LineSnapshot
  precedingYear: Schedule3LineSnapshot
}

export type BranchAuditOfficeDto = {
  id: string
  engagementId: string
  branchCode: string
  branchName: string
  branchLocation: string
  isForeignBranch: boolean
  auditorFirmName: string
  auditorFirmRegistrationNumber: string
  auditorName: string
  auditorMembershipNumber: string
  auditorEmail: string
  auditorPhone?: string | null
  hasActiveToken: boolean
  tokenExpiresAt?: string | null
  lastSubmittedAt?: string | null
  totalAssets: number
  totalLiabilities: number
  totalRevenue: number
  totalExpenses: number
  netProfit: number
  branchReportType: string
  hasQualifications: boolean
  qualificationsSummary?: string | null
  branchAuditReportRef?: string | null
  accountingPoliciesConsistent: boolean
  relatedPartyTransactionsDisclosed: boolean
  contingentLiabilitiesReported: boolean
  subsequentEventsReported: boolean
  fraudOrIrregularitiesReported: boolean
  internalControlsCommensurate: boolean
  caroApplicableToBranch: boolean
  caroReportSummary?: string | null
  status: string
  principalAuditorReviewNotes?: string | null
  reviewedByUserId?: string | null
  reviewedByUserName?: string | null
  reviewedAt?: string | null
  createdAt: string
  updatedAt?: string | null
}

export type BranchAuditEngagementDto = {
  id: string
  clientId: string
  clientName?: string | null
  clientPan?: string | null
  auditEngagementId?: string | null
  auditEngagementTitle?: string | null
  financialYear: string
  title: string
  headOfficeAssets: number
  headOfficeLiabilities: number
  headOfficeRevenue: number
  headOfficeExpenses: number
  headOfficeNetProfit: number
  totalConsolidatedAssets: number
  totalConsolidatedLiabilities: number
  totalConsolidatedRevenue: number
  totalConsolidatedExpenses: number
  totalConsolidatedNetProfit: number
  branchesAuditedCount: number
  branchAuditorsCount: number
  totalBranchAssets: number
  branchAssetsPercentage: number
  totalBranchRevenue: number
  branchRevenuePercentage: number
  totalBranchNetProfit: number
  branchNetProfitPercentage: number
  consolidationStatus: string
  branchQualificationsCount: number
  principalAuditorNotes?: string | null
  generatedSa600ReportText?: string | null
  finalizedByUserId?: string | null
  finalizedByUserName?: string | null
  finalizedAt?: string | null
  createdAt: string
  updatedAt?: string | null
  branches: BranchAuditOfficeDto[]
}

export type SaveBranchEngagementRequest = {
  clientId: string
  auditEngagementId?: string | null
  financialYear: string
  title: string
  headOfficeAssets: number
  headOfficeLiabilities: number
  headOfficeRevenue: number
  headOfficeExpenses: number
  headOfficeNetProfit: number
  principalAuditorNotes?: string | null
}

export type SaveBranchOfficeRequest = {
  branchCode: string
  branchName: string
  branchLocation: string
  isForeignBranch: boolean
  auditorFirmName: string
  auditorFirmRegistrationNumber: string
  auditorName: string
  auditorMembershipNumber: string
  auditorEmail: string
  auditorPhone?: string | null
  totalAssets: number
  totalLiabilities: number
  totalRevenue: number
  totalExpenses: number
  netProfit: number
  branchReportType: string
  hasQualifications: boolean
  qualificationsSummary?: string | null
  branchAuditReportRef?: string | null
  accountingPoliciesConsistent: boolean
  relatedPartyTransactionsDisclosed: boolean
  contingentLiabilitiesReported: boolean
  subsequentEventsReported: boolean
  fraudOrIrregularitiesReported: boolean
  internalControlsCommensurate: boolean
  caroApplicableToBranch: boolean
  caroReportSummary?: string | null
}

export type SubmitBranchReturnsRequest = {
  token: string
  totalAssets: number
  totalLiabilities: number
  totalRevenue: number
  totalExpenses: number
  netProfit: number
  branchReportType: string
  hasQualifications: boolean
  qualificationsSummary?: string | null
  branchAuditReportRef?: string | null
  accountingPoliciesConsistent: boolean
  relatedPartyTransactionsDisclosed: boolean
  contingentLiabilitiesReported: boolean
  subsequentEventsReported: boolean
  fraudOrIrregularitiesReported: boolean
  internalControlsCommensurate: boolean
  caroApplicableToBranch: boolean
  caroReportSummary?: string | null
}

export type ReviewBranchOfficeRequest = {
  decision: string
  reviewNotes?: string | null
}

export type GenerateTokenResponse = {
  branchId: string
  rawToken: string
  expiresAt: string
  portalUrl: string
}

export type BranchAuditSummaryDto = {
  totalEngagements: number
  consolidatedCount: number
  finalizedCount: number
  totalBranches: number
  branchesSubmitted: number
  branchesAccepted: number
  totalBranchQualifications: number
  totalBranchAssetsAudited: number
  averageBranchAssetsPercentage: number
}

export const branchAuditApi = {
  getSummary: () => api<BranchAuditSummaryDto>('/api/branchaudit/summary'),
  getEngagements: (clientId?: string, fy?: string, status?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (fy) p.set('fy', fy)
    if (status) p.set('status', status)
    const qs = p.toString()
    return api<BranchAuditEngagementDto[]>(`/api/branchaudit/engagements${qs ? `?${qs}` : ''}`)
  },
  getEngagementById: (id: string) => api<BranchAuditEngagementDto>(`/api/branchaudit/engagements/${id}`),
  createEngagement: (req: SaveBranchEngagementRequest) =>
    api<BranchAuditEngagementDto>('/api/branchaudit/engagements', { method: 'POST', body: JSON.stringify(req) }),
  updateEngagement: (id: string, req: SaveBranchEngagementRequest) =>
    api<BranchAuditEngagementDto>(`/api/branchaudit/engagements/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  deleteEngagement: (id: string) =>
    api<void>(`/api/branchaudit/engagements/${id}`, { method: 'DELETE' }),
  addBranch: (engagementId: string, req: SaveBranchOfficeRequest) =>
    api<BranchAuditOfficeDto>(`/api/branchaudit/engagements/${engagementId}/branches`, { method: 'POST', body: JSON.stringify(req) }),
  updateBranch: (engagementId: string, branchId: string, req: SaveBranchOfficeRequest) =>
    api<BranchAuditOfficeDto>(`/api/branchaudit/engagements/${engagementId}/branches/${branchId}`, { method: 'PUT', body: JSON.stringify(req) }),
  deleteBranch: (engagementId: string, branchId: string) =>
    api<void>(`/api/branchaudit/engagements/${engagementId}/branches/${branchId}`, { method: 'DELETE' }),
  generateToken: (engagementId: string, branchId: string) =>
    api<GenerateTokenResponse>(`/api/branchaudit/engagements/${engagementId}/branches/${branchId}/generate-token`, { method: 'POST' }),
  getPortalBranchInfo: (token: string) =>
    api<BranchAuditOfficeDto>(`/api/branchaudit/portal/branch?token=${encodeURIComponent(token)}`),
  submitBranchReturns: (req: SubmitBranchReturnsRequest) =>
    api<BranchAuditOfficeDto>('/api/branchaudit/portal/submit', { method: 'POST', body: JSON.stringify(req) }),
  reviewBranch: (engagementId: string, branchId: string, req: ReviewBranchOfficeRequest) =>
    api<BranchAuditOfficeDto>(`/api/branchaudit/engagements/${engagementId}/branches/${branchId}/review`, { method: 'POST', body: JSON.stringify(req) }),
  consolidateEngagement: (engagementId: string) =>
    api<BranchAuditEngagementDto>(`/api/branchaudit/engagements/${engagementId}/consolidate`, { method: 'POST' }),
  finalizeEngagement: (engagementId: string) =>
    api<BranchAuditEngagementDto>(`/api/branchaudit/engagements/${engagementId}/finalize`, { method: 'POST' })
}

export type InternalControlDeficiencyDto = {
  id: string
  committeeEngagementId: string
  deficiencyCode: string
  title: string
  processArea: string
  deficiencyType: string
  severity: string
  description: string
  potentialFinancialEffect: string
  estimatedRiskAmount?: number | null
  auditorRecommendation: string
  managementResponse?: string | null
  remediationTargetDate?: string | null
  status: string
  createdAt: string
  updatedAt?: string | null
}

export type SignificantAuditMatterDto = {
  id: string
  committeeEngagementId: string
  matterCode: string
  subject: string
  category: string
  details: string
  auditorAssessment: string
  auditCommitteeFeedback?: string | null
  createdAt: string
  updatedAt?: string | null
}

export type UncorrectedMisstatementDto = {
  id: string
  committeeEngagementId: string
  accountDescription: string
  misstatementAmount: number
  nature: string
  isMaterial: boolean
  managementJustificationForNonAdjustment?: string | null
  createdAt: string
  updatedAt?: string | null
}

export type AuditCommitteeEngagementDto = {
  id: string
  clientId: string
  clientName?: string | null
  clientPan?: string | null
  auditEngagementId?: string | null
  auditEngagementTitle?: string | null
  financialYear: string
  title: string
  meetingType: string
  meetingDate?: string | null
  meetingLocation?: string | null
  committeeChairName: string
  leadPartnerName: string
  status: string
  meetingMinutes?: string | null
  generatedGovernancePackText?: string | null
  generatedSa265LetterText?: string | null
  signedOffByUserId?: string | null
  signedOffByUserName?: string | null
  signedOffAt?: string | null
  createdAt: string
  updatedAt?: string | null
  totalDeficienciesCount: number
  significantDeficienciesCount: number
  totalEstimatedRiskAmount: number
  significantMattersCount: number
  uncorrectedMisstatementsCount: number
  totalUncorrectedMisstatementAmount: number
  deficiencies: InternalControlDeficiencyDto[]
  significantMatters: SignificantAuditMatterDto[]
  uncorrectedMisstatements: UncorrectedMisstatementDto[]
}

export type SaveCommitteeEngagementRequest = {
  clientId: string
  auditEngagementId?: string | null
  financialYear: string
  title: string
  meetingType: string
  meetingDate?: string | null
  meetingLocation?: string | null
  committeeChairName: string
  leadPartnerName: string
  meetingMinutes?: string | null
}

export type SaveDeficiencyRequest = {
  deficiencyCode: string
  title: string
  processArea: string
  deficiencyType: string
  severity: string
  description: string
  potentialFinancialEffect: string
  estimatedRiskAmount?: number | null
  auditorRecommendation: string
  managementResponse?: string | null
  remediationTargetDate?: string | null
  status: string
}

export type SaveSignificantMatterRequest = {
  matterCode: string
  subject: string
  category: string
  details: string
  auditorAssessment: string
  auditCommitteeFeedback?: string | null
}

export type SaveUncorrectedMisstatementRequest = {
  accountDescription: string
  misstatementAmount: number
  nature: string
  isMaterial: boolean
  managementJustificationForNonAdjustment?: string | null
}

export type SignOffCommitteeEngagementRequest = {
  minutes?: string | null
}

export type AuditCommitteeSummaryDto = {
  totalEngagements: number
  packGeneratedCount: number
  signedOffCount: number
  totalDeficiencies: number
  totalSignificantDeficiencies: number
  totalEstimatedRiskAmount: number
  totalSignificantMatters: number
  totalUncorrectedMisstatements: number
  totalUncorrectedMisstatementValue: number
}

export const auditCommitteeApi = {
  getSummary: () => api<AuditCommitteeSummaryDto>('/api/auditcommittee/summary'),
  getEngagements: (clientId?: string, fy?: string, status?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (fy) p.set('fy', fy)
    if (status) p.set('status', status)
    const qs = p.toString()
    return api<AuditCommitteeEngagementDto[]>(`/api/auditcommittee/engagements${qs ? `?${qs}` : ''}`)
  },
  getEngagementById: (id: string) => api<AuditCommitteeEngagementDto>(`/api/auditcommittee/engagements/${id}`),
  createEngagement: (req: SaveCommitteeEngagementRequest) =>
    api<AuditCommitteeEngagementDto>('/api/auditcommittee/engagements', { method: 'POST', body: JSON.stringify(req) }),
  updateEngagement: (id: string, req: SaveCommitteeEngagementRequest) =>
    api<AuditCommitteeEngagementDto>(`/api/auditcommittee/engagements/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  deleteEngagement: (id: string) =>
    api<void>(`/api/auditcommittee/engagements/${id}`, { method: 'DELETE' }),
  addDeficiency: (engagementId: string, req: SaveDeficiencyRequest) =>
    api<InternalControlDeficiencyDto>(`/api/auditcommittee/engagements/${engagementId}/deficiencies`, { method: 'POST', body: JSON.stringify(req) }),
  updateDeficiency: (engagementId: string, deficiencyId: string, req: SaveDeficiencyRequest) =>
    api<InternalControlDeficiencyDto>(`/api/auditcommittee/engagements/${engagementId}/deficiencies/${deficiencyId}`, { method: 'PUT', body: JSON.stringify(req) }),
  deleteDeficiency: (engagementId: string, deficiencyId: string) =>
    api<void>(`/api/auditcommittee/engagements/${engagementId}/deficiencies/${deficiencyId}`, { method: 'DELETE' }),
  addMatter: (engagementId: string, req: SaveSignificantMatterRequest) =>
    api<SignificantAuditMatterDto>(`/api/auditcommittee/engagements/${engagementId}/matters`, { method: 'POST', body: JSON.stringify(req) }),
  updateMatter: (engagementId: string, matterId: string, req: SaveSignificantMatterRequest) =>
    api<SignificantAuditMatterDto>(`/api/auditcommittee/engagements/${engagementId}/matters/${matterId}`, { method: 'PUT', body: JSON.stringify(req) }),
  deleteMatter: (engagementId: string, matterId: string) =>
    api<void>(`/api/auditcommittee/engagements/${engagementId}/matters/${matterId}`, { method: 'DELETE' }),
  addMisstatement: (engagementId: string, req: SaveUncorrectedMisstatementRequest) =>
    api<UncorrectedMisstatementDto>(`/api/auditcommittee/engagements/${engagementId}/misstatements`, { method: 'POST', body: JSON.stringify(req) }),
  updateMisstatement: (engagementId: string, misstatementId: string, req: SaveUncorrectedMisstatementRequest) =>
    api<UncorrectedMisstatementDto>(`/api/auditcommittee/engagements/${engagementId}/misstatements/${misstatementId}`, { method: 'PUT', body: JSON.stringify(req) }),
  deleteMisstatement: (engagementId: string, misstatementId: string) =>
    api<void>(`/api/auditcommittee/engagements/${engagementId}/misstatements/${misstatementId}`, { method: 'DELETE' }),
  generatePack: (engagementId: string) =>
    api<AuditCommitteeEngagementDto>(`/api/auditcommittee/engagements/${engagementId}/generate-pack`, { method: 'POST' }),
  signOff: (engagementId: string, req: SignOffCommitteeEngagementRequest) =>
    api<AuditCommitteeEngagementDto>(`/api/auditcommittee/engagements/${engagementId}/signoff`, { method: 'POST', body: JSON.stringify(req) })
}


// -------------------------------------------------------------
// Sprint 37: Internal Audit Risk & Control Matrix (RCM) & IFC Testing Desk
// -------------------------------------------------------------

export interface InternalAuditEngagementDto {
  id: string
  clientId: string
  clientName?: string | null
  financialYear: string
  auditPeriod: string
  title: string
  engagementLeadName: string
  auditScopeDescription: string
  status: string
  reportDate?: string | null
  healthScorePercentage: number
  totalControls: number
  effectiveControls: number
  totalFindings: number
  criticalFindings: number
  generatedReportText?: string | null
  createdAt: string
  updatedAt?: string | null
}

export interface RcmControlItemDto {
  id: string
  engagementId: string
  controlCode: string
  processCycle: string
  subProcess: string
  riskDescription: string
  riskCategory: string
  inherentRiskRating: string
  controlActivity: string
  controlNature: string
  controlFrequency: string
  controlType: string
  controlOwner: string
  assertions: string
  walkthroughPerformed: boolean
  walkthroughDate?: string | null
  walkthroughReference: string
  designEffectiveness: string
  designNotes: string
  testingMethod: string
  sampleSize: number
  exceptionsCount: number
  operatingEffectiveness: string
  testingNotes: string
  testedAt?: string | null
  testedBy: string
  residualRiskRating: string
  hasFinding: boolean
  createdAt: string
  updatedAt?: string | null
}

export interface InternalAuditFindingDto {
  id: string
  engagementId: string
  controlItemId?: string | null
  controlCode: string
  findingReference: string
  title: string
  processCycle: string
  severity: string
  detailedObservation: string
  rootCause: string
  estimatedRiskAmount?: number | null
  ifcClassification: string
  auditorRecommendation: string
  managementActionPlan: string
  actionOwner: string
  targetCompletionDate?: string | null
  implementationStatus: string
  createdAt: string
  updatedAt?: string | null
}

export interface InternalAuditSummaryDto {
  totalEngagements: number
  totalControlsTested: number
  overallHealthScore: number
  totalDeficiencies: number
  criticalDeficiencies: number
  materialWeaknesses: number
  totalFinancialExposure: number
  openActionsCount: number
}

export interface SaveInternalAuditEngagementRequest {
  clientId: string
  financialYear: string
  auditPeriod: string
  title: string
  engagementLeadName?: string | null
  auditScopeDescription?: string | null
  status?: string | null
}

export interface SaveRcmControlItemRequest {
  controlCode: string
  processCycle: string
  subProcess: string
  riskDescription: string
  riskCategory?: string | null
  inherentRiskRating: string
  controlActivity: string
  controlNature?: string | null
  controlFrequency?: string | null
  controlType?: string | null
  controlOwner?: string | null
  assertions?: string | null
  walkthroughPerformed: boolean
  walkthroughDate?: string | null
  walkthroughReference?: string | null
  designEffectiveness: string
  designNotes?: string | null
  testingMethod: string
  sampleSize: number
  exceptionsCount: number
  operatingEffectiveness: string
  testingNotes?: string | null
  testedAt?: string | null
  testedBy?: string | null
}

export interface SaveInternalAuditFindingRequest {
  controlItemId?: string | null
  controlCode?: string | null
  findingReference?: string | null
  title: string
  processCycle: string
  severity: string
  detailedObservation: string
  rootCause?: string | null
  estimatedRiskAmount?: number | null
  ifcClassification: string
  auditorRecommendation: string
  managementActionPlan?: string | null
  actionOwner?: string | null
  targetCompletionDate?: string | null
  implementationStatus?: string | null
}

export interface UpdateFindingStatusRequest {
  implementationStatus: string
  managementActionPlan?: string | null
  targetCompletionDate?: string | null
}

export const internalAuditApi = {
  getSummary: (clientId?: string, financialYear?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.set('clientId', clientId)
    if (financialYear) params.set('financialYear', financialYear)
    const qs = params.toString()
    return api<InternalAuditSummaryDto>(`/api/internal-audit/summary${qs ? `?${qs}` : ''}`)
  },
  listEngagements: (clientId?: string, financialYear?: string, status?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.set('clientId', clientId)
    if (financialYear) params.set('financialYear', financialYear)
    if (status) params.set('status', status)
    const qs = params.toString()
    return api<InternalAuditEngagementDto[]>(`/api/internal-audit/engagements${qs ? `?${qs}` : ''}`)
  },
  getEngagement: (id: string) =>
    api<InternalAuditEngagementDto>(`/api/internal-audit/engagements/${id}`),
  createEngagement: (req: SaveInternalAuditEngagementRequest, populateStandardRcm: boolean = false) =>
    api<InternalAuditEngagementDto>(`/api/internal-audit/engagements?populateStandardRcm=${populateStandardRcm}`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),
  updateEngagement: (id: string, req: SaveInternalAuditEngagementRequest) =>
    api<InternalAuditEngagementDto>(`/api/internal-audit/engagements/${id}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),
  deleteEngagement: (id: string) =>
    api<void>(`/api/internal-audit/engagements/${id}`, { method: 'DELETE' }),
  listControls: (engagementId: string, processCycle?: string) => {
    const params = new URLSearchParams()
    if (processCycle && processCycle !== 'All') params.set('processCycle', processCycle)
    const qs = params.toString()
    return api<RcmControlItemDto[]>(`/api/internal-audit/engagements/${engagementId}/controls${qs ? `?${qs}` : ''}`)
  },
  createControl: (engagementId: string, req: SaveRcmControlItemRequest) =>
    api<RcmControlItemDto>(`/api/internal-audit/engagements/${engagementId}/controls`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),
  updateControl: (engagementId: string, controlId: string, req: SaveRcmControlItemRequest) =>
    api<RcmControlItemDto>(`/api/internal-audit/engagements/${engagementId}/controls/${controlId}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),
  deleteControl: (engagementId: string, controlId: string) =>
    api<void>(`/api/internal-audit/engagements/${engagementId}/controls/${controlId}`, { method: 'DELETE' }),
  listFindings: (engagementId: string, severity?: string, status?: string) => {
    const params = new URLSearchParams()
    if (severity && severity !== 'All') params.set('severity', severity)
    if (status && status !== 'All') params.set('status', status)
    const qs = params.toString()
    return api<InternalAuditFindingDto[]>(`/api/internal-audit/engagements/${engagementId}/findings${qs ? `?${qs}` : ''}`)
  },
  createFinding: (engagementId: string, req: SaveInternalAuditFindingRequest) =>
    api<InternalAuditFindingDto>(`/api/internal-audit/engagements/${engagementId}/findings`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),
  updateFinding: (engagementId: string, findingId: string, req: SaveInternalAuditFindingRequest) =>
    api<InternalAuditFindingDto>(`/api/internal-audit/engagements/${engagementId}/findings/${findingId}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),
  updateFindingStatus: (engagementId: string, findingId: string, req: UpdateFindingStatusRequest) =>
    api<InternalAuditFindingDto>(`/api/internal-audit/engagements/${engagementId}/findings/${findingId}/status`, {
      method: 'PATCH',
      body: JSON.stringify(req),
    }),
  deleteFinding: (engagementId: string, findingId: string) =>
    api<void>(`/api/internal-audit/engagements/${engagementId}/findings/${findingId}`, { method: 'DELETE' }),
  generateReport: (engagementId: string) =>
    api<InternalAuditEngagementDto>(`/api/internal-audit/engagements/${engagementId}/generate-report`, {
      method: 'POST',
    }),
}


// -----------------------------------------------------------------------------
// ICAI AQMM v1.0 (Audit Quality Maturity Model) Desk
// -----------------------------------------------------------------------------
export type AqmmScoringCriterion = {
  points: number
  label: string
  description: string
}

export type AqmmAssessmentSummaryDto = {
  id: string
  financialYear: string
  status: string
  totalScore: number
  maxPossibleScore: number
  overallPercentage: number
  maturityLevel: string
  sectionAScore: number
  sectionBScore: number
  sectionCScore: number
  sectionAPercentage: number
  sectionBPercentage: number
  sectionCPercentage: number
  level2Gap: number
  level3Gap: number
  leadPartnerName?: string | null
  partnerMembershipNo?: string | null
  firmRegistrationNo?: string | null
  udin?: string | null
  certifiedAt?: string | null
  totalQuestionsCount: number
  answeredQuestionsCount: number
}

export type AqmmQuestionResponseDto = {
  responseId?: string | null
  questionCode: string
  section: string
  title: string
  description: string
  maxPoints: number
  awardedPoints: number
  criteria: AqmmScoringCriterion[]
  partnerRemarks?: string | null
  evidenceReference?: string | null
  isAutoEvaluated: boolean
  autoEvaluationKey?: string | null
}

export type UpdateAqmmResponseRequest = {
  questionCode: string
  awardedPoints: number
  partnerRemarks?: string | null
  evidenceReference?: string | null
}

export type CertifyAqmmAssessmentRequest = {
  leadPartnerName: string
  partnerMembershipNo: string
  firmRegistrationNo: string
  udin: string
}

export type AqmmRecommendationDto = {
  questionCode: string
  title: string
  section: string
  currentPoints: number
  maxPoints: number
  potentialGain: number
  remedialAction: string
  priority: string
}

export type AqmmGapAnalysisDto = {
  currentScore: number
  currentLevel: string
  pointsNeededForLevel2: number
  pointsNeededForLevel3: number
  topRecommendations: AqmmRecommendationDto[]
}

export type AutoScoreResultDto = {
  totalScoreBefore: number
  totalScoreAfter: number
  autoScoredCount: number
  maturityLevel: string
  message: string
}

export const aqmmApi = {
  getCurrent: (fy?: string) => api<AqmmAssessmentSummaryDto>(`/api/aqmm/current${fy ? `?fy=${encodeURIComponent(fy)}` : ''}`),
  getQuestions: (fy?: string) => api<AqmmQuestionResponseDto[]>(`/api/aqmm/questions${fy ? `?fy=${encodeURIComponent(fy)}` : ''}`),
  updateResponse: (req: UpdateAqmmResponseRequest, fy?: string) =>
    api<AqmmAssessmentSummaryDto>(`/api/aqmm/responses${fy ? `?fy=${encodeURIComponent(fy)}` : ''}`, { method: 'POST', body: JSON.stringify(req) }),
  autoScore: (fy?: string) =>
    api<AutoScoreResultDto>(`/api/aqmm/auto-score${fy ? `?fy=${encodeURIComponent(fy)}` : ''}`, { method: 'POST' }),
  getGapAnalysis: (fy?: string) => api<AqmmGapAnalysisDto>(`/api/aqmm/gap-analysis${fy ? `?fy=${encodeURIComponent(fy)}` : ''}`),
  certify: (req: CertifyAqmmAssessmentRequest, fy?: string) =>
    api<AqmmAssessmentSummaryDto>(`/api/aqmm/certify${fy ? `?fy=${encodeURIComponent(fy)}` : ''}`, { method: 'POST', body: JSON.stringify(req) }),
  getDossierHtml: (fy?: string) =>
    apiText(`/api/aqmm/dossier${fy ? `?fy=${encodeURIComponent(fy)}` : ''}`),
}

// -----------------------------------------------------------------------------
// SPRINT 60: SEBI BRSR CORE & COMPANIES ACT SEC 135 CSR AUDIT ENGINE
// -----------------------------------------------------------------------------

export type ScheduleViiCategory =
  | 'EradicatingHungerPovertyAndMalnutrition'
  | 'PromotingEducationAndSkillDevelopment'
  | 'GenderEqualityAndWomenEmpowerment'
  | 'EnvironmentalSustainabilityAndAnimalWelfare'
  | 'ProtectionOfNationalHeritageArtAndCulture'
  | 'MeasuresForArmedForcesVeteransAndWarWidows'
  | 'RuralAndNationallyRecognisedSports'
  | 'PrimeMinisterNationalReliefFundOrPmCares'
  | 'TechnologyIncubatorsAndResearchInstitutions'
  | 'RuralDevelopmentProjects'
  | 'SlumAreaDevelopment'
  | 'DisasterManagementAndRelief'

export type CsrProjectNature = 'OngoingProject' | 'OtherThanOngoingProject'

export type CsrComplianceStatus =
  | 'Draft'
  | 'InReview'
  | 'FullyCompliant'
  | 'UnspentTransferredToEscrow'
  | 'ExcessSpentCarriedForward'
  | 'NonCompliantDefault'
  | 'Certified'

export interface CsrAssessmentDto {
  id: string
  clientId: string
  clientName: string
  clientPan: string
  financialYear: string
  netWorth: number
  turnover: number
  netProfitPreviousYear: number
  isCsrApplicable: boolean
  applicabilityCriterion: string
  averageNetProfit: number
  mandatoryCsrObligation2Pct: number
  netCsrObligationForCurrentFy: number
  totalActualCsrSpent: number
  unspentOngoingProjects: number
  unspentOtherProjects: number
  excessSpentCarriedForward: number
  caroQualificationRequired: boolean
  caroClauseXxARemark: string
  caroClauseXxBRemark: string
  status: CsrComplianceStatus
  certifiedByName?: string
  certifiedMembershipNo?: string
  certifiedAt?: string
  udin?: string
  projectsCount: number
  createdAt: string
}

export interface CsrAssessmentDetailDto {
  id: string
  clientId: string
  clientName: string
  clientPan: string
  financialYear: string
  netWorth: number
  turnover: number
  netProfitPreviousYear: number
  isCsrApplicable: boolean
  applicabilityCriterion: string
  netProfitFyMinus1: number
  netProfitFyMinus2: number
  netProfitFyMinus3: number
  averageNetProfit: number
  mandatoryCsrObligation2Pct: number
  setOffAvailableFromPriorYears: number
  netCsrObligationForCurrentFy: number
  totalActualCsrSpent: number
  totalSpentOngoingProjects: number
  totalSpentOtherProjects: number
  administrativeOverheadsSpent: number
  impactAssessmentSpent: number
  unspentOngoingProjects: number
  unspentOtherProjects: number
  unspentOngoingTransferDate?: string
  scheduleViiFundTransferDate?: string
  excessSpentCarriedForward: number
  caroClauseXxARemark: string
  caroClauseXxBRemark: string
  caroQualificationRequired: boolean
  status: CsrComplianceStatus
  certifiedByName?: string
  certifiedMembershipNo?: string
  certifiedAt?: string
  udin?: string
  projects: CsrProjectItemDto[]
  createdAt: string
}

export interface CsrProjectItemDto {
  id: string
  csrAssessmentId: string
  projectTitle: string
  scheduleViiCategory: ScheduleViiCategory
  nature: CsrProjectNature
  stateOrDistrict: string
  isAspirationalDistrict: boolean
  totalProjectOutlay: number
  allocatedBudget: number
  actualSpent: number
  unspentAmount: number
  implementationMode: string
  implementingAgencyName?: string
  implementingAgencyCsr1Number?: string
  projectStatus: string
  createdAt: string
}

export interface BrsrCoreReportDto {
  id: string
  clientId: string
  clientName: string
  financialYear: string
  turnoverInCrores: number
  dieselConsumedLitres: number
  naturalGasConsumedSm3: number
  gridElectricityPurchasedMwh: number
  scope1DirectEmissionsMtCo2e: number
  scope2IndirectEmissionsMtCo2e: number
  totalScope1And2MtCo2e: number
  ghgIntensityPerCroreTurnover: number
  totalWaterWithdrawalKl: number
  totalWaterConsumptionKl: number
  waterIntensityPerCroreTurnover: number
  operatesZeroLiquidDischarge: boolean
  totalEnergyConsumptionGj: number
  energyIntensityPerCroreTurnover: number
  renewableEnergySharePct: number
  lostTimeInjuryFrequencyRateLtifr: number
  fatalitiesCount: number
  poshComplaintsReceived: number
  poshComplaintsResolved: number
  medianRemunerationLakhs: number
  totalPermanentEmployees: number
  femaleEmployeesCount: number
  femaleEmployeesPct: number
  totalBoardDirectors: number
  femaleBoardDirectors: number
  femaleBoardPct: number
  totalKmpCount: number
  femaleKmpCount: number
  femaleKmpPct: number
  overallBrsrCoreScore: number
  assuranceType: string
  assuranceAuditorName?: string
  assuranceAuditorMembershipNo?: string
  assuranceUdin?: string
  assuranceCertifiedAt?: string
  createdAt: string
}

export interface SaveCsrAssessmentRequest {
  id?: string
  clientId: string
  financialYear: string
  netWorth: number
  turnover: number
  netProfitPreviousYear: number
  netProfitFyMinus1: number
  netProfitFyMinus2: number
  netProfitFyMinus3: number
  setOffAvailableFromPriorYears: number
  administrativeOverheadsSpent: number
  impactAssessmentSpent: number
  unspentOngoingTransferDate?: string
  scheduleViiFundTransferDate?: string
}

export interface SaveCsrProjectRequest {
  id?: string
  csrAssessmentId: string
  projectTitle: string
  scheduleViiCategory: ScheduleViiCategory
  nature: CsrProjectNature
  stateOrDistrict: string
  isAspirationalDistrict: boolean
  totalProjectOutlay: number
  allocatedBudget: number
  actualSpent: number
  implementationMode: string
  implementingAgencyName?: string
  implementingAgencyCsr1Number?: string
  projectStatus: string
}

export interface SaveBrsrReportRequest {
  id?: string
  clientId: string
  financialYear: string
  turnoverInCrores: number
  dieselConsumedLitres: number
  naturalGasConsumedSm3: number
  gridElectricityPurchasedMwh: number
  totalWaterWithdrawalKl: number
  totalWaterConsumptionKl: number
  operatesZeroLiquidDischarge: boolean
  totalEnergyConsumptionGj: number
  renewableEnergySharePct: number
  lostTimeInjuryFrequencyRateLtifr: number
  fatalitiesCount: number
  poshComplaintsReceived: number
  poshComplaintsResolved: number
  medianRemunerationLakhs: number
  totalPermanentEmployees: number
  femaleEmployeesCount: number
  totalBoardDirectors: number
  femaleBoardDirectors: number
  totalKmpCount: number
  femaleKmpCount: number
  assuranceType: string
}

export interface CertifyCsrRequest {
  auditorName: string
  membershipNo: string
  udin: string
}

export interface CertifyBrsrRequest {
  auditorName: string
  membershipNo: string
  udin: string
  assuranceType: string
}

export interface CalculateCsrObligationRequest {
  netWorth: number
  turnover: number
  netProfitPreviousYear: number
  netProfitFyMinus1: number
  netProfitFyMinus2: number
  netProfitFyMinus3: number
  setOffAvailableFromPriorYears: number
  totalSpentOngoing: number
  totalSpentOther: number
  ongoingTransferDate?: string
  scheduleViiTransferDate?: string
}

export interface CsrObligationCalculationDto {
  isApplicable: boolean
  applicabilityReason: string
  averageNetProfit: number
  mandatoryCsrObligation2Pct: number
  netCsrObligationCurrentFy: number
  totalSpent: number
  unspentOngoing: number
  unspentOther: number
  excessCarriedForward: number
  caroQualificationRequired: boolean
  caroClauseXxARemark: string
  caroClauseXxBRemark: string
}

export const esgCsrApi = {
  getAssessments: (clientId?: string) =>
    api<CsrAssessmentDto[]>(`/api/esg-csr/assessments${clientId ? `?clientId=${clientId}` : ''}`),
  getAssessment: (id: string) =>
    api<CsrAssessmentDetailDto>(`/api/esg-csr/assessments/${id}`),
  saveAssessment: (req: SaveCsrAssessmentRequest) =>
    api<CsrAssessmentDetailDto>('/api/esg-csr/assessments', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  deleteAssessment: (id: string) =>
    api<void>(`/api/esg-csr/assessments/${id}`, {
      method: 'DELETE'
    }),
  saveProject: (req: SaveCsrProjectRequest) =>
    api<CsrProjectItemDto>('/api/esg-csr/projects', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  deleteProject: (id: string) =>
    api<void>(`/api/esg-csr/projects/${id}`, {
      method: 'DELETE'
    }),
  getBrsrReports: (clientId?: string) =>
    api<BrsrCoreReportDto[]>(`/api/esg-csr/brsr${clientId ? `?clientId=${clientId}` : ''}`),
  getBrsrReport: (id: string) =>
    api<BrsrCoreReportDto>(`/api/esg-csr/brsr/${id}`),
  getBrsrReportByClientAndYear: (clientId: string, financialYear: string) =>
    api<BrsrCoreReportDto>(`/api/esg-csr/brsr/client/${clientId}/${financialYear}`),
  saveBrsrReport: (req: SaveBrsrReportRequest) =>
    api<BrsrCoreReportDto>('/api/esg-csr/brsr', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  deleteBrsrReport: (id: string) =>
    api<void>(`/api/esg-csr/brsr/${id}`, {
      method: 'DELETE'
    }),
  certifyCsr: (id: string, req: CertifyCsrRequest) =>
    api<CsrAssessmentDetailDto>(`/api/esg-csr/assessments/${id}/certify`, {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  certifyBrsr: (id: string, req: CertifyBrsrRequest) =>
    api<BrsrCoreReportDto>(`/api/esg-csr/brsr/${id}/certify`, {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  getDossierHtmlUrl: (id: string) => `/api/esg-csr/brsr/${id}/dossier`,
  calculateObligation: (req: CalculateCsrObligationRequest) =>
    api<CsrObligationCalculationDto>('/api/esg-csr/calculate-obligation', {
      method: 'POST',
      body: JSON.stringify(req)
    })
}

// -----------------------------------------------------------------------------
// SPRINT 61: IBC 2016 INSOLVENCY & CIRP STATUTORY DESK
// -----------------------------------------------------------------------------

export type CirpStage =
  | 'AdmissionAndMoratorium'
  | 'PublicAnnouncementAndClaims'
  | 'CocConstituted'
  | 'InformationMemorandumIssued'
  | 'FormGInvited'
  | 'ResolutionPlanReview'
  | 'ResolutionPlanApproved'
  | 'LiquidationInitiated'
  | 'Section12AWithdrawn'

export type CreditorCategory =
  | 'SecuredFinancialCreditor'
  | 'UnsecuredFinancialCreditor'
  | 'OperationalCreditorEmployees'
  | 'OperationalCreditorGovernment'
  | 'OperationalCreditorVendors'

export type PufeType =
  | 'PreferentialSec43'
  | 'UndervaluedSec45'
  | 'ExtortionateCreditSec50'
  | 'FraudulentTradingSec66'

export type AssetValuationClass =
  | 'LandAndBuilding'
  | 'PlantAndMachinery'
  | 'SecuritiesAndFinancialAssets'

export type VotingResolutionStatus = 'Pending' | 'Approved' | 'Rejected'

export interface CirpCaseDto {
  id: string
  clientId: string
  clientName: string
  clientPan: string
  corporateDebtorName: string
  cin: string
  ncltBench: string
  courtOrderNumber: string
  admissionDate: string
  irpName: string
  irpIpRegNumber: string
  rpName: string
  rpIpRegNumber: string
  moratoriumSection14Declared: boolean
  claimsLastDate: string
  initial180DaysDeadline: string
  extended270DaysDeadline: string
  final330DaysLimit: string
  daysElapsed: number
  daysRemainingTo180: number
  daysRemainingTo330: number
  is180DaysExpired: boolean
  is330DaysCapBreached: boolean
  timelineStatusAlert: string
  stage: CirpStage
  totalAdmittedFinancialDebt: number
  totalAdmittedOperationalDebt: number
  statusNote: string
  membersCount: number
  resolutionsCount: number
  pufeCount: number
  valuationsCount: number
  createdAt: string
}

export interface CirpCaseDetailDto {
  id: string
  clientId: string
  clientName: string
  clientPan: string
  corporateDebtorName: string
  cin: string
  ncltBench: string
  courtOrderNumber: string
  admissionDate: string
  irpName: string
  irpIpRegNumber: string
  rpName: string
  rpIpRegNumber: string
  moratoriumSection14Declared: boolean
  claimsLastDate: string
  initial180DaysDeadline: string
  extended270DaysDeadline: string
  final330DaysLimit: string
  daysElapsed: number
  daysRemainingTo180: number
  daysRemainingTo330: number
  is180DaysExpired: boolean
  is330DaysCapBreached: boolean
  timelineStatusAlert: string
  stage: CirpStage
  totalAdmittedFinancialDebt: number
  totalAdmittedOperationalDebt: number
  statusNote: string
  cocMembers: CocMemberDto[]
  resolutions: CocResolutionItemDto[]
  pufeTransactions: PufeTransactionItemDto[]
  valuations: AssetValuationItemDto[]
  createdAt: string
}

export interface CocMemberDto {
  id: string
  cirpCaseId: string
  creditorName: string
  category: CreditorCategory
  claimSubmittedAmount: number
  admittedClaimAmount: number
  votingSharePct: number
  securityInterestDescription: string
  isRelatedParty: boolean
  createdAt: string
}

export interface CocResolutionItemDto {
  id: string
  cirpCaseId: string
  meetingNumber: number
  resolutionNumber: string
  resolutionTitle: string
  statutorySection: string
  requiredThresholdPct: number
  votingShareInFavourPct: number
  votingShareAgainstPct: number
  votingShareAbstainedPct: number
  status: VotingResolutionStatus
  createdAt: string
}

export interface PufeTransactionItemDto {
  id: string
  cirpCaseId: string
  pufeType: PufeType
  transactionDate: string
  counterpartyName: string
  isRelatedParty: boolean
  transactionAmount: number
  estimatedAvoidanceRecoverableAmount: number
  lookbackPeriodYears: number
  isWithinLookbackPeriod: boolean
  forensicAuditorObservations: string
  ncltApplicationFiled: boolean
  createdAt: string
}

export interface AssetValuationItemDto {
  id: string
  cirpCaseId: string
  assetClass: AssetValuationClass
  assetDescription: string
  valuer1Name: string
  valuer1FairValue: number
  valuer1LiquidationValue: number
  valuer2Name: string
  valuer2FairValue: number
  valuer2LiquidationValue: number
  averageFairValue: number
  averageLiquidationValue: number
  thirdValuerRequired: boolean
  createdAt: string
}

export interface SaveCirpCaseRequest {
  id?: string
  clientId: string
  corporateDebtorName: string
  cin: string
  ncltBench: string
  courtOrderNumber: string
  admissionDate: string
  irpName: string
  irpIpRegNumber: string
  rpName: string
  rpIpRegNumber: string
  moratoriumSection14Declared: boolean
  stage: CirpStage
  statusNote: string
}

export interface SaveCocMemberRequest {
  id?: string
  cirpCaseId: string
  creditorName: string
  category: CreditorCategory
  claimSubmittedAmount: number
  admittedClaimAmount: number
  securityInterestDescription: string
  isRelatedParty: boolean
}

export interface SaveCocResolutionRequest {
  id?: string
  cirpCaseId: string
  meetingNumber: number
  resolutionNumber: string
  resolutionTitle: string
  statutorySection: string
  requiredThresholdPct: number
  votingShareInFavourPct: number
  votingShareAgainstPct: number
  votingShareAbstainedPct: number
}

export interface SavePufeTransactionRequest {
  id?: string
  cirpCaseId: string
  pufeType: PufeType
  transactionDate: string
  counterpartyName: string
  isRelatedParty: boolean
  transactionAmount: number
  estimatedAvoidanceRecoverableAmount: number
  forensicAuditorObservations: string
  ncltApplicationFiled: boolean
}

export interface SaveAssetValuationRequest {
  id?: string
  cirpCaseId: string
  assetClass: AssetValuationClass
  assetDescription: string
  valuer1Name: string
  valuer1FairValue: number
  valuer1LiquidationValue: number
  valuer2Name: string
  valuer2FairValue: number
  valuer2LiquidationValue: number
}

export interface CalculateCirpTimelineRequest {
  admissionDate: string
  asOfDate: string
}

export interface CirpTimelineCalculationDto {
  admissionDate: string
  claimsLastDate: string
  initial180Days: string
  extended270Days: string
  final330Days: string
  daysElapsed: number
  daysRemainingTo180: number
  daysRemainingTo330: number
  is180DaysExpired: boolean
  is330DaysCapBreached: boolean
  timelineStatusAlert: string
}

export const ibcCirpApi = {
  getCases: (clientId?: string) =>
    api<CirpCaseDto[]>(`/api/ibc-cirp/cases${clientId ? `?clientId=${clientId}` : ''}`),
  getCase: (id: string) =>
    api<CirpCaseDetailDto>(`/api/ibc-cirp/cases/${id}`),
  saveCase: (req: SaveCirpCaseRequest) =>
    api<CirpCaseDetailDto>('/api/ibc-cirp/cases', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  deleteCase: (id: string) =>
    api<void>(`/api/ibc-cirp/cases/${id}`, {
      method: 'DELETE'
    }),
  saveCocMember: (req: SaveCocMemberRequest) =>
    api<CocMemberDto>('/api/ibc-cirp/coc-members', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  deleteCocMember: (id: string) =>
    api<void>(`/api/ibc-cirp/coc-members/${id}`, {
      method: 'DELETE'
    }),
  saveResolution: (req: SaveCocResolutionRequest) =>
    api<CocResolutionItemDto>('/api/ibc-cirp/resolutions', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  deleteResolution: (id: string) =>
    api<void>(`/api/ibc-cirp/resolutions/${id}`, {
      method: 'DELETE'
    }),
  savePufe: (req: SavePufeTransactionRequest) =>
    api<PufeTransactionItemDto>('/api/ibc-cirp/pufe', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  deletePufe: (id: string) =>
    api<void>(`/api/ibc-cirp/pufe/${id}`, {
      method: 'DELETE'
    }),
  saveValuation: (req: SaveAssetValuationRequest) =>
    api<AssetValuationItemDto>('/api/ibc-cirp/valuations', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  deleteValuation: (id: string) =>
    api<void>(`/api/ibc-cirp/valuations/${id}`, {
      method: 'DELETE'
    }),
  getImDossierHtmlUrl: (id: string) => `/api/ibc-cirp/cases/${id}/im-dossier`,
  calculateTimeline: (req: CalculateCirpTimelineRequest) =>
    api<CirpTimelineCalculationDto>('/api/ibc-cirp/calculate-timeline', {
      method: 'POST',
      body: JSON.stringify(req)
    })
}

