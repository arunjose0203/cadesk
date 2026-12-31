import { api } from './client.ts'

// ---------------------------------------------------------------------------
// Sprint 22: Tax Notice & Faceless Assessment Management Desk
// ---------------------------------------------------------------------------
export type TaxAuthority = 'IncomeTax' | 'Gst' | 'Customs' | 'Other'
export type NoticeCategory =
  | 'Intimation143_1'
  | 'DefectiveReturn139_9'
  | 'Inquiry142_1'
  | 'Reassessment148_148A'
  | 'DemandNotice156'
  | 'RefundAdjustment245'
  | 'PenaltyNotice270A'
  | 'GstDrc01A'
  | 'GstDrc01'
  | 'GstAsmt10'
  | 'GstReg17'
  | 'GstDrc07'
  | 'GeneralNotice'
export type NoticeStatus =
  | 'Received'
  | 'InReview'
  | 'DraftPrepared'
  | 'PartnerApproved'
  | 'Submitted'
  | 'DisposedOrClosed'
  | 'Appealed'
export type DinStatus = 'Unverified' | 'Valid' | 'Invalid' | 'NotApplicable'
export type HearingType = 'WrittenSubmission' | 'VideoConference' | 'PhysicalHearing'
export type HearingStatus = 'Scheduled' | 'Attended' | 'AdjournmentRequested' | 'Concluded' | 'Cancelled'
export type ResponseStatus = 'Draft' | 'UnderReview' | 'PartnerApproved' | 'UploadedToPortal'
export type AppealStatus = 'NotAppealed' | 'AppealDrafted' | 'FiledCitA' | 'StayGranted' | 'DemandDeleted' | 'Settled'

export type TaxNoticeDto = {
  id: string
  clientId: string
  clientName: string
  clientCode: string
  authority: TaxAuthority
  category: NoticeCategory
  section: string
  noticeNumber: string
  din?: string | null
  dinStatus: DinStatus
  assessmentYear?: string | null
  financialYear: string
  issueDate: string
  dueDate: string
  daysRemaining: number
  demandAmount: number
  refundDisallowed: number
  status: NoticeStatus
  subject: string
  description?: string | null
  assignedToUserId?: string | null
  assignedToName?: string | null
  officerName?: string | null
  officerJurisdiction?: string | null
  hearingCount: number
  responseCount: number
  createdAt: string
}

export type NoticeHearingDto = {
  id: string
  noticeId: string
  noticeSection: string
  noticeNumber: string
  clientName: string
  hearingDate: string
  hearingType: HearingType
  officerName?: string | null
  officerDesignation?: string | null
  meetingLink?: string | null
  status: HearingStatus
  adjournmentReason?: string | null
  summaryNotes?: string | null
  attendedByUserId?: string | null
  attendedByName?: string | null
  createdAt: string
}

export type NoticeResponseDto = {
  id: string
  noticeId: string
  responseVersion: number
  submissionTitle: string
  summaryOfSubmissions: string
  legalGrounds?: string | null
  status: ResponseStatus
  preparedByUserId?: string | null
  preparedByName?: string | null
  approvedByUserId?: string | null
  approvedByName?: string | null
  approvedAt?: string | null
  portalAckNumber?: string | null
  submittedAt?: string | null
  attachmentNames?: string | null
  createdAt: string
}

export type TaxDemandDto = {
  id: string
  clientId: string
  clientName: string
  clientCode: string
  noticeId?: string | null
  assessmentYear?: string | null
  financialYear: string
  section: string
  originalDemand: number
  stayedAmount: number
  paidAmount: number
  adjustedRefund: number
  outstandingAmount: number
  demandDate: string
  appealDueDate: string
  daysUntilAppealDue: number
  appealStatus: AppealStatus
  appealAckNumber?: string | null
  remarks?: string | null
}

export type NoticeDashboardSummaryDto = {
  totalActiveNotices: number
  incomeTaxNotices: number
  gstNotices: number
  pendingHearings: number
  pendingApprovals: number
  totalDemandAmount: number
  totalOutstandingDemand: number
  appealsDueWithin30Days: number
  invalidDinCount: number
}

export type CreateTaxNoticeRequest = {
  clientId: string
  authority: TaxAuthority
  category: NoticeCategory
  section: string
  noticeNumber: string
  din?: string | null
  assessmentYear?: string | null
  financialYear: string
  issueDate: string
  dueDate: string
  demandAmount: number
  refundDisallowed: number
  subject: string
  description?: string | null
  assignedToUserId?: string | null
  officerName?: string | null
  officerJurisdiction?: string | null
}

export type UpdateTaxNoticeRequest = {
  status: NoticeStatus
  din?: string | null
  dueDate: string
  demandAmount: number
  refundDisallowed: number
  subject: string
  description?: string | null
  assignedToUserId?: string | null
  officerName?: string | null
  officerJurisdiction?: string | null
}

export type CreateHearingRequest = {
  hearingDate: string
  hearingType: HearingType
  officerName?: string | null
  officerDesignation?: string | null
  meetingLink?: string | null
  summaryNotes?: string | null
}

export type UpdateHearingStatusRequest = {
  status: HearingStatus
  adjournmentReason?: string | null
  summaryNotes?: string | null
  attendedByUserId?: string | null
}

export type DraftResponseRequest = {
  submissionTitle: string
  summaryOfSubmissions: string
  legalGrounds?: string | null
  attachmentNames?: string | null
}

export type RecordSubmissionRequest = {
  portalAckNumber: string
  submittedAt?: string | null
}

export type CreateTaxDemandRequest = {
  clientId: string
  noticeId?: string | null
  assessmentYear?: string | null
  financialYear: string
  section: string
  originalDemand: number
  demandDate: string
  appealDueDate?: string | null
  remarks?: string | null
}

export type RecordDemandPaymentRequest = {
  amount: number
  isRefundAdjustment: boolean
  remarks?: string | null
}

export type UpdateAppealRequest = {
  status: AppealStatus
  appealAckNumber?: string | null
  stayedAmount?: number | null
  remarks?: string | null
}

export const taxNoticesApi = {
  getSummary: () => api<NoticeDashboardSummaryDto>('/api/tax-notices/summary'),
  getNotices: (authority?: TaxAuthority, status?: NoticeStatus, clientId?: string) => {
    const p = new URLSearchParams()
    if (authority) p.set('authority', authority)
    if (status) p.set('status', status)
    if (clientId) p.set('clientId', clientId)
    const qs = p.toString()
    return api<TaxNoticeDto[]>(`/api/tax-notices${qs ? `?${qs}` : ''}`)
  },
  getNoticeById: (id: string) => api<TaxNoticeDto>(`/api/tax-notices/${id}`),
  createNotice: (req: CreateTaxNoticeRequest) =>
    api<TaxNoticeDto>('/api/tax-notices', { method: 'POST', body: JSON.stringify(req) }),
  updateNotice: (id: string, req: UpdateTaxNoticeRequest) =>
    api<TaxNoticeDto>(`/api/tax-notices/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  verifyDin: (id: string) => api<TaxNoticeDto>(`/api/tax-notices/${id}/verify-din`, { method: 'POST' }),

  getHearings: (noticeId?: string, status?: HearingStatus) => {
    const p = new URLSearchParams()
    if (noticeId) p.set('noticeId', noticeId)
    if (status) p.set('status', status)
    const qs = p.toString()
    return api<NoticeHearingDto[]>(`/api/tax-notices/hearings${qs ? `?${qs}` : ''}`)
  },
  addHearing: (noticeId: string, req: CreateHearingRequest) =>
    api<NoticeHearingDto>(`/api/tax-notices/${noticeId}/hearings`, { method: 'POST', body: JSON.stringify(req) }),
  updateHearingStatus: (hearingId: string, req: UpdateHearingStatusRequest) =>
    api<NoticeHearingDto>(`/api/tax-notices/hearings/${hearingId}/status`, { method: 'PUT', body: JSON.stringify(req) }),

  getResponses: (noticeId: string) => api<NoticeResponseDto[]>(`/api/tax-notices/${noticeId}/responses`),
  draftResponse: (noticeId: string, req: DraftResponseRequest) =>
    api<NoticeResponseDto>(`/api/tax-notices/${noticeId}/responses`, { method: 'POST', body: JSON.stringify(req) }),
  approveResponse: (responseId: string) =>
    api<NoticeResponseDto>(`/api/tax-notices/responses/${responseId}/approve`, { method: 'POST' }),
  submitResponse: (responseId: string, req: RecordSubmissionRequest) =>
    api<NoticeResponseDto>(`/api/tax-notices/responses/${responseId}/submit`, { method: 'POST', body: JSON.stringify(req) }),

  getDemands: (clientId?: string, overdueOnly?: boolean) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (overdueOnly) p.set('overdueOnly', 'true')
    const qs = p.toString()
    return api<TaxDemandDto[]>(`/api/tax-notices/demands${qs ? `?${qs}` : ''}`)
  },
  createDemand: (req: CreateTaxDemandRequest) =>
    api<TaxDemandDto>('/api/tax-notices/demands', { method: 'POST', body: JSON.stringify(req) }),
  recordDemandPayment: (demandId: string, req: RecordDemandPaymentRequest) =>
    api<TaxDemandDto>(`/api/tax-notices/demands/${demandId}/payment`, { method: 'POST', body: JSON.stringify(req) }),
  updateAppeal: (demandId: string, req: UpdateAppealRequest) =>
    api<TaxDemandDto>(`/api/tax-notices/demands/${demandId}/appeal`, { method: 'PUT', body: JSON.stringify(req) }),
}

// ---------------------------------------------------------------------------
// Sprint 55: CA Copilot: Statutory Citation & Tax Notice Defense Drafter
// ---------------------------------------------------------------------------
export type PrecedentCategory =
  | 'JurisdictionAndLimitation'
  | 'NaturalJusticeAndFairHearing'
  | 'ClericalAndBonaFideError'
  | 'TdsCreditMismatch'
  | 'ReassessmentValiditySec148'
  | 'CashCreditsSec68'
  | 'GstItcBonaFideBuyer'
  | 'GstRule88Discrepancy'
  | 'PenaltyReliefSec270A'
  | 'GeneralPrinciples'

export type DefenseDraftStatus = 'Draft' | 'UnderReview' | 'PartnerApproved' | 'Finalized'

export type StatutoryPrecedentDto = {
  id: string
  firmId?: string | null
  authority: TaxAuthority
  category: PrecedentCategory
  caseTitle: string
  citation: string
  courtBench: string
  judgmentYear: number
  applicableSections: string
  keyRatioDecidendi: string
  defenseGroundTemplate: string
  isLandmark: boolean
  keywords: string
}

export type ParsedNoticeResultDto = {
  authority: TaxAuthority
  category: NoticeCategory
  section: string
  din?: string | null
  dinStatus: DinStatus
  panOrGstin?: string | null
  assessmentYear?: string | null
  financialYear?: string | null
  issueDate?: string | null
  dueDate?: string | null
  demandAmount: number
  officerJurisdiction: string
  extractedIssue: string
  summaryOfAllegations: string
  recommendedPreliminaryObjections: string[]
  recommendedGrounds: string[]
  matchedPrecedents: StatutoryPrecedentDto[]
  confidenceScore: number
}

export type FactualItem = {
  itemNo: number
  eventDate: string
  description: string
  annexureRef: string
}

export type MeritGroundItem = {
  groundNo: number
  title: string
  argument: string
  relevantSection: string
  citedPrecedent?: string | null
}

export type CitedPrecedentItem = {
  precedentId?: string | null
  caseTitle: string
  citation: string
  courtBench: string
  relevantHolding: string
}

export type AnnexureItem = {
  annexureNo: string
  title: string
  documentType: string
  pageCount: number
}

export type TaxDefenseDraftDto = {
  id: string
  noticeId: string
  clientId: string
  clientName: string
  draftNumber: string
  title: string
  subject: string
  addressedTo: string
  clientPanOrGstin: string
  assessmentYear: string
  financialYear: string
  noticeRefNumber: string
  noticeDin: string
  noticeIssueDate: string
  noticeDueDate: string
  preliminaryObjections: string[]
  factualMatrix: FactualItem[]
  meritGrounds: MeritGroundItem[]
  citedPrecedents: CitedPrecedentItem[]
  prayerForRelief: string
  annexureIndex: AnnexureItem[]
  status: DefenseDraftStatus
  preparedByUserId?: string | null
  preparedByName?: string | null
  approvedByUserId?: string | null
  approvedByName?: string | null
  approvedAt?: string | null
  partnerUdin?: string | null
  generatedHtml?: string | null
  createdAt: string
}

export type CreateDefenseDraftRequest = {
  noticeId: string
  title?: string
  subject?: string
  addressedTo?: string
  preliminaryObjections?: string[]
  factualMatrix?: FactualItem[]
  meritGrounds?: MeritGroundItem[]
  citedPrecedents?: CitedPrecedentItem[]
  prayerForRelief?: string
  annexureIndex?: AnnexureItem[]
}

export type UpdateDefenseDraftRequest = {
  title: string
  subject: string
  addressedTo: string
  preliminaryObjections: string[]
  factualMatrix: FactualItem[]
  meritGrounds: MeritGroundItem[]
  citedPrecedents: CitedPrecedentItem[]
  prayerForRelief: string
  annexureIndex: AnnexureItem[]
}

export type ApproveDefenseDraftRequest = {
  partnerUdin?: string
  partnerNotes?: string
}

export type CreatePrecedentRequest = {
  authority: TaxAuthority
  category: PrecedentCategory
  caseTitle: string
  citation: string
  courtBench: string
  judgmentYear: number
  applicableSections: string
  keyRatioDecidendi: string
  defenseGroundTemplate: string
  keywords: string
}

export const taxCopilotApi = {
  parseNotice: (req: { rawText: string; clientId?: string }) =>
    api<ParsedNoticeResultDto>('/api/tax-copilot/parse', { method: 'POST', body: JSON.stringify(req) }),

  getPrecedents: (params?: { authority?: string; category?: string; search?: string }) => {
    const p = new URLSearchParams()
    if (params?.authority) p.set('authority', params.authority)
    if (params?.category) p.set('category', params.category)
    if (params?.search) p.set('search', params.search)
    const qs = p.toString()
    return api<StatutoryPrecedentDto[]>(`/api/tax-copilot/precedents${qs ? `?${qs}` : ''}`)
  },

  createCustomPrecedent: (req: CreatePrecedentRequest) =>
    api<StatutoryPrecedentDto>('/api/tax-copilot/precedents', { method: 'POST', body: JSON.stringify(req) }),

  createDefenseDraft: (req: CreateDefenseDraftRequest) =>
    api<TaxDefenseDraftDto>('/api/tax-copilot/drafts', { method: 'POST', body: JSON.stringify(req) }),

  getDefenseDraft: (id: string) =>
    api<TaxDefenseDraftDto>(`/api/tax-copilot/drafts/${id}`),

  getNoticeDrafts: (noticeId: string) =>
    api<TaxDefenseDraftDto[]>(`/api/tax-copilot/notices/${noticeId}/drafts`),

  updateDefenseDraft: (id: string, req: UpdateDefenseDraftRequest) =>
    api<TaxDefenseDraftDto>(`/api/tax-copilot/drafts/${id}`, { method: 'PUT', body: JSON.stringify(req) }),

  approveDefenseDraft: (id: string, req: ApproveDefenseDraftRequest) =>
    api<TaxDefenseDraftDto>(`/api/tax-copilot/drafts/${id}/approve`, { method: 'POST', body: JSON.stringify(req) }),

  exportHtmlUrl: (id: string) => `/api/tax-copilot/drafts/${id}/export-html`
}


// ==========================================
// Tax Appeals & Rule 18 Paper Book Desk
// ==========================================

export type AppealForum = 'CitAppeals' | 'Itat' | 'HighCourt' | 'SupremeCourt'
export type TaxAppealStatus = 'Drafting' | 'PartnerReviewed' | 'Certified' | 'Filed' | 'HearingScheduled' | 'HeardReserved' | 'DisposedAllowed' | 'DisposedPartlyAllowed' | 'DisposedDismissed'
export type GroundType = 'General' | 'JurisdictionOrLimitation' | 'NaturalJustice' | 'MeritsAddition' | 'Alternative' | 'WithoutPrejudice'
export type PaperBookEvidenceType = 'PartLowerAuthoritiesRecord' | 'Rule29AdditionalEvidence'

export type TaxAppealDto = {
  id: string
  clientId: string
  clientName: string
  clientPan: string
  taxNoticeId?: string | null
  noticeReferenceNumber?: string | null
  forum: AppealForum
  appealNumber?: string | null
  assessmentYear: string
  financialYear: string
  assessingOfficerWardOrCircle: string
  impugnedOrderSection: string
  impugnedOrderNumber: string
  impugnedOrderDate: string
  dateOfServiceOfOrder: string
  statutoryFilingDeadline: string
  daysRemaining: number
  delayCondonationRequired: boolean
  daysOfDelay: number
  filingFeeAmount: number
  assessedTotalIncome: number
  returnedTotalIncome: number
  totalDisputedAdditions: number
  disputedTaxDemand: number
  filingDate?: string | null
  dinOrAckNumber?: string | null
  status: TaxAppealStatus
  partnerMembershipNumber?: string | null
  partnerCertifiedByName?: string | null
  partnerCertifiedAt?: string | null
  groundsCount: number
  documentsCount: number
  citationsCount: number
  createdAt: string
}

export type TaxAppealDetailDto = TaxAppealDto & {
  condonationReason?: string | null
  statementOfFacts: string
  reliefSought: string
  grounds: AppealGroundItemDto[]
  paperBookDocuments: PaperBookDocumentDto[]
  citations: AppealJudicialCitationDto[]
}

export type AppealGroundItemDto = {
  id: string
  taxAppealId: string
  groundNumber: number
  groundType: GroundType
  title: string
  groundText: string
  statutorySection: string
  disputedAdditionAmount: number
  isWithoutPrejudice: boolean
  isAlternativeGround: boolean
  orderIndex: number
}

export type PaperBookDocumentDto = {
  id: string
  taxAppealId: string
  itemNumber: number
  documentDate: string
  descriptionOfDocument: string
  relevance: string
  evidenceType: PaperBookEvidenceType
  lowerAuthorityFilingDate?: string | null
  pageNumberFrom: number
  pageNumberTo: number
  totalPages: number
  isCertified: boolean
  orderIndex: number
}

export type AppealJudicialCitationDto = {
  id: string
  taxAppealId: string
  precedentId?: string | null
  caseTitle: string
  citation: string
  courtOrTribunal: string
  judgmentYear: number
  statutorySection: string
  keyRatioProposition: string
  paragraphReference: string
  relevanceToGround: string
}

export type CreateOrUpdateTaxAppealRequest = {
  id?: string
  clientId: string
  taxNoticeId?: string | null
  noticeReferenceNumber?: string | null
  forum: AppealForum
  appealNumber?: string | null
  assessmentYear: string
  financialYear: string
  assessingOfficerWardOrCircle: string
  impugnedOrderSection: string
  impugnedOrderNumber: string
  impugnedOrderDate: string
  dateOfServiceOfOrder: string
  assessedTotalIncome: number
  returnedTotalIncome: number
  totalDisputedAdditions: number
  disputedTaxDemand: number
  condonationReason?: string | null
  statementOfFacts: string
  reliefSought: string
}

export type SaveAppealGroundRequest = {
  id?: string
  taxAppealId: string
  groundNumber: number
  groundType: GroundType
  title: string
  groundText: string
  statutorySection: string
  disputedAdditionAmount: number
  isWithoutPrejudice: boolean
  isAlternativeGround: boolean
  orderIndex: number
}

export type SavePaperBookDocRequest = {
  id?: string
  taxAppealId: string
  itemNumber: number
  documentDate: string
  descriptionOfDocument: string
  relevance: string
  evidenceType: PaperBookEvidenceType
  lowerAuthorityFilingDate?: string | null
  pageCount: number
  isCertified: boolean
  orderIndex: number
}

export type AddJudicialCitationRequest = {
  taxAppealId: string
  precedentId?: string | null
  caseTitle: string
  citation: string
  courtOrTribunal: string
  judgmentYear: number
  statutorySection: string
  keyRatioProposition: string
  paragraphReference: string
  relevanceToGround: string
}

export type CertifyAppealRequest = {
  partnerMembershipNumber: string
  partnerName: string
  filingDate?: string | null
  dinOrAckNumber?: string | null
}

export type CalculateFilingFeeRequest = {
  forum: AppealForum
  assessedTotalIncome: number
  isOtherMatter: boolean
}

export type FilingFeeResultDto = {
  forum: AppealForum
  assessedTotalIncome: number
  statutoryFilingFee: number
  legalBasis: string
}

export const taxLitigationApi = {
  getAppeals: (clientId?: string) =>
    api<TaxAppealDto[]>(`/api/tax-litigation/appeals${clientId ? `?clientId=${clientId}` : ''}`),
  getAppeal: (id: string) =>
    api<TaxAppealDetailDto>(`/api/tax-litigation/appeals/${id}`),
  saveAppeal: (req: CreateOrUpdateTaxAppealRequest) =>
    api<TaxAppealDetailDto>('/api/tax-litigation/appeals', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  deleteAppeal: (id: string) =>
    api<void>(`/api/tax-litigation/appeals/${id}`, {
      method: 'DELETE'
    }),
  saveGround: (req: SaveAppealGroundRequest) =>
    api<AppealGroundItemDto>('/api/tax-litigation/grounds', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  deleteGround: (id: string) =>
    api<void>(`/api/tax-litigation/grounds/${id}`, {
      method: 'DELETE'
    }),
  savePaperBookDoc: (req: SavePaperBookDocRequest) =>
    api<PaperBookDocumentDto[]>('/api/tax-litigation/paper-book', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  deletePaperBookDoc: (id: string) =>
    api<PaperBookDocumentDto[]>(`/api/tax-litigation/paper-book/${id}`, {
      method: 'DELETE'
    }),
  addCitation: (req: AddJudicialCitationRequest) =>
    api<AppealJudicialCitationDto>('/api/tax-litigation/citations', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  deleteCitation: (id: string) =>
    api<void>(`/api/tax-litigation/citations/${id}`, {
      method: 'DELETE'
    }),
  certifyAppeal: (id: string, req: CertifyAppealRequest) =>
    api<TaxAppealDetailDto>(`/api/tax-litigation/appeals/${id}/certify`, {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  getDossierHtmlUrl: (id: string) => `/api/tax-litigation/appeals/${id}/dossier`,
  calculateFilingFee: (req: CalculateFilingFeeRequest) =>
    api<FilingFeeResultDto>('/api/tax-litigation/filing-fee/calculate', {
      method: 'POST',
      body: JSON.stringify(req)
    })
}

