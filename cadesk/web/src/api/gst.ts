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
export type EInvoiceDocType = 1 | 2 | 3 | 'INV' | 'CRN' | 'DBN'
export type EInvoiceSupplyType = 1 | 2 | 3 | 4 | 5 | 6 | 'B2B' | 'SEZWP' | 'SEZWOP' | 'EXPWP' | 'EXPWOP' | 'DEXP'
export type EInvoiceStatus = 1 | 2 | 3 | 4 | 'Draft' | 'Generated' | 'Cancelled' | 'Failed'

export type EwbSupplyType = 1 | 2 | 'Outward' | 'Inward'
export type EwbSubSupplyType = 1 | 2 | 3 | 4 | 5 | 6 | 99 | 'Supply' | 'Export' | 'JobWork' | 'SKD_CKD' | 'LineSale' | 'Exhibition' | 'Others'
export type EwbTransportMode = 1 | 2 | 3 | 4 | 'Road' | 'Rail' | 'Air' | 'Ship'
export type EwbVehicleType = 1 | 2 | 'Regular' | 'OverDimensionalCargo'
export type EwbStatus = 1 | 2 | 3 | 4 | 'Active' | 'Extended' | 'Cancelled' | 'Expired'

export type EInvoiceDto = {
  id: string
  clientId: string
  clientName: string
  clientCode: string
  invoiceId?: string | null
  docType: EInvoiceDocType
  docNumber: string
  docDate: string
  financialYear: string
  supplierGstin: string
  supplierTradeName: string
  recipientGstin: string
  recipientLegalName: string
  supplyType: EInvoiceSupplyType
  totalTaxableValue: number
  cgstAmount: number
  sgstAmount: number
  igstAmount: number
  cessAmount: number
  totalInvoiceValue: number
  irn?: string | null
  signedQrCode?: string | null
  ackNo?: string | null
  ackDate?: string | null
  status: EInvoiceStatus
  cancelReason?: string | null
  cancelRemarks?: string | null
  cancelledAt?: string | null
  createdAt: string
}

export type EWayBillDto = {
  id: string
  clientId: string
  clientName: string
  clientCode: string
  eInvoiceId?: string | null
  ewbNumber: string
  ewbDate: string
  validUntil: string
  remainingHours: number
  supplyType: EwbSupplyType
  subSupplyType: EwbSubSupplyType
  docType: string
  docNumber: string
  docDate: string
  fromGstin: string
  fromTradeName: string
  fromPincode: string
  fromStateCode: number
  toGstin: string
  toTradeName: string
  toPincode: string
  toStateCode: number
  totalValue: number
  hsnCode: string
  distanceKm: number
  transportMode: EwbTransportMode
  vehicleType: EwbVehicleType
  vehicleNumber?: string | null
  transporterId?: string | null
  transporterName?: string | null
  status: EwbStatus
  cancelReason?: string | null
  cancelledAt?: string | null
  createdAt: string
}

export type EInvoicingSummaryDto = {
  totalEInvoices: number
  activeIrnCount: number
  cancelledIrnCount: number
  totalEInvoicedValue: number
  activeEWayBills: number
  expiringSoonEwbCount: number
  totalEwbValue: number
}

export type GenerateEInvoiceRequest = {
  clientId: string
  invoiceId?: string | null
  docType: EInvoiceDocType
  docNumber: string
  docDate: string
  financialYear: string
  supplierGstin: string
  supplierTradeName: string
  recipientGstin: string
  recipientLegalName: string
  supplyType: EInvoiceSupplyType
  totalTaxableValue: number
  cgstAmount: number
  sgstAmount: number
  igstAmount: number
  cessAmount: number
  mainHsnCode: string
  itemCount: number
}

export type CancelEInvoiceRequest = {
  reason: string
  remarks?: string | null
}

export type GenerateEWayBillRequest = {
  clientId: string
  eInvoiceId?: string | null
  supplyType: EwbSupplyType
  subSupplyType: EwbSubSupplyType
  docType: string
  docNumber: string
  docDate: string
  fromGstin: string
  fromTradeName: string
  fromPincode: string
  fromStateCode: number
  toGstin: string
  toTradeName: string
  toPincode: string
  toStateCode: number
  totalValue: number
  hsnCode: string
  distanceKm: number
  transportMode: EwbTransportMode
  vehicleType: EwbVehicleType
  vehicleNumber?: string | null
  transporterId?: string | null
  transporterName?: string | null
}

export type UpdateEWayBillPartBRequest = {
  vehicleNumber: string
  transporterId?: string | null
  transporterName?: string | null
  reason: string
}

export type CancelEWayBillRequest = {
  reason: string
}

export const eInvoicingApi = {
  getSummary: (clientId?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    const qs = p.toString()
    return api<EInvoicingSummaryDto>(`/api/einvoicing/summary${qs ? `?${qs}` : ''}`)
  },
  getInvoices: (clientId?: string, status?: EInvoiceStatus) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (status !== undefined) p.set('status', status.toString())
    const qs = p.toString()
    return api<EInvoiceDto[]>(`/api/einvoicing/invoices${qs ? `?${qs}` : ''}`)
  },
  getInvoiceById: (id: string) => api<EInvoiceDto>(`/api/einvoicing/invoices/${id}`),
  generateInvoice: (req: GenerateEInvoiceRequest) =>
    api<EInvoiceDto>('/api/einvoicing/invoices', { method: 'POST', body: JSON.stringify(req) }),
  cancelInvoice: (id: string, req: CancelEInvoiceRequest) =>
    api<EInvoiceDto>(`/api/einvoicing/invoices/${id}/cancel`, { method: 'POST', body: JSON.stringify(req) }),

  getEWayBills: (clientId?: string, status?: EwbStatus) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (status !== undefined) p.set('status', status.toString())
    const qs = p.toString()
    return api<EWayBillDto[]>(`/api/einvoicing/ewaybills${qs ? `?${qs}` : ''}`)
  },
  getEWayBillById: (id: string) => api<EWayBillDto>(`/api/einvoicing/ewaybills/${id}`),
  generateEWayBill: (req: GenerateEWayBillRequest) =>
    api<EWayBillDto>('/api/einvoicing/ewaybills', { method: 'POST', body: JSON.stringify(req) }),
  updatePartB: (id: string, req: UpdateEWayBillPartBRequest) =>
    api<EWayBillDto>(`/api/einvoicing/ewaybills/${id}/part-b`, { method: 'PUT', body: JSON.stringify(req) }),
  cancelEWayBill: (id: string, req: CancelEWayBillRequest) =>
    api<EWayBillDto>(`/api/einvoicing/ewaybills/${id}/cancel`, { method: 'POST', body: JSON.stringify(req) }),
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

