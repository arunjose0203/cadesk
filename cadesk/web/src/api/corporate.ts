import { api } from './client.ts'

// -------------------------------------------------------------
// Sprint 18: ROC / MCA Company Law & Secretarial Compliance Types
// -------------------------------------------------------------

export type CompanyMasterDto = {
  id: string
  clientId: string
  clientName?: string | null
  cin: string
  companyName: string
  companyClass: string
  authorizedCapital: number
  paidUpCapital: number
  registeredOfficeAddress: string
  rocJurisdiction: string
  incorporationDate: string
  companyStatus: string
  lastAgmDate?: string | null
  financialYearEndMonth: number
  directorsCount: number
  pendingFilingsCount: number
  createdAt: string
}

export type CreateCompanyRequest = {
  clientId: string
  cin: string
  companyName: string
  companyClass?: string
  authorizedCapital: number
  paidUpCapital: number
  registeredOfficeAddress: string
  rocJurisdiction: string
  incorporationDate: string
  companyStatus?: string
  lastAgmDate?: string | null
  financialYearEndMonth?: number
}

export type DirectorDinDto = {
  id: string
  companyId: string
  companyName?: string | null
  din: string
  directorName: string
  pan?: string | null
  designation: string
  appointmentDate: string
  cessationDate?: string | null
  dscExpiryDate?: string | null
  dir3KycStatus: string
  dir3KycLastFiledDate?: string | null
  isSignatory: boolean
  createdAt: string
}

export type CreateDirectorRequest = {
  companyId: string
  din: string
  directorName: string
  pan?: string | null
  designation?: string
  appointmentDate: string
  cessationDate?: string | null
  dscExpiryDate?: string | null
  dir3KycStatus?: string
  dir3KycLastFiledDate?: string | null
  isSignatory?: boolean
}

export type McaFilingDto = {
  id: string
  companyId: string
  companyName?: string | null
  financialYear: string
  formType: string
  dueDate: string
  filingDate?: string | null
  srn?: string | null
  status: string
  normalFee: number
  lateFee: number
  totalFee: number
  remarks?: string | null
  daysDelayed: number
  createdAt: string
}

export type CreateFilingRequest = {
  companyId: string
  financialYear: string
  formType: string
  dueDate: string
  filingDate?: string | null
  srn?: string | null
  status?: string
  normalFee?: number
  remarks?: string | null
}

export type BoardResolutionDto = {
  id: string
  companyId: string
  companyName?: string | null
  resolutionNumber: string
  meetingType: string
  meetingDate: string
  category: string
  subject: string
  verbiage: string
  passedUnanimously: boolean
  signatoryDin?: string | null
  signatoryName?: string | null
  createdAt: string
}

export type CreateResolutionRequest = {
  companyId: string
  resolutionNumber: string
  meetingType: string
  meetingDate: string
  category?: string
  subject: string
  verbiage: string
  passedUnanimously?: boolean
  signatoryDin?: string | null
  signatoryName?: string | null
}

export type McaComplianceSummaryDto = {
  totalCompaniesCount: number
  activeCompaniesCount: number
  totalDirectorsCount: number
  pendingKycCount: number
  pendingFilingsCount: number
  approvedFilingsCount: number
  totalLateFeesAccrued: number
}

export type CalculateMcaLateFeeRequest = {
  formType: string
  dueDate: string
  filingDate: string
  paidUpCapital?: number
}

export type McaLateFeeCalculationResult = {
  formType: string
  dueDate: string
  filingDate: string
  daysDelayed: number
  normalFee: number
  lateFee: number
  totalFee: number
  legalProvisionDescription: string
}

export const mcaApi = {
  summary: () => api<McaComplianceSummaryDto>('/api/mca/summary'),

  listCompanies: (clientId?: string, status?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (status) p.set('status', status)
    const qs = p.toString()
    return api<CompanyMasterDto[]>(`/api/mca/companies${qs ? `?${qs}` : ''}`)
  },

  getCompany: (id: string) => api<CompanyMasterDto>(`/api/mca/companies/${id}`),

  createCompany: (req: CreateCompanyRequest) =>
    api<CompanyMasterDto>('/api/mca/companies', { method: 'POST', body: JSON.stringify(req) }),

  listDirectors: (companyId?: string, kycStatus?: string) => {
    const p = new URLSearchParams()
    if (companyId) p.set('companyId', companyId)
    if (kycStatus) p.set('kycStatus', kycStatus)
    const qs = p.toString()
    return api<DirectorDinDto[]>(`/api/mca/directors${qs ? `?${qs}` : ''}`)
  },

  createDirector: (req: CreateDirectorRequest) =>
    api<DirectorDinDto>('/api/mca/directors', { method: 'POST', body: JSON.stringify(req) }),

  listFilings: (companyId?: string, fy?: string, formType?: string, status?: string) => {
    const p = new URLSearchParams()
    if (companyId) p.set('companyId', companyId)
    if (fy) p.set('financialYear', fy)
    if (formType) p.set('formType', formType)
    if (status) p.set('status', status)
    const qs = p.toString()
    return api<McaFilingDto[]>(`/api/mca/filings${qs ? `?${qs}` : ''}`)
  },

  createFiling: (req: CreateFilingRequest) =>
    api<McaFilingDto>('/api/mca/filings', { method: 'POST', body: JSON.stringify(req) }),

  listResolutions: (companyId?: string, meetingType?: string) => {
    const p = new URLSearchParams()
    if (companyId) p.set('companyId', companyId)
    if (meetingType) p.set('meetingType', meetingType)
    const qs = p.toString()
    return api<BoardResolutionDto[]>(`/api/mca/resolutions${qs ? `?${qs}` : ''}`)
  },

  createResolution: (req: CreateResolutionRequest) =>
    api<BoardResolutionDto>('/api/mca/resolutions', { method: 'POST', body: JSON.stringify(req) }),

  calculateLateFee: (req: CalculateMcaLateFeeRequest) =>
    api<McaLateFeeCalculationResult>('/api/mca/late-fee/calculate', { method: 'POST', body: JSON.stringify(req) }),
}

// -------------------------------------------------------------
// Sprint 19: Digital Engagement Letters & KYC Compliance Types
// -------------------------------------------------------------

export type EngagementLetterDto = {
  id: string
  clientId: string
  clientName?: string | null
  letterNumber: string
  engagementType: string
  financialYear: string
  scopeOfWork: string
  managementResponsibilities: string
  auditorResponsibilities: string
  feeStructure: string
  agreedFeeAmount: number
  outOfPocketIncluded: boolean
  status: string
  sentDate?: string | null
  acceptedDate?: string | null
  clientSignatoryName?: string | null
  clientSignatoryDesignation?: string | null
  acceptanceIp?: string | null
  letterContent: string
  createdAt: string
}

export type CreateEngagementLetterRequest = {
  clientId: string
  engagementType: string
  financialYear: string
  scopeOfWork?: string
  managementResponsibilities?: string
  auditorResponsibilities?: string
  feeStructure?: string
  agreedFeeAmount: number
  outOfPocketIncluded?: boolean
  letterContent?: string
}

export type AcceptEngagementLetterRequest = {
  signatoryName: string
  signatoryDesignation: string
  ipAddress?: string
}

export type ClientKycRecordDto = {
  id: string
  clientId: string
  clientName?: string | null
  riskRating: string
  verificationStatus: string
  constitutionDocumentType: string
  constitutionDocumentNumber?: string | null
  panVerified: boolean
  gstinVerified: boolean
  addressProofType?: string | null
  addressProofNumber?: string | null
  uboName?: string | null
  uboShareholdingPercentage?: number | null
  uboPan?: string | null
  sanctionsCheckCleared: boolean
  adverseMediaCheckCleared: boolean
  riskRationale?: string | null
  lastReviewedDate: string
  nextReviewDueDate: string
  createdAt: string
}

export type SaveClientKycRequest = {
  clientId: string
  riskRating: string
  verificationStatus?: string
  constitutionDocumentType: string
  constitutionDocumentNumber?: string | null
  panVerified?: boolean
  gstinVerified?: boolean
  addressProofType?: string | null
  addressProofNumber?: string | null
  uboName?: string | null
  uboShareholdingPercentage?: number | null
  uboPan?: string | null
  sanctionsCheckCleared?: boolean
  adverseMediaCheckCleared?: boolean
  riskRationale?: string | null
}

export type EngagementKycSummaryDto = {
  totalLettersCount: number
  acceptedLettersCount: number
  pendingLettersCount: number
  totalKycRecordsCount: number
  verifiedKycCount: number
  highRiskKycCount: number
  totalContractedFeeValue: number
}

export type GenerateTemplateRequest = {
  engagementType: string
  clientName: string
  financialYear: string
  feeStructure?: string
  agreedFeeAmount: number
}

export type GeneratedEngagementTemplate = {
  engagementType: string
  defaultScope: string
  defaultManagementResponsibilities: string
  defaultAuditorResponsibilities: string
  fullLetterContent: string
}

export const engagementApi = {
  summary: () => api<EngagementKycSummaryDto>('/api/engagements/summary'),

  listLetters: (clientId?: string, type?: string, status?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (type) p.set('type', type)
    if (status) p.set('status', status)
    const qs = p.toString()
    return api<EngagementLetterDto[]>(`/api/engagements${qs ? `?${qs}` : ''}`)
  },

  getLetter: (id: string) => api<EngagementLetterDto>(`/api/engagements/${id}`),

  createLetter: (req: CreateEngagementLetterRequest) =>
    api<EngagementLetterDto>('/api/engagements', { method: 'POST', body: JSON.stringify(req) }),

  sendLetter: (id: string) =>
    api<EngagementLetterDto>(`/api/engagements/${id}/send`, { method: 'POST' }),

  acceptLetter: (id: string, req: AcceptEngagementLetterRequest) =>
    api<EngagementLetterDto>(`/api/engagements/${id}/accept`, { method: 'POST', body: JSON.stringify(req) }),

  generateTemplate: (req: GenerateTemplateRequest) =>
    api<GeneratedEngagementTemplate>('/api/engagements/template', { method: 'POST', body: JSON.stringify(req) }),

  listKyc: (clientId?: string, riskRating?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (riskRating) p.set('riskRating', riskRating)
    const qs = p.toString()
    return api<ClientKycRecordDto[]>(`/api/kyc${qs ? `?${qs}` : ''}`)
  },

  getKyc: (clientId: string) => api<ClientKycRecordDto>(`/api/kyc/${clientId}`),

  saveKyc: (req: SaveClientKycRequest) =>
    api<ClientKycRecordDto>('/api/kyc', { method: 'POST', body: JSON.stringify(req) }),
}


// ----------------------------------------------------------------------
// Foreign Remittance & Form 15CA / 15CB Certification Engine (Sprint 35)
// ----------------------------------------------------------------------

export interface ForeignRemittanceChecklistItemDto {
  id: string
  assessmentId: string
  itemCode: string
  itemDescription: string
  isMandatory: boolean
  status: 'Pending' | 'Verified' | 'Rejected' | 'Waived'
  verificationNotes: string
  verifiedAt?: string
  createdAt: string
  updatedAt?: string
}

export interface ForeignRemittanceAssessmentDto {
  id: string
  clientId: string
  clientName?: string
  clientPan?: string
  financialYear: string
  remittanceReference: string
  remitterPan: string
  remitterTan: string
  remitterName: string
  remitterStatus: string
  remitterAddress: string
  remitterEmail: string
  remitterPhone: string
  beneficiaryName: string
  beneficiaryCountry: string
  beneficiaryCountryCode: string
  beneficiaryAddress: string
  beneficiaryTaxId: string
  beneficiaryEntityType: string
  remittanceCurrency: string
  foreignAmount: number
  exchangeRate: number
  inrEquivalent: number
  proposedRemittanceDate?: string
  rbiPurposeCode: string
  purposeDescription: string
  natureOfRemittance: string
  contractDescription: string
  invoiceNumber: string
  invoiceDate?: string
  isChargeableToTax: boolean
  chargeabilityReason: string
  domesticSection: string
  domesticTaxRate: number
  surchargeRate: number
  cessRate: number
  effectiveDomesticRate: number
  treatyBenefitClaimed: boolean
  treatyCountry: string
  treatyArticle: string
  treatyTaxRate: number
  hasTrc: boolean
  trcPeriodFrom?: string
  trcPeriodTo?: string
  hasForm10F: boolean
  noPeDeclaration: boolean
  beneficialOwnershipConfirmed: boolean
  mliPptPassed: boolean
  applicableRateType: string
  finalWithholdingRate: number
  taxBorneByRemitter: boolean
  grossedUpAmountInr: number
  tdsAmountInr: number
  tdsAmountFc: number
  netRemittanceFc: number
  netRemittanceInr: number
  form15CaPart: 'PartA' | 'PartB' | 'PartC' | 'PartD' | 'ExemptRule37BB'
  form15CaRoutingReason: string
  aoOrderSection?: string
  aoOrderNumber?: string
  aoOrderDate?: string
  aoCertificateRate?: number
  requiresForm15Cb: boolean
  caMembershipNumber: string
  caName: string
  caFirmName: string
  caFrn: string
  udin: string
  certifiedAt?: string
  certifierUserId?: string
  generated15CbCertificateText?: string
  generated15CaXmlPayload?: string
  acknowledgementNumber?: string
  status: 'Draft' | 'Assessed' | 'Certified' | 'Filed'
  checklist: ForeignRemittanceChecklistItemDto[]
  createdAt: string
  updatedAt?: string
}

export interface ForeignRemittanceSummaryDto {
  totalAssessments: number
  totalRemittanceInr: number
  totalTdsInr: number
  draftCount: number
  certifiedCount: number
  filedCount: number
  partACount: number
  partBCount: number
  partCCount: number
  partDCount: number
  exemptCount: number
}

export interface CreateForeignRemittanceRequest {
  clientId: string
  financialYear: string
  remittanceReference?: string
  remitterPan: string
  remitterTan?: string
  remitterName: string
  remitterStatus?: string
  remitterAddress?: string
  remitterEmail?: string
  remitterPhone?: string
  beneficiaryName: string
  beneficiaryCountry: string
  beneficiaryCountryCode?: string
  beneficiaryAddress?: string
  beneficiaryTaxId?: string
  beneficiaryEntityType?: string
  remittanceCurrency: string
  foreignAmount: number
  exchangeRate: number
  proposedRemittanceDate?: string
  rbiPurposeCode?: string
  purposeDescription?: string
  natureOfRemittance?: string
  contractDescription?: string
  invoiceNumber?: string
  invoiceDate?: string
  isChargeableToTax: boolean
  chargeabilityReason?: string
  domesticSection?: string
  domesticTaxRate: number
  surchargeRate: number
  cessRate: number
  treatyBenefitClaimed: boolean
  treatyCountry?: string
  treatyArticle?: string
  treatyTaxRate: number
  hasTrc: boolean
  trcPeriodFrom?: string
  trcPeriodTo?: string
  hasForm10F: boolean
  noPeDeclaration: boolean
  beneficialOwnershipConfirmed: boolean
  mliPptPassed: boolean
  taxBorneByRemitter: boolean
  aoOrderSection?: string
  aoOrderNumber?: string
  aoOrderDate?: string
  aoCertificateRate?: number
}

export interface UpdateForeignRemittanceRequest {
  remittanceReference?: string
  remitterPan: string
  remitterTan?: string
  remitterName: string
  remitterStatus?: string
  remitterAddress?: string
  remitterEmail?: string
  remitterPhone?: string
  beneficiaryName: string
  beneficiaryCountry: string
  beneficiaryCountryCode?: string
  beneficiaryAddress?: string
  beneficiaryTaxId?: string
  beneficiaryEntityType?: string
  remittanceCurrency: string
  foreignAmount: number
  exchangeRate: number
  proposedRemittanceDate?: string
  rbiPurposeCode?: string
  purposeDescription?: string
  natureOfRemittance?: string
  contractDescription?: string
  invoiceNumber?: string
  invoiceDate?: string
  isChargeableToTax: boolean
  chargeabilityReason?: string
  domesticSection?: string
  domesticTaxRate: number
  surchargeRate: number
  cessRate: number
  treatyBenefitClaimed: boolean
  treatyCountry?: string
  treatyArticle?: string
  treatyTaxRate: number
  hasTrc: boolean
  trcPeriodFrom?: string
  trcPeriodTo?: string
  hasForm10F: boolean
  noPeDeclaration: boolean
  beneficialOwnershipConfirmed: boolean
  mliPptPassed: boolean
  taxBorneByRemitter: boolean
  aoOrderSection?: string
  aoOrderNumber?: string
  aoOrderDate?: string
  aoCertificateRate?: number
}

export interface UpdateChecklistItemRequest {
  status: string
  verificationNotes?: string
}

export interface CertifyRemittanceRequest {
  caMembershipNumber: string
  caName: string
  caFirmName: string
  caFrn: string
  udin: string
}

export interface FileRemittanceRequest {
  acknowledgementNumber: string
}

export const foreignRemittanceApi = {
  getSummary: (fy?: string) =>
    api<ForeignRemittanceSummaryDto>(`/api/foreign-remittance/summary${fy ? `?fy=${encodeURIComponent(fy)}` : ''}`),
  list: (clientId?: string, fy?: string, status?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.set('clientId', clientId)
    if (fy) params.set('fy', fy)
    if (status) params.set('status', status)
    const qs = params.toString()
    return api<ForeignRemittanceAssessmentDto[]>(`/api/foreign-remittance/assessments${qs ? `?${qs}` : ''}`)
  },
  get: (id: string) =>
    api<ForeignRemittanceAssessmentDto>(`/api/foreign-remittance/assessments/${id}`),
  create: (req: CreateForeignRemittanceRequest) =>
    api<ForeignRemittanceAssessmentDto>('/api/foreign-remittance/assessments', { method: 'POST', body: JSON.stringify(req) }),
  update: (id: string, req: UpdateForeignRemittanceRequest) =>
    api<ForeignRemittanceAssessmentDto>(`/api/foreign-remittance/assessments/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  delete: (id: string) =>
    api<void>(`/api/foreign-remittance/assessments/${id}`, { method: 'DELETE' }),
  updateChecklist: (assessmentId: string, itemId: string, req: UpdateChecklistItemRequest) =>
    api<ForeignRemittanceChecklistItemDto>(`/api/foreign-remittance/assessments/${assessmentId}/checklist/${itemId}`, { method: 'PUT', body: JSON.stringify(req) }),
  generateArtifacts: (id: string) =>
    api<ForeignRemittanceAssessmentDto>(`/api/foreign-remittance/assessments/${id}/generate-artifacts`, { method: 'POST' }),
  certify: (id: string, req: CertifyRemittanceRequest) =>
    api<ForeignRemittanceAssessmentDto>(`/api/foreign-remittance/assessments/${id}/certify`, { method: 'POST', body: JSON.stringify(req) }),
  file: (id: string, req: FileRemittanceRequest) =>
    api<ForeignRemittanceAssessmentDto>(`/api/foreign-remittance/assessments/${id}/file`, { method: 'POST', body: JSON.stringify(req) }),

  // SPRINT 62: FEMA FIRMS PORTAL API
  getFirmsSummary: () =>
    api<FemaFirmsSummaryDto>('/api/foreign-remittance/firms/summary'),
  getFirmsFilings: (clientId?: string, type?: FirmsFilingType) => {
    const params = new URLSearchParams()
    if (clientId) params.set('clientId', clientId)
    if (type) params.set('type', type)
    const qs = params.toString()
    return api<FemaFirmsFilingDto[]>(`/api/foreign-remittance/firms/filings${qs ? `?${qs}` : ''}`)
  },
  getFirmsFiling: (id: string) =>
    api<FemaFirmsFilingDto>(`/api/foreign-remittance/firms/filings/${id}`),
  saveFirmsFiling: (req: SaveFemaFirmsFilingRequest) =>
    api<FemaFirmsFilingDto>('/api/foreign-remittance/firms/filings', { method: 'POST', body: JSON.stringify(req) }),
  certifyFirmsFiling: (id: string, req: CertifyFemaFirmsRequest) =>
    api<FemaFirmsFilingDto>(`/api/foreign-remittance/firms/filings/${id}/certify`, { method: 'POST', body: JSON.stringify(req) }),
  deleteFirmsFiling: (id: string) =>
    api<void>(`/api/foreign-remittance/firms/filings/${id}`, { method: 'DELETE' }),
  getFirmsCertificateHtmlUrl: (id: string) =>
    `/api/foreign-remittance/firms/filings/${id}/certificate-html`,

  // SPRINT 62: RBI ANNUAL FLA RETURN API
  getFlaSummary: (fy?: string) =>
    api<RbiFlaSummaryDto>(`/api/foreign-remittance/fla/summary${fy ? `?fy=${encodeURIComponent(fy)}` : ''}`),
  getFlaReturns: (clientId?: string, fy?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.set('clientId', clientId)
    if (fy) params.set('fy', fy)
    const qs = params.toString()
    return api<RbiAnnualFlaReturnDto[]>(`/api/foreign-remittance/fla/returns${qs ? `?${qs}` : ''}`)
  },
  getFlaReturn: (id: string) =>
    api<RbiAnnualFlaReturnDto>(`/api/foreign-remittance/fla/returns/${id}`),
  saveFlaReturn: (req: SaveRbiAnnualFlaReturnRequest) =>
    api<RbiAnnualFlaReturnDto>('/api/foreign-remittance/fla/returns', { method: 'POST', body: JSON.stringify(req) }),
  certifyFlaReturn: (id: string, req: CertifyRbiFlaRequest) =>
    api<RbiAnnualFlaReturnDto>(`/api/foreign-remittance/fla/returns/${id}/certify`, { method: 'POST', body: JSON.stringify(req) }),
  fileFlaReturn: (id: string, req: FileRbiFlaRequest) =>
    api<RbiAnnualFlaReturnDto>(`/api/foreign-remittance/fla/returns/${id}/file`, { method: 'POST', body: JSON.stringify(req) }),
  deleteFlaReturn: (id: string) =>
    api<void>(`/api/foreign-remittance/fla/returns/${id}`, { method: 'DELETE' }),
  getFlaReportHtmlUrl: (id: string) =>
    `/api/foreign-remittance/fla/returns/${id}/report-html`,

  // SPRINT 62: DTAA MFN & PE EVALUATION API
  evaluateMfn: (req: DtaaMfnEvaluationRequest) =>
    api<DtaaMfnEvaluationDto>('/api/foreign-remittance/evaluate-mfn', { method: 'POST', body: JSON.stringify(req) }),
  evaluatePe: (req: PeExposureEvaluationRequest) =>
    api<PeExposureEvaluationDto>('/api/foreign-remittance/evaluate-pe', { method: 'POST', body: JSON.stringify(req) })
}

// -----------------------------------------------------------------------------
// SPRINT 62: FEMA FIRMS & RBI ANNUAL FLA TYPES
// -----------------------------------------------------------------------------

export type FirmsFilingType = 'FcGpr' | 'FcTrs'
export type CapitalInstrumentType = 'EquityShares' | 'CCDs' | 'CCPS' | 'ShareWarrants'
export type FdiEntryRoute = 'AutomaticRoute' | 'GovernmentApprovalRoute'
export type TransferDirectionType = 'ResidentToNonResident' | 'NonResidentToResident' | 'NonResidentToNonResident'
export type TransferModeType = 'Sale' | 'Gift' | 'Swap' | 'Merger'
export type FirmsFilingStatus = 'Draft' | 'Validated' | 'Certified' | 'SubmittedToAdBank' | 'ApprovedByRbi'
export type FlaAuditStatus = 'Audited' | 'UnauditedProvisional'
export type FlaReturnStatus = 'Draft' | 'Validated' | 'Certified' | 'SubmittedToRbiFlair'

export interface FemaFirmsFilingDto {
  id: string
  clientId: string
  clientName?: string
  clientPan?: string
  filingType: FirmsFilingType
  referenceNumber: string
  indianEntityCin: string
  indianEntityName: string
  pan: string
  nonResidentPartyName: string
  nonResidentCountry: string
  nonResidentCountryCode: string
  instrumentType: CapitalInstrumentType
  numberOfInstruments: number
  faceValuePerInstrument: number
  issueOrTransferPricePerInstrument: number
  fairValuePerInstrument: number
  totalConsiderationInr: number
  totalConsiderationFc: number
  currency: string
  exchangeRate: number
  valuationMethod: string
  valuerName: string
  valuationReportDate?: string
  dateOfAllotmentOrTransfer: string
  statutoryFilingDeadline: string
  daysElapsed: number
  daysRemaining: number
  isLateSubmission: boolean
  lateSubmissionFeeEstimated: number
  fdiRoute: FdiEntryRoute
  entryRouteApprovalRef?: string
  sectoralCapPct: number
  postAllotmentForeignShareholdingPct: number
  transferDirection: TransferDirectionType
  transferMode: TransferModeType
  buyerAdBankName?: string
  sellerAdBankName?: string
  pricingGuidelinesMet: boolean
  pricingComplianceRemarks: string
  generatedComplianceCertificate?: string
  status: FirmsFilingStatus
  udin?: string
  certifiedAt?: string
  certifiedByCaName?: string
  caMembershipNumber?: string
  caFirmName?: string
  rbiAcknowledgmentReference?: string
  createdAt: string
}

export interface SaveFemaFirmsFilingRequest {
  id?: string
  clientId: string
  filingType: FirmsFilingType
  referenceNumber: string
  indianEntityCin: string
  indianEntityName: string
  pan: string
  nonResidentPartyName: string
  nonResidentCountry: string
  nonResidentCountryCode?: string
  instrumentType: CapitalInstrumentType
  numberOfInstruments: number
  faceValuePerInstrument: number
  issueOrTransferPricePerInstrument: number
  fairValuePerInstrument: number
  totalConsiderationInr: number
  totalConsiderationFc: number
  currency: string
  exchangeRate: number
  valuationMethod: string
  valuerName: string
  valuationReportDate?: string
  dateOfAllotmentOrTransfer: string
  fdiRoute: FdiEntryRoute
  entryRouteApprovalRef?: string
  sectoralCapPct: number
  postAllotmentForeignShareholdingPct: number
  transferDirection: TransferDirectionType
  transferMode: TransferModeType
  buyerAdBankName?: string
  sellerAdBankName?: string
}

export interface CertifyFemaFirmsRequest {
  caName: string
  caMembershipNumber: string
  caFirmName: string
  udin: string
}

export interface FemaFirmsSummaryDto {
  totalFilings: number
  fcGprCount: number
  fcTrsCount: number
  totalConsiderationInr: number
  lateSubmissionsCount: number
  pricingGuidelinesMetCount: number
}

export interface RbiAnnualFlaReturnDto {
  id: string
  clientId: string
  clientName?: string
  clientPan?: string
  financialYear: string
  companyCin: string
  companyName: string
  pan: string
  accountClosingDate: string
  statutoryFilingDeadline: string
  auditStatus: FlaAuditStatus
  paidUpCapitalInr: number
  reservesAndSurplusInr: number
  netWorthInr: number
  totalSalesTurnoverInr: number
  netProfitLossAfterTaxInr: number
  totalAssetsInr: number
  totalLiabilitiesInr: number
  foreignEquityHoldingPct: number
  fdiAtFaceValueInr: number
  fdiAtNetAssetValueInr: number
  fdiAtMarketOrDcfValueInr: number
  freshFdiInflowsDuringYearInr: number
  disinvestmentOutflowsDuringYearInr: number
  retainedEarningsAttributableToFdiInr: number
  hasOdi: boolean
  overseasEntityName?: string
  overseasCountry?: string
  odiEquityHoldingPct: number
  odiEquityInvestmentInr: number
  odiLoanOutstandingInr: number
  odiGuaranteeIssuedInr: number
  totalOdiFinancialCommitmentInr: number
  externalCommercialBorrowingsEcbInr: number
  foreignTradeCreditSuppliersInr: number
  foreignTradeCreditBuyersInr: number
  foreignBankBalancesInr: number
  otherForeignAssetsInr: number
  netForeignLiabilitiesPositionInr: number
  isMandatoryFiling: boolean
  daysRemainingToDeadline: number
  isDeadlineBreached: boolean
  filingStatusAlert: string
  status: FlaReturnStatus
  rbiFlairAckNumber?: string
  submittedAt?: string
  udin?: string
  certifiedAt?: string
  certifiedByCa?: string
  verificationNotes?: string
  createdAt: string
}

export interface SaveRbiAnnualFlaReturnRequest {
  id?: string
  clientId: string
  financialYear: string
  companyCin: string
  companyName: string
  pan: string
  accountClosingDate: string
  statutoryFilingDeadline: string
  auditStatus: FlaAuditStatus
  paidUpCapitalInr: number
  reservesAndSurplusInr: number
  totalSalesTurnoverInr: number
  netProfitLossAfterTaxInr: number
  totalAssetsInr: number
  totalLiabilitiesInr: number
  foreignEquityHoldingPct: number
  fdiAtFaceValueInr: number
  fdiAtMarketOrDcfValueInr: number
  freshFdiInflowsDuringYearInr: number
  disinvestmentOutflowsDuringYearInr: number
  retainedEarningsAttributableToFdiInr: number
  hasOdi: boolean
  overseasEntityName?: string
  overseasCountry?: string
  odiEquityHoldingPct: number
  odiEquityInvestmentInr: number
  odiLoanOutstandingInr: number
  odiGuaranteeIssuedInr: number
  externalCommercialBorrowingsEcbInr: number
  foreignTradeCreditSuppliersInr: number
  foreignTradeCreditBuyersInr: number
  foreignBankBalancesInr: number
  otherForeignAssetsInr: number
}

export interface CertifyRbiFlaRequest {
  certifiedByCa: string
  udin: string
  verificationNotes?: string
}

export interface FileRbiFlaRequest {
  rbiFlairAckNumber: string
}

export interface RbiFlaSummaryDto {
  totalReturns: number
  totalFdiNetAssetValueInr: number
  totalOdiFinancialCommitmentInr: number
  mandatoryReturnsCount: number
  overdueCount: number
}

export interface DtaaMfnEvaluationRequest {
  country: string
  baseTreatyRate: number
}

export interface DtaaMfnEvaluationDto {
  hasMfnClause: boolean
  mfnRate: number
  isCbdtNotificationMandatory: boolean
  guidanceNote: string
}

export interface PeExposureEvaluationRequest {
  hasPhysicalOffice: boolean
  personnelDaysInIndia: number
  hasAuthorityToConcludeContracts: boolean
  maintainsInventoryStock: boolean
  treatyCountry: string
}

export interface PeExposureEvaluationDto {
  isPeExposed: boolean
  peType: string
  assessmentSummary: string
}

// ----------------------------------------------------------------------
// Related Party Transactions & Section 188 / AS 18 / Ind AS 24 Desk (Sprint 36)
// ----------------------------------------------------------------------

export interface RelatedPartyEntityDto {
  id: string
  clientId: string
  clientName?: string
  name: string
  relationshipType: string
  pan: string
  cin: string
  directorOrKmpName: string
  natureOfInterest: string
  isActive: boolean
  transactionCount: number
  createdAt: string
  updatedAt?: string
}

export interface RelatedPartyTransactionDto {
  id: string
  clientId: string
  clientName?: string
  relatedPartyId: string
  relatedPartyName?: string
  relationshipType?: string
  financialYear: string
  transactionDate: string
  contractReference: string
  transactionType: string
  description: string
  transactionAmount: number
  currency: string
  annualTurnoverBenchmark: number
  netWorthBenchmark: number
  thresholdLimitAmount: number
  thresholdPercentage: number
  exceedsStatutoryThreshold: boolean
  isOrdinaryCourseOfBusiness: boolean
  isArmLength: boolean
  armLengthMethod: string
  benchmarkArmLengthPrice: number
  priceVariancePercentage: number
  auditCommitteeApprovalStatus: string
  auditCommitteeMeetingDate?: string
  omnibusApprovalId?: string
  boardResolutionDate?: string
  shareholdersResolutionDate?: string
  requiresShareholderApproval: boolean
  section40A2bRisk: boolean
  mbp4EnteredDate?: string
  outstandingBalanceAtYearEnd: number
  balanceType: string
  status: string
  createdAt: string
  updatedAt?: string
}

export interface RelatedPartyOmnibusApprovalDto {
  id: string
  clientId: string
  clientName?: string
  financialYear: string
  auditCommitteeMeetingDate: string
  title: string
  maximumApprovedLimit: number
  utilizedAmount: number
  approvalCriteria: string
  validityPeriodTo: string
  isActive: boolean
  createdAt: string
  updatedAt?: string
}

export interface RelatedPartySummaryDto {
  totalParties: number
  totalTransactions: number
  totalVolumeInr: number
  armLengthComplianceRate: number | null
  specialResolutionRequiredCount: number
  auditCommitteeApprovedCount: number
  sec40A2bRiskCount: number
  totalYearEndBalancesInr: number
}

export interface SaveRelatedPartyEntityRequest {
  clientId: string
  name: string
  relationshipType: string
  pan?: string
  cin?: string
  directorOrKmpName?: string
  natureOfInterest?: string
  isActive: boolean
}

export interface SaveRelatedPartyTransactionRequest {
  clientId: string
  relatedPartyId: string
  financialYear: string
  transactionDate: string
  contractReference?: string
  transactionType: string
  description?: string
  transactionAmount: number
  currency?: string
  annualTurnoverBenchmark: number
  netWorthBenchmark: number
  isOrdinaryCourseOfBusiness: boolean
  armLengthMethod?: string
  benchmarkArmLengthPrice: number
  auditCommitteeApprovalStatus?: string
  auditCommitteeMeetingDate?: string
  omnibusApprovalId?: string
  boardResolutionDate?: string
  shareholdersResolutionDate?: string
  mbp4EnteredDate?: string
  outstandingBalanceAtYearEnd: number
  balanceType?: string
}

export interface SaveOmnibusApprovalRequest {
  clientId: string
  financialYear: string
  auditCommitteeMeetingDate: string
  title: string
  maximumApprovedLimit: number
  approvalCriteria?: string
  validityPeriodTo: string
}

export interface ApproveTransactionRequest {
  approvalStatus: string
  meetingDate?: string
  omnibusApprovalId?: string
  boardDate?: string
  shareholdersDate?: string
}

export interface RelatedPartyReportsDto {
  mbp4RegisterText: string
  as18DisclosureNoteText: string
}

export const relatedPartyApi = {
  getSummary: (clientId?: string, fy?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.set('clientId', clientId)
    if (fy) params.set('fy', fy)
    const qs = params.toString()
    return api<RelatedPartySummaryDto>(`/api/related-party/summary${qs ? `?${qs}` : ''}`)
  },
  listEntities: (clientId?: string) =>
    api<RelatedPartyEntityDto[]>(`/api/related-party/entities${clientId ? `?clientId=${clientId}` : ''}`),
  getEntity: (id: string) =>
    api<RelatedPartyEntityDto>(`/api/related-party/entities/${id}`),
  createEntity: (req: SaveRelatedPartyEntityRequest) =>
    api<RelatedPartyEntityDto>('/api/related-party/entities', { method: 'POST', body: JSON.stringify(req) }),
  updateEntity: (id: string, req: SaveRelatedPartyEntityRequest) =>
    api<RelatedPartyEntityDto>(`/api/related-party/entities/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  deleteEntity: (id: string) =>
    api<void>(`/api/related-party/entities/${id}`, { method: 'DELETE' }),
  listTransactions: (clientId?: string, fy?: string, relatedPartyId?: string, status?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.set('clientId', clientId)
    if (fy) params.set('fy', fy)
    if (relatedPartyId) params.set('relatedPartyId', relatedPartyId)
    if (status) params.set('status', status)
    const qs = params.toString()
    return api<RelatedPartyTransactionDto[]>(`/api/related-party/transactions${qs ? `?${qs}` : ''}`)
  },
  getTransaction: (id: string) =>
    api<RelatedPartyTransactionDto>(`/api/related-party/transactions/${id}`),
  createTransaction: (req: SaveRelatedPartyTransactionRequest) =>
    api<RelatedPartyTransactionDto>('/api/related-party/transactions', { method: 'POST', body: JSON.stringify(req) }),
  updateTransaction: (id: string, req: SaveRelatedPartyTransactionRequest) =>
    api<RelatedPartyTransactionDto>(`/api/related-party/transactions/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  deleteTransaction: (id: string) =>
    api<void>(`/api/related-party/transactions/${id}`, { method: 'DELETE' }),
  approveTransaction: (id: string, req: ApproveTransactionRequest) =>
    api<RelatedPartyTransactionDto>(`/api/related-party/transactions/${id}/approve`, { method: 'POST', body: JSON.stringify(req) }),
  listOmnibus: (clientId?: string, fy?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.set('clientId', clientId)
    if (fy) params.set('fy', fy)
    const qs = params.toString()
    return api<RelatedPartyOmnibusApprovalDto[]>(`/api/related-party/omnibus${qs ? `?${qs}` : ''}`)
  },
  createOmnibus: (req: SaveOmnibusApprovalRequest) =>
    api<RelatedPartyOmnibusApprovalDto>('/api/related-party/omnibus', { method: 'POST', body: JSON.stringify(req) }),
  updateOmnibus: (id: string, req: SaveOmnibusApprovalRequest) =>
    api<RelatedPartyOmnibusApprovalDto>(`/api/related-party/omnibus/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  deleteOmnibus: (id: string) =>
    api<void>(`/api/related-party/omnibus/${id}`, { method: 'DELETE' }),
  getReports: (clientId: string, fy: string) =>
    api<RelatedPartyReportsDto>(`/api/related-party/reports?clientId=${clientId}&fy=${encodeURIComponent(fy)}`)
}


// -------------------------------------------------------------
// Sprint 39: Secretarial Audit & Form MR-3 Compliance Engine
// -------------------------------------------------------------

export interface SecretarialAuditSummaryDto {
  totalEngagements: number
  activeEngagements: number
  certifiedEngagements: number
  mandatoryApplicableCount: number
  totalQualificationsLogged: number
  delayedFilingsCount: number
  meetingIrregularitiesCount: number
  averageComplianceScore: number | null
}

export interface SecretarialAuditEngagementDto {
  id: string
  clientId: string
  clientName: string
  engagementReference: string
  title: string
  financialYear: string
  auditPeriodStart: string
  auditPeriodEnd: string
  cin: string
  companyType: string
  paidUpShareCapital: number
  turnover: number
  outstandingBorrowings: number
  isApplicable: boolean
  applicabilityReason: string
  auditStatus: string
  auditorName: string
  auditorFirmName: string
  membershipType: string
  membershipNumber: string
  certificateOfPracticeNumber: string
  peerReviewCertificateNumber: string
  udin?: string
  certifiedAt?: string
  certifiedBy?: string
  totalChecklistCount: number
  compliedCount: number
  notCompliedCount: number
  partiallyCompliedCount: number
  notApplicableCount: number
  qualificationsCount: number
  overallComplianceScore: number | null
  totalFilingsAudited: number
  filingsDelayedCount: number
  totalMeetingsAudited: number
  meetingDeficienciesCount: number
  formMR3ReportText?: string
  createdAt: string
  updatedAt?: string
}

export interface SecretarialChecklistItemDto {
  id: string
  engagementId: string
  statuteCategory: string
  clauseCode: string
  subjectArea: string
  statutoryRequirement: string
  complianceStatus: string
  auditorRemarks: string
  isQualification: boolean
  deviationRisk: string
  targetCompletionDate?: string
  actionOwner?: string
  createdAt: string
  updatedAt?: string
}

export interface McaFormFilingAuditDto {
  id: string
  engagementId: string
  formName: string
  description: string
  eventDate: string
  statutoryDaysAllowed: number
  statutoryDueDate: string
  actualFilingDate?: string
  srn: string
  filingStatus: string
  delayDays: number
  additionalFeePaid: number
  auditorRemarks: string
  createdAt: string
}

export interface BoardMeetingAuditRecordDto {
  id: string
  engagementId: string
  meetingType: string
  meetingDate: string
  previousMeetingDate?: string
  gapFromPreviousMeetingDays?: number
  isGapCompliant: boolean
  noticeDispatchDate?: string
  noticeDaysGiven?: number
  isNoticeCompliant: boolean
  totalMembersCount: number
  attendedMembersCount: number
  quorumRequiredCount: number
  isQuorumCompliant: boolean
  independentDirectorsAttended: number
  secretarialStandardComplied: boolean
  auditorRemarks: string
  createdAt: string
}

export interface SaveEngagementRequest {
  clientId: string
  engagementReference: string
  title: string
  financialYear: string
  auditPeriodStart: string
  auditPeriodEnd: string
  cin: string
  companyType: string
  paidUpShareCapital: number
  turnover: number
  outstandingBorrowings: number
  auditorName: string
  auditorFirmName: string
  membershipType: string
  membershipNumber: string
  certificateOfPracticeNumber: string
  peerReviewCertificateNumber: string
}

export interface CertifyEngagementRequest {
  udin: string
  certifiedBy: string
}

export interface SaveChecklistItemRequest {
  statuteCategory: string
  clauseCode: string
  subjectArea: string
  statutoryRequirement: string
  complianceStatus: string
  auditorRemarks: string
  isQualification: boolean
  deviationRisk: string
  targetCompletionDate?: string
  actionOwner?: string
}

export interface BatchChecklistUpdateItem {
  id: string
  complianceStatus: string
  auditorRemarks: string
  isQualification: boolean
  deviationRisk: string
}

export interface BatchUpdateChecklistRequest {
  items: BatchChecklistUpdateItem[]
}

export interface SaveMcaFilingRequest {
  formName: string
  description: string
  eventDate: string
  statutoryDaysAllowed: number
  actualFilingDate?: string
  srn: string
  additionalFeePaid: number
  auditorRemarks: string
}

export interface SaveBoardMeetingAuditRequest {
  meetingType: string
  meetingDate: string
  previousMeetingDate?: string
  noticeDispatchDate?: string
  totalMembersCount: number
  attendedMembersCount: number
  independentDirectorsAttended: number
  secretarialStandardComplied: boolean
  auditorRemarks: string
}

export interface ApplicabilityCheckRequest {
  companyType: string
  paidUpShareCapital: number
  turnover: number
  outstandingBorrowings: number
}

export interface ApplicabilityCheckResult {
  isApplicable: boolean
  reason: string
  thresholdsExceeded: string[]
}

export const secretarialAuditApi = {
  getSummary: (clientId?: string, financialYear?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.set('clientId', clientId)
    if (financialYear) params.set('financialYear', financialYear)
    const qs = params.toString()
    return api<SecretarialAuditSummaryDto>(`/api/secretarial-audit/summary${qs ? `?${qs}` : ''}`)
  },

  checkApplicability: (req: ApplicabilityCheckRequest) =>
    api<ApplicabilityCheckResult>('/api/secretarial-audit/check-applicability', {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  listEngagements: (clientId?: string, financialYear?: string, status?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.set('clientId', clientId)
    if (financialYear) params.set('financialYear', financialYear)
    if (status && status !== 'All') params.set('status', status)
    const qs = params.toString()
    return api<SecretarialAuditEngagementDto[]>(`/api/secretarial-audit/engagements${qs ? `?${qs}` : ''}`)
  },

  getEngagement: (id: string) =>
    api<SecretarialAuditEngagementDto>(`/api/secretarial-audit/engagements/${id}`),

  createEngagement: (req: SaveEngagementRequest) =>
    api<SecretarialAuditEngagementDto>('/api/secretarial-audit/engagements', {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  updateEngagement: (id: string, req: SaveEngagementRequest) =>
    api<SecretarialAuditEngagementDto>(`/api/secretarial-audit/engagements/${id}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),

  deleteEngagement: (id: string) =>
    api<void>(`/api/secretarial-audit/engagements/${id}`, { method: 'DELETE' }),

  certifyEngagement: (id: string, req: CertifyEngagementRequest) =>
    api<SecretarialAuditEngagementDto>(`/api/secretarial-audit/engagements/${id}/certify`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  generateMR3: (id: string) =>
    api<{ reportText: string }>(`/api/secretarial-audit/engagements/${id}/generate-mr3`, {
      method: 'POST',
    }),

  listChecklist: (engagementId: string, category?: string, status?: string) => {
    const params = new URLSearchParams()
    if (category && category !== 'All') params.set('category', category)
    if (status && status !== 'All') params.set('status', status)
    const qs = params.toString()
    return api<SecretarialChecklistItemDto[]>(`/api/secretarial-audit/engagements/${engagementId}/checklist${qs ? `?${qs}` : ''}`)
  },

  createChecklistItem: (engagementId: string, req: SaveChecklistItemRequest) =>
    api<SecretarialChecklistItemDto>(`/api/secretarial-audit/engagements/${engagementId}/checklist`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  updateChecklistItem: (engagementId: string, itemId: string, req: SaveChecklistItemRequest) =>
    api<SecretarialChecklistItemDto>(`/api/secretarial-audit/engagements/${engagementId}/checklist/${itemId}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),

  deleteChecklistItem: (engagementId: string, itemId: string) =>
    api<void>(`/api/secretarial-audit/engagements/${engagementId}/checklist/${itemId}`, { method: 'DELETE' }),

  batchUpdateChecklist: (engagementId: string, req: BatchUpdateChecklistRequest) =>
    api<{ updatedCount: number }>(`/api/secretarial-audit/engagements/${engagementId}/checklist/batch`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  listFilings: (engagementId: string) =>
    api<McaFormFilingAuditDto[]>(`/api/secretarial-audit/engagements/${engagementId}/filings`),

  createFiling: (engagementId: string, req: SaveMcaFilingRequest) =>
    api<McaFormFilingAuditDto>(`/api/secretarial-audit/engagements/${engagementId}/filings`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  updateFiling: (engagementId: string, filingId: string, req: SaveMcaFilingRequest) =>
    api<McaFormFilingAuditDto>(`/api/secretarial-audit/engagements/${engagementId}/filings/${filingId}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),

  deleteFiling: (engagementId: string, filingId: string) =>
    api<void>(`/api/secretarial-audit/engagements/${engagementId}/filings/${filingId}`, { method: 'DELETE' }),

  listMeetings: (engagementId: string) =>
    api<BoardMeetingAuditRecordDto[]>(`/api/secretarial-audit/engagements/${engagementId}/meetings`),

  createMeeting: (engagementId: string, req: SaveBoardMeetingAuditRequest) =>
    api<BoardMeetingAuditRecordDto>(`/api/secretarial-audit/engagements/${engagementId}/meetings`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  updateMeeting: (engagementId: string, meetingId: string, req: SaveBoardMeetingAuditRequest) =>
    api<BoardMeetingAuditRecordDto>(`/api/secretarial-audit/engagements/${engagementId}/meetings/${meetingId}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),

  deleteMeeting: (engagementId: string, meetingId: string) =>
    api<void>(`/api/secretarial-audit/engagements/${engagementId}/meetings/${meetingId}`, { method: 'DELETE' }),
}

// -------------------------------------------------------------
// Sprint 40: Transfer Pricing Study & Form 3CEB Certification Desk
// -------------------------------------------------------------

export interface TransferPricingSummaryDto {
  totalStudies: number
  activeStudies: number
  certifiedStudies: number
  totalAssociatedEnterprises: number
  totalInternationalTransactions: number
  totalInternationalVolumeInr: number
  totalSdtTransactions: number
  totalSdtVolumeInr: number
  totalAlpAdjustmentsCount: number
  totalAlpAdjustmentAmount: number
}

export interface TransferPricingStudyDto {
  id: string
  clientId: string
  clientName: string
  studyReference: string
  title: string
  financialYear: string
  assessmentYear: string
  auditPeriodStart: string
  auditPeriodEnd: string
  rule10DDocumentationMaintained: boolean
  rule10DDocumentationPath: string
  studyStatus: string
  accountantName: string
  accountantFirmName: string
  membershipNumber: string
  firmRegistrationNumber: string
  udin?: string
  certifiedAt?: string
  certifiedBy?: string
  totalAssociatedEnterprisesCount: number
  totalInternationalTransactionsCount: number
  totalInternationalInrValue: number
  totalSdtTransactionsCount: number
  totalSdtInrValue: number
  totalAlpAdjustmentsCount: number
  totalAlpAdjustmentAmount: number
  transactionsWithinToleranceCount: number
  transactionsOutsideToleranceCount: number
  form3CebReportText?: string
  createdAt: string
  updatedAt?: string
}

export interface AssociatedEnterpriseDto {
  id: string
  studyId: string
  enterpriseName: string
  countryOfResidence: string
  countryCode: string
  taxIdentificationNumber: string
  registeredAddress: string
  relationshipSection: string
  ownershipPercentage: number
  briefActivityDescription: string
  createdAt: string
}

export interface TransferPricingTransactionDto {
  id: string
  studyId: string
  associatedEnterpriseId?: string
  associatedEnterpriseName?: string
  associatedEnterpriseCountry?: string
  transactionCategory: string
  clauseNumber: number
  descriptionOfTransaction: string
  currencyCode: string
  foreignCurrencyAmount: number
  exchangeRate: number
  inrValue: number
  mostAppropriateMethod: string
  profitLevelIndicator: string
  testedPartyCostBase: number
  testedPartyMargin: number
  comparablesCount: number
  benchmarkRangeMin: number
  benchmarkRangeMax: number
  benchmarkMedianOrMean: number
  toleranceBandPercentage: number
  isWithinArmLength: boolean
  alpAdjustmentAmount: number
  methodSelectionRationale: string
  documentationReference: string
  createdAt: string
  updatedAt?: string
}

export interface ComparableBenchmarkDto {
  id: string
  studyId: string
  transactionId?: string
  comparableCompanyName: string
  cinOrIdentifier: string
  financialYear: string
  operatingRevenue: number
  operatingCost: number
  operatingProfit: number
  calculatedMarginPercentage: number
  weight: number
  isAccepted: boolean
  rejectionReason?: string
  createdAt: string
}

export interface SaveStudyRequest {
  clientId: string
  studyReference: string
  title: string
  financialYear: string
  assessmentYear: string
  auditPeriodStart: string
  auditPeriodEnd: string
  rule10DDocumentationMaintained: boolean
  rule10DDocumentationPath: string
  accountantName: string
  accountantFirmName: string
  membershipNumber: string
  firmRegistrationNumber: string
}

export interface CertifyStudyRequest {
  udin: string
  certifiedBy: string
}

export interface SaveEnterpriseRequest {
  enterpriseName: string
  countryOfResidence: string
  countryCode: string
  taxIdentificationNumber: string
  registeredAddress: string
  relationshipSection: string
  ownershipPercentage: number
  briefActivityDescription: string
}

export interface SaveTransactionRequest {
  associatedEnterpriseId?: string
  transactionCategory: string
  clauseNumber: number
  descriptionOfTransaction: string
  currencyCode: string
  foreignCurrencyAmount: number
  exchangeRate: number
  mostAppropriateMethod: string
  profitLevelIndicator: string
  testedPartyCostBase: number
  testedPartyMargin: number
  toleranceBandPercentage: number
  methodSelectionRationale: string
  documentationReference: string
}

export interface SaveComparableRequest {
  transactionId?: string
  comparableCompanyName: string
  cinOrIdentifier: string
  financialYear: string
  operatingRevenue: number
  operatingCost: number
  operatingProfit: number
  weight: number
  isAccepted: boolean
  rejectionReason?: string
}

export interface BenchmarkCalculationRequest {
  comparableMargins: number[]
  toleranceBandPercentage: number
}

export interface BenchmarkCalculationResult {
  useRange: boolean
  dataCount: number
  rangeMin: number
  rangeMax: number
  medianOrMean: number
  explanation: string
}

export const transferPricingApi = {
  getSummary: (clientId?: string, financialYear?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.set('clientId', clientId)
    if (financialYear) params.set('financialYear', financialYear)
    const qs = params.toString()
    return api<TransferPricingSummaryDto>(`/api/transfer-pricing/summary${qs ? `?${qs}` : ''}`)
  },

  calculateBenchmark: (req: BenchmarkCalculationRequest) =>
    api<BenchmarkCalculationResult>('/api/transfer-pricing/calculate-benchmark', {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  listStudies: (clientId?: string, financialYear?: string, status?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.set('clientId', clientId)
    if (financialYear) params.set('financialYear', financialYear)
    if (status && status !== 'All') params.set('status', status)
    const qs = params.toString()
    return api<TransferPricingStudyDto[]>(`/api/transfer-pricing/studies${qs ? `?${qs}` : ''}`)
  },

  getStudy: (id: string) =>
    api<TransferPricingStudyDto>(`/api/transfer-pricing/studies/${id}`),

  createStudy: (req: SaveStudyRequest) =>
    api<TransferPricingStudyDto>('/api/transfer-pricing/studies', {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  updateStudy: (id: string, req: SaveStudyRequest) =>
    api<TransferPricingStudyDto>(`/api/transfer-pricing/studies/${id}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),

  deleteStudy: (id: string) =>
    api<void>(`/api/transfer-pricing/studies/${id}`, { method: 'DELETE' }),

  certifyStudy: (id: string, req: CertifyStudyRequest) =>
    api<TransferPricingStudyDto>(`/api/transfer-pricing/studies/${id}/certify`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  generate3CEB: (id: string) =>
    api<{ reportText: string }>(`/api/transfer-pricing/studies/${id}/generate-3ceb`, {
      method: 'POST',
    }),

  listEnterprises: (studyId: string) =>
    api<AssociatedEnterpriseDto[]>(`/api/transfer-pricing/studies/${studyId}/enterprises`),

  createEnterprise: (studyId: string, req: SaveEnterpriseRequest) =>
    api<AssociatedEnterpriseDto>(`/api/transfer-pricing/studies/${studyId}/enterprises`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  updateEnterprise: (studyId: string, aeId: string, req: SaveEnterpriseRequest) =>
    api<AssociatedEnterpriseDto>(`/api/transfer-pricing/studies/${studyId}/enterprises/${aeId}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),

  deleteEnterprise: (studyId: string, aeId: string) =>
    api<void>(`/api/transfer-pricing/studies/${studyId}/enterprises/${aeId}`, { method: 'DELETE' }),

  listTransactions: (studyId: string) =>
    api<TransferPricingTransactionDto[]>(`/api/transfer-pricing/studies/${studyId}/transactions`),

  createTransaction: (studyId: string, req: SaveTransactionRequest) =>
    api<TransferPricingTransactionDto>(`/api/transfer-pricing/studies/${studyId}/transactions`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  updateTransaction: (studyId: string, txId: string, req: SaveTransactionRequest) =>
    api<TransferPricingTransactionDto>(`/api/transfer-pricing/studies/${studyId}/transactions/${txId}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),

  deleteTransaction: (studyId: string, txId: string) =>
    api<void>(`/api/transfer-pricing/studies/${studyId}/transactions/${txId}`, { method: 'DELETE' }),

  listComparables: (studyId: string) =>
    api<ComparableBenchmarkDto[]>(`/api/transfer-pricing/studies/${studyId}/comparables`),

  createComparable: (studyId: string, req: SaveComparableRequest) =>
    api<ComparableBenchmarkDto>(`/api/transfer-pricing/studies/${studyId}/comparables`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  updateComparable: (studyId: string, compId: string, req: SaveComparableRequest) =>
    api<ComparableBenchmarkDto>(`/api/transfer-pricing/studies/${studyId}/comparables/${compId}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),

  deleteComparable: (studyId: string, compId: string) =>
    api<void>(`/api/transfer-pricing/studies/${studyId}/comparables/${compId}`, { method: 'DELETE' }),
}

// -------------------------------------------------------------
// Sprint 41: Cost Audit & Form CRA-1 to CRA-4 Desk (Companies Act Sec 148 / Cost Records Rules 2014)
// -------------------------------------------------------------

export type CostAuditSummaryDto = {
  totalEngagements: number
  activeAudits: number
  certifiedAudits: number
  regulatedSectorsCount: number
  nonRegulatedSectorsCount: number
  overdueFilingsCount: number
  totalAuditedProductionInr: number
  totalCostProfitInr: number
  totalUnreconciledDifferenceInr: number
  averageRecordsComplianceScorePct: number | null
}

export type CostRecordHeadDto = {
  id: string
  engagementId: string
  headCode: string
  headName: string
  ruleReference: string
  status: string
  recordMaintenanceSystem: string
  verificationNotes?: string | null
  deficiencyOrAnomaly?: string | null
  correctiveActionRequired?: string | null
  createdAt: string
  updatedAt?: string | null
}

export type ProductCostStatementDto = {
  id: string
  engagementId: string
  productCode: string
  productName: string
  ctaHeading: string
  unitOfMeasurement: string
  installedCapacity: number
  availableCapacity: number
  actualProduction: number
  capacityUtilizationPct: number
  directMaterialsCost: number
  directLaborCost: number
  utilitiesCost: number
  otherDirectExpenses: number
  primeCost: number
  worksOverheads: number
  worksCost: number
  qualityControlCost: number
  rndExpenses: number
  administrationOverheads: number
  openingWipCost: number
  closingWipCost: number
  costOfProduction: number
  openingFinishedGoodsCost: number
  closingFinishedGoodsCost: number
  sellingAndDistributionOverheads: number
  costOfSales: number
  netSalesRealization: number
  productMarginInr: number
  productMarginPct: number
  unitCostOfSales: number
  unitSalesRealization: number
  unitMarginInr: number
  createdAt: string
  updatedAt?: string | null
}

export type CostAuditReconciliationItemDto = {
  id: string
  engagementId: string
  itemType: string
  description: string
  amountInr: number
  impact: string
  financialScheduleRef?: string | null
  notes?: string | null
  createdAt: string
  updatedAt?: string | null
}

export type CostAuditEngagementDto = {
  id: string
  clientId: string
  clientName: string
  engagementReference: string
  financialYear: string
  periodStart: string
  periodEnd: string
  sectorType: string
  sectorCategory: string
  overallTurnoverInr: number
  productTurnoverInr: number
  exportTurnoverInr: number
  isExportExempt: boolean
  isSezExempt: boolean
  isCaptivePowerExempt: boolean
  isCostRecordsApplicable: boolean
  isCostAuditApplicable: boolean
  applicabilityReasoning: string
  boardResolutionDate?: string | null
  fyCommencementDate?: string | null
  auditCommitteeRecommended: boolean
  costAuditorName: string
  costAuditorFirmName: string
  costAuditorMembershipNo: string
  costAuditorFirmRegNo: string
  cra2FilingDueDate?: string | null
  cra2FilingStatus: string
  cra2Srn?: string | null
  cra2FiledDate?: string | null
  auditStatus: string
  auditorOpinion: string
  reservationsQualifications?: string | null
  observationsSuggestions?: string | null
  udin?: string | null
  certifiedAt?: string | null
  certifiedBy?: string | null
  costAuditReportText?: string | null
  cra3HandoverDate?: string | null
  cra4FilingDueDate?: string | null
  cra4FilingStatus: string
  cra4Srn?: string | null
  cra4FiledDate?: string | null
  cra4XbrlValidated: boolean
  totalProductsCount: number
  totalProductionValueInr: number
  totalCostOfSalesInr: number
  totalSalesRealizationInr: number
  totalCostProfitInr: number
  auditedFinancialProfitInr: number
  reconciledFinancialProfitInr: number
  netReconciliationDifferenceInr: number
  recordsComplianceScorePct: number | null
  createdAt: string
  updatedAt?: string | null
  recordHeads: CostRecordHeadDto[]
  productStatements: ProductCostStatementDto[]
  reconciliationItems: CostAuditReconciliationItemDto[]
}

export type CostAuditApplicabilityRequest = {
  sectorType: string
  overallTurnoverInr: number
  productTurnoverInr: number
  exportTurnoverInr: number
  isSezUnit: boolean
  isCaptivePower: boolean
}

export type CostAuditApplicabilityResult = {
  isCostRecordsApplicable: boolean
  isCostAuditApplicable: boolean
  isExportExempt: boolean
  reasoning: string
}

export type MaterialVarianceRequest = {
  standardQuantity: number
  actualQuantity: number
  standardPrice: number
  actualPrice: number
}

export type MaterialVarianceResult = {
  priceVariance: number
  usageVariance: number
  totalCostVariance: number
}

export type CreateCostAuditEngagementRequest = {
  clientId: string
  engagementReference: string
  financialYear: string
  periodStart: string
  periodEnd: string
  sectorType: string
  sectorCategory: string
  overallTurnoverInr: number
  productTurnoverInr: number
  exportTurnoverInr: number
  isSezExempt: boolean
  isCaptivePowerExempt: boolean
  boardResolutionDate?: string | null
  fyCommencementDate?: string | null
  auditCommitteeRecommended: boolean
  costAuditorName: string
  costAuditorFirmName: string
  costAuditorMembershipNo: string
  costAuditorFirmRegNo: string
  auditedFinancialProfitInr: number
  seedDefaultHeads?: boolean
}

export type UpdateCostAuditEngagementRequest = {
  engagementReference: string
  financialYear: string
  periodStart: string
  periodEnd: string
  sectorType: string
  sectorCategory: string
  overallTurnoverInr: number
  productTurnoverInr: number
  exportTurnoverInr: number
  isSezExempt: boolean
  isCaptivePowerExempt: boolean
  boardResolutionDate?: string | null
  fyCommencementDate?: string | null
  auditCommitteeRecommended: boolean
  costAuditorName: string
  costAuditorFirmName: string
  costAuditorMembershipNo: string
  costAuditorFirmRegNo: string
  auditedFinancialProfitInr: number
  auditorOpinion: string
  reservationsQualifications?: string | null
  observationsSuggestions?: string | null
  auditStatus: string
}

export type CreateProductCostStatementRequest = {
  productCode: string
  productName: string
  ctaHeading: string
  unitOfMeasurement: string
  installedCapacity: number
  availableCapacity: number
  actualProduction: number
  directMaterialsCost: number
  directLaborCost: number
  utilitiesCost: number
  otherDirectExpenses: number
  worksOverheads: number
  qualityControlCost: number
  rndExpenses: number
  administrationOverheads: number
  openingWipCost: number
  closingWipCost: number
  openingFinishedGoodsCost: number
  closingFinishedGoodsCost: number
  sellingAndDistributionOverheads: number
  netSalesRealization: number
}

export type UpdateProductCostStatementRequest = CreateProductCostStatementRequest

export type CreateReconciliationItemRequest = {
  itemType: string
  description: string
  amountInr: number
  impact: string
  financialScheduleRef?: string | null
  notes?: string | null
}

export type UpdateReconciliationItemRequest = CreateReconciliationItemRequest

export type UpdateRecordHeadRequest = {
  status: string
  recordMaintenanceSystem: string
  verificationNotes?: string | null
  deficiencyOrAnomaly?: string | null
  correctiveActionRequired?: string | null
}

export type RecordCra2FilingRequest = {
  cra2Srn: string
  cra2FiledDate: string
  cra2FilingStatus: string
}

export type RecordCra4FilingRequest = {
  cra4Srn: string
  cra4FiledDate: string
  cra4FilingStatus: string
  cra4XbrlValidated: boolean
}

export type CostAuditCertifyRequest = {
  udin: string
  certifiedBy: string
}

export const costAuditApi = {
  summary: (clientId?: string, fy?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (fy) p.set('financialYear', fy)
    const qs = p.toString()
    return api<CostAuditSummaryDto>(`/api/cost-audit/summary${qs ? `?${qs}` : ''}`)
  },

  checkApplicability: (req: CostAuditApplicabilityRequest) =>
    api<CostAuditApplicabilityResult>('/api/cost-audit/applicability-check', {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  calculateVariance: (req: MaterialVarianceRequest) =>
    api<MaterialVarianceResult>('/api/cost-audit/variance-calculate', {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  listEngagements: (clientId?: string, fy?: string, status?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (fy) p.set('financialYear', fy)
    if (status) p.set('auditStatus', status)
    const qs = p.toString()
    return api<CostAuditEngagementDto[]>(`/api/cost-audit/engagements${qs ? `?${qs}` : ''}`)
  },

  getEngagement: (id: string) =>
    api<CostAuditEngagementDto>(`/api/cost-audit/engagements/${id}`),

  createEngagement: (req: CreateCostAuditEngagementRequest) =>
    api<CostAuditEngagementDto>('/api/cost-audit/engagements', {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  updateEngagement: (id: string, req: UpdateCostAuditEngagementRequest) =>
    api<CostAuditEngagementDto>(`/api/cost-audit/engagements/${id}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),

  deleteEngagement: (id: string) =>
    api<void>(`/api/cost-audit/engagements/${id}`, { method: 'DELETE' }),

  seedHeads: (id: string) =>
    api<CostAuditEngagementDto>(`/api/cost-audit/engagements/${id}/seed-heads`, {
      method: 'POST',
    }),

  updateHead: (id: string, headId: string, req: UpdateRecordHeadRequest) =>
    api<CostAuditEngagementDto>(`/api/cost-audit/engagements/${id}/heads/${headId}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),

  addProduct: (id: string, req: CreateProductCostStatementRequest) =>
    api<CostAuditEngagementDto>(`/api/cost-audit/engagements/${id}/products`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  updateProduct: (id: string, productId: string, req: UpdateProductCostStatementRequest) =>
    api<CostAuditEngagementDto>(`/api/cost-audit/engagements/${id}/products/${productId}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),

  deleteProduct: (id: string, productId: string) =>
    api<CostAuditEngagementDto>(`/api/cost-audit/engagements/${id}/products/${productId}`, {
      method: 'DELETE',
    }),

  addReconciliation: (id: string, req: CreateReconciliationItemRequest) =>
    api<CostAuditEngagementDto>(`/api/cost-audit/engagements/${id}/reconciliation`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  updateReconciliation: (id: string, itemId: string, req: UpdateReconciliationItemRequest) =>
    api<CostAuditEngagementDto>(`/api/cost-audit/engagements/${id}/reconciliation/${itemId}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),

  deleteReconciliation: (id: string, itemId: string) =>
    api<CostAuditEngagementDto>(`/api/cost-audit/engagements/${id}/reconciliation/${itemId}`, {
      method: 'DELETE',
    }),

  recordCra2: (id: string, req: RecordCra2FilingRequest) =>
    api<CostAuditEngagementDto>(`/api/cost-audit/engagements/${id}/cra2-filing`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  recordCra4: (id: string, req: RecordCra4FilingRequest) =>
    api<CostAuditEngagementDto>(`/api/cost-audit/engagements/${id}/cra4-filing`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  generateCra3: (id: string) =>
    api<CostAuditEngagementDto>(`/api/cost-audit/engagements/${id}/generate-cra3`, {
      method: 'POST',
    }),

  certify: (id: string, req: CostAuditCertifyRequest) =>
    api<CostAuditEngagementDto>(`/api/cost-audit/engagements/${id}/certify`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),
}

