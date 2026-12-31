import { api } from './client.ts'

// -------------------------------------------------------------
// Sprint 16: GST 2A/2B Reconciliation Types
// -------------------------------------------------------------

export type PurchaseRegisterInvoice = {
  supplierGstin: string
  supplierName?: string | null
  invoiceNumber: string
  invoiceDate?: string | null
  invoiceType?: string | null
  taxableValue: number
  cgst: number
  sgst: number
  igst: number
  cess: number
}

export type Gstr2BInvoice = {
  supplierGstin: string
  supplierName?: string | null
  invoiceNumber: string
  invoiceDate?: string | null
  invoiceType?: string | null
  taxableValue: number
  cgst: number
  sgst: number
  igst: number
  cess: number
  itcAvailable?: boolean | null
  ineligibleReason?: string | null
}

export type RunReconciliationRequest = {
  clientId: string
  returnPeriod: string
  financialYear: string
  toleranceAmount?: number | null
  purchaseInvoices: PurchaseRegisterInvoice[]
  gstr2BInvoices: Gstr2BInvoice[]
  notes?: string | null
}

export type GstReconciliationBatchDto = {
  id: string
  clientId: string
  clientName?: string | null
  returnPeriod: string
  financialYear: string
  status: string
  toleranceAmount: number
  purchaseRegisterCount: number
  gstr2BCount: number
  matchedCount: number
  matchedWithToleranceCount: number
  missingIn2BCount: number
  missingInBooksCount: number
  mismatchedTaxCount: number
  totalPrTaxable: number
  totalPrTax: number
  total2BTaxable: number
  total2BTax: number
  totalItcEligible: number
  totalItcIneligible: number
  notes?: string | null
  createdAt: string
}

export type GstReconciliationItemDto = {
  id: string
  batchId: string
  supplierGstin: string
  supplierName?: string | null
  invoiceNumber: string
  normalizedInvoiceNumber: string
  invoiceDate?: string | null
  invoiceType: string
  prTaxableValue: number
  prCgst: number
  prSgst: number
  prIgst: number
  prCess: number
  gstr2BTaxableValue: number
  gstr2BCgst: number
  gstr2BSgst: number
  gstr2BIgst: number
  gstr2BCess: number
  matchStatus: string
  itcEligibility: string
  taxDifference: number
  notes?: string | null
  createdAt: string
}

export type GstReconciliationSummaryDto = {
  totalBatches: number
  totalInvoicesReconciled: number
  totalMatchedCount: number
  totalMissingIn2BCount: number
  totalMissingInBooksCount: number
  totalItcEligible: number
  totalItcAtRisk: number
}

export const gstApi = {
  summary: () => api<GstReconciliationSummaryDto>('/api/gst/summary'),
  listBatches: (clientId?: string, fy?: string, rp?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (fy) p.set('financialYear', fy)
    if (rp) p.set('returnPeriod', rp)
    const qs = p.toString()
    return api<GstReconciliationBatchDto[]>(`/api/gst/batches${qs ? `?${qs}` : ''}`)
  },
  getBatch: (id: string) => api<GstReconciliationBatchDto>(`/api/gst/batches/${id}`),
  reconcile: (req: RunReconciliationRequest) => api<GstReconciliationBatchDto>('/api/gst/reconcile', { method: 'POST', body: JSON.stringify(req) }),
  listItems: (batchId: string, matchStatus?: string) => {
    const p = new URLSearchParams()
    if (matchStatus) p.set('matchStatus', matchStatus)
    const qs = p.toString()
    return api<GstReconciliationItemDto[]>(`/api/gst/batches/${batchId}/items${qs ? `?${qs}` : ''}`)
  },
  deleteBatch: (id: string) => api<void>(`/api/gst/batches/${id}`, { method: 'DELETE' }),
  reconcileJson: (req: {
    clientId: string
    returnPeriod: string
    financialYear: string
    gstr2bJson: string
    purchaseInvoices: PurchaseRegisterInvoice[]
    toleranceAmount?: number
    notes?: string
  }) => api<GstReconciliationBatchDto>('/api/gst/reconcile-json', { method: 'POST', body: JSON.stringify(req) }),
}


export type Gstr9ReturnDto = {
  id: string
  clientId: string
  clientName: string
  financialYear: string
  gstin: string
  legalName: string
  tradeName?: string | null
  aggregateTurnover: number
  isGstr9Mandatory: boolean
  isGstr9cMandatory: boolean
  exemptionStatus: string
  status: 'Draft' | 'Reconciled' | 'Certified' | 'Filed'
  outwardTaxableSupplies: number
  outwardExemptedSupplies: number
  totalTurnover: number
  itcAvailed3b: number
  itcCategorizedB2b: number
  itcReversed: number
  netItcAvailed: number
  itcAsPer2a: number
  itcReconciledVariance: number
  totalTaxPayable: number
  taxPaidCash: number
  taxPaidItc: number
  shortfallTax: number
  previousFyAmendmentsTax: number
  arn?: string | null
  filedAt?: string | null
  notes?: string | null
  tableEntriesCount: number
  hasGstr9c: boolean
  gstr9cStatus?: 'Draft' | 'UnderReview' | 'Certified' | null
  drc03Pending: boolean
  createdAt: string
}

export type Gstr9TableEntryDto = {
  id: string
  gstr9ReturnId: string
  tableSection: string
  rowCode: string
  description: string
  taxableValue: number
  igstAmount: number
  cgstAmount: number
  sgstAmount: number
  cessAmount: number
  totalTax: number
}

export type Gstr9cDiscrepancyDto = {
  id: string
  gstr9cId: string
  category: string
  tableRef: string
  description: string
  discrepancyAmount: number
  taxImpact: number
  auditorRecommendation?: string | null
  isResolved: boolean
  resolutionNotes?: string | null
  createdAt: string
}

export type Gstr9cReconciliationDto = {
  id: string
  gstr9ReturnId: string
  clientId: string
  financialYear: string
  auditedGrossTurnover: number
  unbilledRevenueStart: number
  unadjustedAdvancesEnd: number
  deemedSupplies: number
  creditNotesAfterFy: number
  tradeDiscountsDisallowed: number
  unbilledRevenueEnd: number
  unadjustedAdvancesStart: number
  otherTurnoverAdjustments: number
  reconciledTurnover: number
  turnoverAsPerGstr9: number
  unreconciledTurnoverVariance: number
  exemptedNilTurnover: number
  zeroRatedWopTurnover: number
  rcmOutwardTurnover: number
  reconciledTaxableTurnover: number
  taxableTurnoverGstr9: number
  unreconciledTaxableVariance: number
  additionalTaxPayable: number
  additionalInterestPayable: number
  additionalPenaltyPayable: number
  totalAdditionalPayable: number
  bookItcTotal: number
  gstr9ItcTotal: number
  unreconciledItcVariance: number
  certificationStatus: 'Draft' | 'UnderReview' | 'Certified'
  auditorName?: string | null
  auditorMembershipNo?: string | null
  auditorFirmRegNo?: string | null
  udin?: string | null
  certifiedAt?: string | null
  auditorRemarks?: string | null
  drc03Arn?: string | null
  drc03Date?: string | null
  drc03PaidAmount: number
  drc03PaymentMode?: string | null
  isDrc03Completed: boolean
  discrepancies: Gstr9cDiscrepancyDto[]
}

export type CompileGstr9ReturnRequest = {
  clientId: string
  financialYear: string
  aggregateTurnover: number
  outwardTaxableSupplies: number
  outwardExemptedSupplies: number
  rcmInwardSupplies: number
  itcAvailed3b: number
  itcCategorizedB2b: number
  itcReversed: number
  itcAsPer2a: number
  itcSubsequentFy: number
  totalTaxPayable: number
  taxPaidCash: number
  taxPaidItc: number
  previousFyAmendmentsTax: number
  notes?: string | null
}

export type UpdateGstr9ReturnRequest = {
  aggregateTurnover: number
  outwardTaxableSupplies: number
  outwardExemptedSupplies: number
  rcmInwardSupplies: number
  itcAvailed3b: number
  itcCategorizedB2b: number
  itcReversed: number
  itcAsPer2a: number
  itcSubsequentFy: number
  totalTaxPayable: number
  taxPaidCash: number
  taxPaidItc: number
  previousFyAmendmentsTax: number
  notes?: string | null
}

export type ReconcileGstr9cRequest = {
  auditedGrossTurnover: number
  unbilledRevenueStart: number
  unadjustedAdvancesEnd: number
  deemedSupplies: number
  creditNotesAfterFy: number
  tradeDiscountsDisallowed: number
  unbilledRevenueEnd: number
  unadjustedAdvancesStart: number
  otherTurnoverAdjustments: number
  exemptedNilTurnover: number
  zeroRatedWopTurnover: number
  rcmOutwardTurnover: number
  additionalTaxPayable: number
  additionalInterestPayable: number
  additionalPenaltyPayable: number
  bookItcTotal: number
  auditorRemarks?: string | null
}

export type AddDiscrepancyRequest = {
  category: string
  tableRef: string
  description: string
  discrepancyAmount: number
  taxImpact: number
  auditorRecommendation?: string | null
}

export type ResolveDiscrepancyRequest = {
  resolutionNotes: string
}

export type CertifyGstr9cRequest = {
  auditorName: string
  auditorMembershipNo: string
  auditorFirmRegNo: string
  udin?: string | null
  auditorRemarks?: string | null
}

export type RecordDrc03PaymentRequest = {
  drc03Arn: string
  drc03Date: string
  drc03PaidAmount: number
  drc03PaymentMode?: string | null
}

export type FileGstr9ReturnRequest = {
  arn: string
  notes?: string | null
}

export type Gstr9SummaryDto = {
  totalReturns: number
  mandatoryGstr9Count: number
  mandatoryGstr9cCount: number
  certifiedGstr9cCount: number
  filedReturnsCount: number
  totalTurnoverReconciled: number
  totalTaxPayable: number
  totalTaxShortfall: number
  totalDrc03Paid: number
}

export const gstr9Api = {
  getReturns: (clientId?: string, financialYear?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (financialYear) p.set('financialYear', financialYear)
    const qs = p.toString()
    return api<Gstr9ReturnDto[]>(`/api/gstr9/returns${qs ? `?${qs}` : ''}`)
  },
  getReturnById: (id: string) => api<Gstr9ReturnDto>(`/api/gstr9/returns/${id}`),
  compileReturn: (req: CompileGstr9ReturnRequest) =>
    api<Gstr9ReturnDto>('/api/gstr9/returns/compile', { method: 'POST', body: JSON.stringify(req) }),
  updateReturn: (id: string, req: UpdateGstr9ReturnRequest) =>
    api<Gstr9ReturnDto>(`/api/gstr9/returns/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  fileReturn: (id: string, req: FileGstr9ReturnRequest) =>
    api<Gstr9ReturnDto>(`/api/gstr9/returns/${id}/file`, { method: 'POST', body: JSON.stringify(req) }),

  getGstr9c: (returnId: string) =>
    api<Gstr9cReconciliationDto>(`/api/gstr9/returns/${returnId}/gstr9c`),
  reconcileGstr9c: (returnId: string, req: ReconcileGstr9cRequest) =>
    api<Gstr9cReconciliationDto>(`/api/gstr9/returns/${returnId}/gstr9c/reconcile`, { method: 'POST', body: JSON.stringify(req) }),
  addDiscrepancy: (returnId: string, req: AddDiscrepancyRequest) =>
    api<Gstr9cDiscrepancyDto>(`/api/gstr9/returns/${returnId}/gstr9c/discrepancies`, { method: 'POST', body: JSON.stringify(req) }),
  resolveDiscrepancy: (id: string, req: ResolveDiscrepancyRequest) =>
    api<Gstr9cDiscrepancyDto>(`/api/gstr9/discrepancies/${id}/resolve`, { method: 'POST', body: JSON.stringify(req) }),
  certifyGstr9c: (returnId: string, req: CertifyGstr9cRequest) =>
    api<Gstr9cReconciliationDto>(`/api/gstr9/returns/${returnId}/gstr9c/certify`, { method: 'POST', body: JSON.stringify(req) }),
  recordDrc03: (returnId: string, req: RecordDrc03PaymentRequest) =>
    api<Gstr9cReconciliationDto>(`/api/gstr9/returns/${returnId}/gstr9c/drc03`, { method: 'POST', body: JSON.stringify(req) }),

  getSummary: (financialYear?: string) => {
    const p = new URLSearchParams()
    if (financialYear) p.set('financialYear', financialYear)
    const qs = p.toString()
    return api<Gstr9SummaryDto>(`/api/gstr9/summary${qs ? `?${qs}` : ''}`)
  },
  importGstJson: (req: { clientId?: string; financialYear?: string; gstr9Id?: string; gstr1Json?: string; gstr2bJson?: string }) =>
    api<Gstr9ReturnDto>('/api/gstr9/import-gst-json', { method: 'POST', body: JSON.stringify(req) }),
}


// ---------------------------------------------------------------------------
// Sprint 24: Automated E-Invoicing & E-Way Bill Integration Desk
// ---------------------------------------------------------------------------
export const E_INVOICE_DOC_TYPES = { 1: 'Invoice', 2: 'Credit note', 3: 'Debit note' } as const
export const E_INVOICE_SUPPLY_TYPES = {
  1: 'B2B', 2: 'SEZ with tax', 3: 'SEZ without tax', 4: 'Export with tax', 5: 'Export without tax', 6: 'Deemed export',
} as const
export type EInvoiceStatus = 1 | 2 | 3 | 4 // draft, registered, cancelled, failed
export type EwbStatus = 1 | 2 | 3 | 4 | 5 // active, extended, cancelled, expired, draft

export type EInvoiceParty = {
  gstin: string // URP for an unregistered or overseas party
  legalName: string
  tradeName?: string | null
  address1: string
  address2?: string | null
  location: string
  pincode: number
  stateCode: string
  phone?: string | null
  email?: string | null
}

export type EInvoiceItem = {
  description: string
  isService: boolean
  hsnCode: string
  quantity: number
  unit?: string | null
  unitPrice: number
  discount: number
  gstRate: number
  cessRate: number
}

export type PrepareEInvoiceRequest = {
  clientId: string
  invoiceId?: string | null
  docType: number
  docNumber: string
  docDate: string
  supplyType: number
  reverseCharge: boolean
  seller: EInvoiceParty
  buyer: EInvoiceParty
  placeOfSupply: string
  items: EInvoiceItem[]
  otherCharges: number
  roundOff: number
  originalDocNumber?: string | null
  originalDocDate?: string | null
  export?: { shippingBillNumber?: string | null; shippingBillDate?: string | null; portCode?: string | null; currencyCode?: string | null; countryCode?: string | null } | null
}

export type PrepareEWayBillRequest = {
  clientId: string
  eInvoiceId?: string | null
  supplyType: number
  subSupplyType: number
  subSupplyDescription?: string | null
  docType: string
  docNumber: string
  docDate: string
  from: EInvoiceParty
  to: EInvoiceParty
  dispatchStateCode?: string | null
  shipToStateCode?: string | null
  useIgst?: boolean | null
  items: EInvoiceItem[]
  otherCharges: number
  distanceKm: number
  transportMode: number
  vehicleType: number
  vehicleNumber?: string | null
  transporterId?: string | null
  transporterName?: string | null
  transportDocNumber?: string | null
  transportDocDate?: string | null
}

export type EInvoiceDto = {
  id: string
  clientId: string
  clientName: string
  docType: keyof typeof E_INVOICE_DOC_TYPES
  docNumber: string
  docDate: string
  supplierGstin: string
  recipientGstin: string
  recipientLegalName: string
  supplyType: keyof typeof E_INVOICE_SUPPLY_TYPES
  totalTaxableValue: number
  totalInvoiceValue: number
  irn?: string | null
  signedQrCode?: string | null
  ackNo?: string | null
  ackDate?: string | null
  status: EInvoiceStatus
  cancelReason?: string | null
  cancelledAt?: string | null
  hasDetails: boolean
}

export type EWayBillDto = {
  id: string
  clientId: string
  clientName: string
  eInvoiceId?: string | null
  ewbNumber?: string | null
  ewbDate?: string | null
  validUntil?: string | null
  remainingHours: number
  docNumber: string
  docDate: string
  fromGstin: string
  toGstin: string
  toTradeName: string
  totalValue: number
  distanceKm: number
  vehicleNumber?: string | null
  transporterId?: string | null
  status: EwbStatus
  cancelReason?: string | null
  hasDetails: boolean
}

export type EInvoicingSummaryDto = {
  draftEInvoices: number
  activeIrnCount: number
  cancelledIrnCount: number
  totalEInvoicedValue: number
  draftEWayBills: number
  activeEWayBills: number
  expiringSoonEwbCount: number
  totalEwbValue: number
}

export type UploadFileDto = { fileName: string; content: string; count: number }
export type IrpResponseResult = { docNumber?: string | null; irn?: string | null; recorded: boolean; message: string }

const send = <T>(method: string, path: string, body?: unknown) =>
  api<T>(`/api/einvoicing${path}`, { method, ...(body === undefined ? {} : { body: JSON.stringify(body) }) })
const forClient = (clientId?: string) => (clientId ? `?clientId=${clientId}` : '')

export const eInvoicingApi = {
  getSummary: (clientId?: string) => api<EInvoicingSummaryDto>(`/api/einvoicing/summary${forClient(clientId)}`),
  getInvoices: (clientId?: string) => api<EInvoiceDto[]>(`/api/einvoicing/invoices${forClient(clientId)}`),
  getInvoiceDetails: (id: string) => api<PrepareEInvoiceRequest>(`/api/einvoicing/invoices/${id}/details`),
  saveInvoice: (req: PrepareEInvoiceRequest, id?: string) => send<EInvoiceDto>(id ? 'PUT' : 'POST', id ? `/invoices/${id}` : '/invoices', req),
  discardInvoice: (id: string) => send<void>('DELETE', `/invoices/${id}`),
  invoiceFile: (ids: string[]) => send<UploadFileDto>('POST', '/invoices/upload-file', { ids }),
  recordIrn: (id: string, req: { irn: string; ackNo: string; ackDate: string; signedQrCode?: string }) => send<EInvoiceDto>('POST', `/invoices/${id}/irn`, req),
  importPortalResponse: (json: string) => send<IrpResponseResult[]>('POST', '/invoices/portal-response', { json }),
  cancelInvoice: (id: string, req: { reason: string; remarks?: string; cancelledAt?: string }) => send<EInvoiceDto>('POST', `/invoices/${id}/cancel`, req),

  getEWayBills: (clientId?: string) => api<EWayBillDto[]>(`/api/einvoicing/ewaybills${forClient(clientId)}`),
  getEWayBillDetails: (id: string) => api<PrepareEWayBillRequest>(`/api/einvoicing/ewaybills/${id}/details`),
  saveEWayBill: (req: PrepareEWayBillRequest, id?: string) => send<EWayBillDto>(id ? 'PUT' : 'POST', id ? `/ewaybills/${id}` : '/ewaybills', req),
  discardEWayBill: (id: string) => send<void>('DELETE', `/ewaybills/${id}`),
  eWayBillFile: (ids: string[]) => send<UploadFileDto>('POST', '/ewaybills/upload-file', { ids }),
  recordEwbNumber: (id: string, req: { ewbNumber: string; ewbDate: string; validUntil?: string }) => send<EWayBillDto>('POST', `/ewaybills/${id}/number`, req),
  updateVehicle: (id: string, req: { vehicleNumber: string; transporterId?: string; reason: string; validUntil?: string }) => send<EWayBillDto>('PUT', `/ewaybills/${id}/part-b`, req),
  cancelEWayBill: (id: string, req: { reason: string; cancelledAt?: string }) => send<EWayBillDto>('POST', `/ewaybills/${id}/cancel`, req),
}


// -------------------------------------------------------------
// Sprint 38: GST Anti-Profiteering & Rate Notification Engine (Section 171)
// -------------------------------------------------------------

export interface GstRateNotificationDto {
  id: string
  notificationNumber: string
  notificationDate: string
  effectiveDate: string
  hsnOrSacCode: string
  description: string
  previousRatePercentage: number
  revisedRatePercentage: number
  rateReductionPercentage: number
  isActive: boolean
  notes: string
  createdAt: string
}

export interface AntiProfiteeringAssessmentDto {
  id: string
  clientId: string
  clientName?: string | null
  clientGstin?: string | null
  assessmentReference: string
  title: string
  financialYear: string
  auditPeriodFrom: string
  auditPeriodTo: string
  gstNotificationId?: string | null
  notificationReference: string
  rateCutEffectiveDate?: string | null
  auditStatus: string
  leadAuditorName: string
  udin?: string | null
  certificationDate?: string | null
  totalSkusAudited: number
  profiteeredSkusCount: number
  totalTurnoverPostCut: number
  totalUndueProfiteeredAmount: number
  totalCustomerRefundedAmount: number
  totalCwfDepositedAmount: number
  cwfInterestPayableAmount: number
  statutoryReportText?: string | null
  createdAt: string
  updatedAt?: string | null
}

export interface SkuProfiteeringItemDto {
  id: string
  assessmentId: string
  productCode: string
  hsnOrSacCode: string
  productName: string
  unitOfMeasurement: string
  preCutBasePrice: number
  oldGstRate: number
  preCutSellingPrice: number
  newGstRate: number
  commensuratePriceRequired: number
  postCutActualBasePrice: number
  postCutActualSellingPrice: number
  basePriceIncreasePercentage: number
  quantitySoldPostCut: number
  profiteeringPerUnit: number
  totalProfiteeredAmount: number
  complianceStatus: string
  hasRawMaterialCostJustification: boolean
  justificationRemarks: string
  createdAt: string
  updatedAt?: string | null
}

export interface ProfiteeringRefundRecordDto {
  id: string
  assessmentId: string
  recipientType: string
  customerNameOrEntity: string
  customerGstin: string
  invoiceReference: string
  refundAmount: number
  refundMode: string
  refundOrDepositDate: string
  challanOrCinNumber: string
  interestAmountPaid: number
  notes: string
  createdAt: string
}

export interface AntiProfiteeringSummaryDto {
  totalAssessments: number
  totalSkusAudited: number
  totalProfiteeredSkus: number
  totalTurnoverAudited: number
  totalProfiteeredAmount: number
  totalRefundedToCustomers: number
  totalCwfDeposits: number
  totalPendingRemediation: number
}

export interface SaveRateNotificationRequest {
  notificationNumber: string
  notificationDate: string
  effectiveDate: string
  hsnOrSacCode: string
  description: string
  previousRatePercentage: number
  revisedRatePercentage: number
  isActive: boolean
  notes?: string | null
}

export interface SaveAssessmentRequest {
  clientId: string
  assessmentReference: string
  title: string
  financialYear: string
  auditPeriodFrom: string
  auditPeriodTo: string
  gstNotificationId?: string | null
  notificationReference?: string | null
  rateCutEffectiveDate?: string | null
  leadAuditorName?: string | null
}

export interface SaveSkuItemRequest {
  productCode: string
  hsnOrSacCode: string
  productName: string
  unitOfMeasurement?: string | null
  preCutBasePrice: number
  oldGstRate: number
  newGstRate: number
  postCutActualBasePrice: number
  quantitySoldPostCut: number
  hasRawMaterialCostJustification: boolean
  justificationRemarks?: string | null
}

export interface SaveRefundRecordRequest {
  recipientType: string
  customerNameOrEntity: string
  customerGstin?: string | null
  invoiceReference?: string | null
  refundAmount: number
  refundMode?: string | null
  refundOrDepositDate: string
  challanOrCinNumber?: string | null
  interestAmountPaid: number
  notes?: string | null
}

export interface CertifyAssessmentRequest {
  leadAuditorName: string
  udin?: string | null
}

export const antiProfiteeringApi = {
  getSummary: (clientId?: string, financialYear?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.set('clientId', clientId)
    if (financialYear) params.set('financialYear', financialYear)
    const qs = params.toString()
    return api<AntiProfiteeringSummaryDto>(`/api/anti-profiteering/summary${qs ? `?${qs}` : ''}`)
  },
  listNotifications: (isActive?: boolean) => {
    const params = new URLSearchParams()
    if (isActive !== undefined) params.set('isActive', String(isActive))
    const qs = params.toString()
    return api<GstRateNotificationDto[]>(`/api/anti-profiteering/notifications${qs ? `?${qs}` : ''}`)
  },
  getNotification: (id: string) =>
    api<GstRateNotificationDto>(`/api/anti-profiteering/notifications/${id}`),
  createNotification: (req: SaveRateNotificationRequest) =>
    api<GstRateNotificationDto>('/api/anti-profiteering/notifications', { method: 'POST', body: JSON.stringify(req) }),
  updateNotification: (id: string, req: SaveRateNotificationRequest) =>
    api<GstRateNotificationDto>(`/api/anti-profiteering/notifications/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  deleteNotification: (id: string) =>
    api<void>(`/api/anti-profiteering/notifications/${id}`, { method: 'DELETE' }),

  listAssessments: (clientId?: string, financialYear?: string, status?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.set('clientId', clientId)
    if (financialYear) params.set('financialYear', financialYear)
    if (status) params.set('status', status)
    const qs = params.toString()
    return api<AntiProfiteeringAssessmentDto[]>(`/api/anti-profiteering/assessments${qs ? `?${qs}` : ''}`)
  },
  getAssessment: (id: string) =>
    api<AntiProfiteeringAssessmentDto>(`/api/anti-profiteering/assessments/${id}`),
  createAssessment: (req: SaveAssessmentRequest) =>
    api<AntiProfiteeringAssessmentDto>('/api/anti-profiteering/assessments', { method: 'POST', body: JSON.stringify(req) }),
  updateAssessment: (id: string, req: SaveAssessmentRequest) =>
    api<AntiProfiteeringAssessmentDto>(`/api/anti-profiteering/assessments/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  deleteAssessment: (id: string) =>
    api<void>(`/api/anti-profiteering/assessments/${id}`, { method: 'DELETE' }),
  certifyAssessment: (id: string, req: CertifyAssessmentRequest) =>
    api<AntiProfiteeringAssessmentDto>(`/api/anti-profiteering/assessments/${id}/certify`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  listSkus: (assessmentId: string, complianceStatus?: string) => {
    const params = new URLSearchParams()
    if (complianceStatus && complianceStatus !== 'All') params.set('complianceStatus', complianceStatus)
    const qs = params.toString()
    return api<SkuProfiteeringItemDto[]>(`/api/anti-profiteering/assessments/${assessmentId}/skus${qs ? `?${qs}` : ''}`)
  },
  createSku: (assessmentId: string, req: SaveSkuItemRequest) =>
    api<SkuProfiteeringItemDto>(`/api/anti-profiteering/assessments/${assessmentId}/skus`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),
  updateSku: (assessmentId: string, skuId: string, req: SaveSkuItemRequest) =>
    api<SkuProfiteeringItemDto>(`/api/anti-profiteering/assessments/${assessmentId}/skus/${skuId}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),
  deleteSku: (assessmentId: string, skuId: string) =>
    api<void>(`/api/anti-profiteering/assessments/${assessmentId}/skus/${skuId}`, { method: 'DELETE' }),

  listRefunds: (assessmentId: string, recipientType?: string) => {
    const params = new URLSearchParams()
    if (recipientType && recipientType !== 'All') params.set('recipientType', recipientType)
    const qs = params.toString()
    return api<ProfiteeringRefundRecordDto[]>(`/api/anti-profiteering/assessments/${assessmentId}/refunds${qs ? `?${qs}` : ''}`)
  },
  createRefund: (assessmentId: string, req: SaveRefundRecordRequest) =>
    api<ProfiteeringRefundRecordDto>(`/api/anti-profiteering/assessments/${assessmentId}/refunds`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),
  updateRefund: (assessmentId: string, refundId: string, req: SaveRefundRecordRequest) =>
    api<ProfiteeringRefundRecordDto>(`/api/anti-profiteering/assessments/${assessmentId}/refunds/${refundId}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),
  deleteRefund: (assessmentId: string, refundId: string) =>
    api<void>(`/api/anti-profiteering/assessments/${assessmentId}/refunds/${refundId}`, { method: 'DELETE' }),
}

