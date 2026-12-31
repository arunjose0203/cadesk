import { api } from './client.ts'

// -------------------------------------------------------------
// Sprint 20: Bank Feeds & Automated BRS Auto-Matcher Types
// -------------------------------------------------------------

export type BankAccountDto = {
  id: string
  clientId: string
  clientName: string
  accountName: string
  bankName: string
  branchName?: string | null
  accountNumber: string
  ifscCode: string
  accountType: string
  openingBalance: number
  currentBalance: number
  currency: string
  isActive: boolean
  createdAt: string
}

export type CreateBankAccountRequest = {
  clientId: string
  accountName: string
  bankName: string
  branchName?: string | null
  accountNumber: string
  ifscCode: string
  accountType: string
  openingBalance: number
  currency?: string | null
}

export type UpdateBankAccountRequest = {
  accountName: string
  bankName: string
  branchName?: string | null
  accountNumber: string
  ifscCode: string
  accountType: string
  isActive: boolean
}

export type BankStatementDto = {
  id: string
  bankAccountId: string
  statementDate: string
  startDate: string
  endDate: string
  fileName: string
  format: string
  openingBalance: number
  closingBalance: number
  totalDebits: number
  totalCredits: number
  totalTransactions: number
  status: string
  createdAt: string
}

export type UploadStatementRequest = {
  fileName: string
  csvContent: string
  statementDate?: string | null
}

export type BankTransactionDto = {
  id: string
  statementId: string
  bankAccountId: string
  transactionDate: string
  valueDate?: string | null
  narration: string
  referenceNumber?: string | null
  transactionType: string
  amount: number
  runningBalance?: number | null
  category?: string | null
  matchStatus: string
  matchedEntityType?: string | null
  matchedEntityId?: string | null
  notes?: string | null
}

export type MatchTransactionRequest = {
  matchStatus: string
  matchedEntityType?: string | null
  matchedEntityId?: string | null
  notes?: string | null
}

export type BankReconciliationSummaryDto = {
  bankAccountId: string
  accountName: string
  bankName: string
  accountNumber: string
  asOfDate: string
  bankStatementBalance: number
  totalUnclearedDebits: number
  totalUncreditedCredits: number
  directDebitsNotBooked: number
  directCreditsNotBooked: number
  balanceAsPerBooks: number
  reconciledDifference: number
  unmatchedCount: number
  matchedCount: number
}

export type BankReconciliationRuleDto = {
  id: string
  ruleName: string
  matchKeyword: string
  transactionType: string
  assignCategory: string
  priority: number
  isActive: boolean
}

export type CreateBankReconciliationRuleRequest = {
  ruleName: string
  matchKeyword: string
  transactionType: string
  assignCategory: string
  priority: number
}

export type ForensicAnomalyDto = {
  id: string
  bankAccountId: string
  transactionId?: string | null
  transactionDate: string
  anomalyType: string
  riskLevel: string
  amount: number
  exposureAmount: number
  counterparty: string
  narration: string
  statutorySection: string
  recommendedAction: string
  auditorNotes?: string | null
  status: string
  createdAt: string
}

export type ForensicScanSummaryDto = {
  bankAccountId: string
  accountName: string
  bankName: string
  accountNumber: string
  totalTransactionsScanned: number
  totalAnomaliesCount: number
  sec40A3ExposureAmount: number
  sec269StExposureAmount: number
  sec269SsTExposureAmount: number
  roundTrippingCount: number
  smurfingCount: number
  dormancySurgeCount: number
  highValueRoundSumCount: number
  criticalCount: number
  highCount: number
  mediumCount: number
  overallRiskScore: number
  riskCategory: string
  anomalies: ForensicAnomalyDto[]
  scannedAt: string
}

export type TrialBalanceBankMatchDto = {
  bankAccountId: string
  bankAccountName: string
  bankName: string
  accountNumber: string
  statementClosingBalance: number
  tbLedgerBalance?: number | null
  tbLedgerName?: string | null
  varianceAmount: number
  isUnrecordedAccount: boolean
  isMatched: boolean
}

export type ClientTbBankReconciliationResultDto = {
  clientId: string
  totalBankAccounts: number
  totalTbBankLedgers: number
  matchedAccountsCount: number
  unrecordedAccountsCount: number
  totalBankStatementsBalance: number
  totalTbBankLedgerBalance: number
  netDifference: number
  matches: TrialBalanceBankMatchDto[]
}

export type RunForensicScanRequest = {
  fromDate?: string | null
  toDate?: string | null
  overwriteExisting?: boolean
}

export type UpdateAnomalyStatusRequest = {
  status: string
  auditorNotes?: string | null
}

export type ForensicReportExportDto = {
  htmlContent: string
  overallRiskScore: number
  generatedAt: string
}

export const bankFeedApi = {
  getAccounts: (clientId?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    const qs = p.toString()
    return api<BankAccountDto[]>(`/api/bank/accounts${qs ? `?${qs}` : ''}`)
  },
  getAccount: (id: string) => api<BankAccountDto>(`/api/bank/accounts/${id}`),
  createAccount: (req: CreateBankAccountRequest) =>
    api<BankAccountDto>('/api/bank/accounts', { method: 'POST', body: JSON.stringify(req) }),
  updateAccount: (id: string, req: UpdateBankAccountRequest) =>
    api<BankAccountDto>(`/api/bank/accounts/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  deleteAccount: (id: string) => api<void>(`/api/bank/accounts/${id}`, { method: 'DELETE' }),

  getStatements: (accountId: string) => api<BankStatementDto[]>(`/api/bank/accounts/${accountId}/statements`),
  uploadStatement: (accountId: string, req: UploadStatementRequest) =>
    api<BankStatementDto>(`/api/bank/accounts/${accountId}/statements`, { method: 'POST', body: JSON.stringify(req) }),

  getTransactions: (
    accountId: string,
    statementId?: string,
    matchStatus?: string,
    fromDate?: string,
    toDate?: string
  ) => {
    const p = new URLSearchParams()
    if (statementId) p.set('statementId', statementId)
    if (matchStatus) p.set('matchStatus', matchStatus)
    if (fromDate) p.set('fromDate', fromDate)
    if (toDate) p.set('toDate', toDate)
    const qs = p.toString()
    return api<BankTransactionDto[]>(`/api/bank/accounts/${accountId}/transactions${qs ? `?${qs}` : ''}`)
  },
  matchTransaction: (transactionId: string, req: MatchTransactionRequest) =>
    api<BankTransactionDto>(`/api/bank/transactions/${transactionId}/match`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  getBrsSummary: (accountId: string, asOfDate?: string) => {
    const p = new URLSearchParams()
    if (asOfDate) p.set('asOfDate', asOfDate)
    const qs = p.toString()
    return api<BankReconciliationSummaryDto>(`/api/bank/accounts/${accountId}/brs${qs ? `?${qs}` : ''}`)
  },

  getRules: () => api<BankReconciliationRuleDto[]>('/api/bank/rules'),
  createRule: (req: CreateBankReconciliationRuleRequest) =>
    api<BankReconciliationRuleDto>('/api/bank/rules', { method: 'POST', body: JSON.stringify(req) }),
  deleteRule: (id: string) => api<void>(`/api/bank/rules/${id}`, { method: 'DELETE' }),

  // Forensic Fraud & Statutory Scanners
  runForensicScan: (accountId: string, req: RunForensicScanRequest = {}) =>
    api<ForensicScanSummaryDto>(`/api/bank/accounts/${accountId}/forensic-scan`, { method: 'POST', body: JSON.stringify(req) }),
  getForensicReport: (accountId: string) =>
    api<ForensicScanSummaryDto>(`/api/bank/accounts/${accountId}/forensic-report`),
  updateAnomalyStatus: (anomalyId: string, req: UpdateAnomalyStatusRequest) =>
    api<ForensicAnomalyDto>(`/api/bank/anomalies/${anomalyId}/status`, { method: 'PUT', body: JSON.stringify(req) }),
  reconcileTrialBalance: (clientId: string, trialBalanceImportId?: string) => {
    const p = new URLSearchParams()
    if (trialBalanceImportId) p.set('trialBalanceImportId', trialBalanceImportId)
    const qs = p.toString()
    return api<ClientTbBankReconciliationResultDto>(`/api/bank/clients/${clientId}/reconcile-tb${qs ? `?${qs}` : ''}`, { method: 'POST' })
  },
  exportForensicReportHtml: (accountId: string) =>
    api<ForensicReportExportDto>(`/api/bank/accounts/${accountId}/forensic-report/export-html`),
}

// -------------------------------------------------------------
// Sprint 21: Practice MIS & Executive Reporting Desk Types
// -------------------------------------------------------------

export type PracticeTargetDto = {
  id: string
  financialYear: string
  targetAnnualRevenue: number
  targetBillableHours: number
  targetRecoveryPercentage: number
  targetComplianceSlaPct: number
  createdAt: string
  updatedAt?: string | null
}

export type SetPracticeTargetRequest = {
  financialYear: string
  targetAnnualRevenue: number
  targetBillableHours: number
  targetRecoveryPercentage: number
  targetComplianceSlaPct: number
}

export type PracticeExecutiveSummaryDto = {
  financialYear: string
  totalBilledYtd: number
  totalCollectedYtd: number
  totalOutstandingReceivables: number
  overallRealizationRatePct: number
  totalBillableHoursLogged: number
  totalNonBillableHoursLogged: number
  staffUtilizationPct: number
  totalDeadlinesCount: number
  filedOnTimeCount: number
  filedLateCount: number
  overdueCount: number
  slaCompliancePct: number
  activeClientsCount: number
  averageRevenuePerClient: number
  targets?: PracticeTargetDto | null
}

export type ClientProfitabilityDto = {
  clientId: string
  clientName: string
  entityType?: string | null
  totalInvoiced: number
  totalPaid: number
  balanceDue: number
  totalHoursLogged: number
  effectiveHourlyRate: number
  profitabilityRating: string
}

export type StaffUtilizationDto = {
  userId: string
  staffName: string
  roleName: string
  billableHours: number
  nonBillableHours: number
  totalHours: number
  utilizationPct: number
  billedValueGenerated: number
}

export type AgedInvoiceItemDto = {
  invoiceId: string
  invoiceNumber: string
  clientId: string
  clientName: string
  issueDate: string
  dueDate: string
  ageDays: number
  totalAmount: number
  balanceDue: number
  agingBucket: string
}

export type ReceivablesAgingDto = {
  totalReceivables: number
  current0To30Days: number
  bucket31To60Days: number
  bucket61To90Days: number
  bucketAbove90Days: number
  agedInvoices: AgedInvoiceItemDto[]
}

export type ComplianceTypeSlaDto = {
  category: string
  totalCount: number
  filedOnTime: number
  filedLate: number
  overdue: number
  slaPercentage: number
}

export type ComplianceSlaReportDto = {
  financialYear: string
  totalStatutoryFilings: number
  filedOnTime: number
  filedLate: number
  currentlyOverdue: number
  overallSlaPercentage: number
  categoryBreakdown: ComplianceTypeSlaDto[]
}

export type RevenueBreakdownDto = {
  serviceCategory: string
  amount: number
  percentageOfTotal: number
}

export const reportsApi = {
  getExecutiveSummary: (fy?: string) => {
    const p = new URLSearchParams()
    if (fy) p.set('financialYear', fy)
    const qs = p.toString()
    return api<PracticeExecutiveSummaryDto>(`/api/reports/executive-summary${qs ? `?${qs}` : ''}`)
  },
  getClientProfitability: (fy?: string) => {
    const p = new URLSearchParams()
    if (fy) p.set('financialYear', fy)
    const qs = p.toString()
    return api<ClientProfitabilityDto[]>(`/api/reports/client-profitability${qs ? `?${qs}` : ''}`)
  },
  getStaffUtilization: (from?: string, to?: string) => {
    const p = new URLSearchParams()
    if (from) p.set('from', from)
    if (to) p.set('to', to)
    const qs = p.toString()
    return api<StaffUtilizationDto[]>(`/api/reports/staff-utilization${qs ? `?${qs}` : ''}`)
  },
  getReceivablesAging: () => api<ReceivablesAgingDto>('/api/reports/receivables-aging'),
  getComplianceSla: (fy?: string) => {
    const p = new URLSearchParams()
    if (fy) p.set('financialYear', fy)
    const qs = p.toString()
    return api<ComplianceSlaReportDto>(`/api/reports/compliance-sla${qs ? `?${qs}` : ''}`)
  },
  getRevenueBreakdown: (fy?: string) => {
    const p = new URLSearchParams()
    if (fy) p.set('financialYear', fy)
    const qs = p.toString()
    return api<RevenueBreakdownDto[]>(`/api/reports/revenue-breakdown${qs ? `?${qs}` : ''}`)
  },
  getTarget: (fy: string) => api<PracticeTargetDto>(`/api/reports/targets/${fy}`),
  setTarget: (req: SetPracticeTargetRequest) =>
    api<PracticeTargetDto>('/api/reports/targets', { method: 'POST', body: JSON.stringify(req) }),
}


// ---------------------------------------------------------------------------
// Sprint 23: Payroll, Salary TDS & Statutory PF / ESIC Engine
// ---------------------------------------------------------------------------
export type PayrollTaxRegime = 'NewRegime' | 'OldRegime'
export type PayrollRunStatus = 'Draft' | 'Approved' | 'Disbursed' | 'Cancelled'

export type PayrollEmployeeDto = {
  id: string
  clientId: string
  clientName: string
  clientCode: string
  employeeCode: string
  name: string
  pan?: string | null
  uan?: string | null
  esicNumber?: string | null
  dateOfJoining: string
  designation: string
  department?: string | null
  state: string
  taxRegime: PayrollTaxRegime
  monthlyCtc: number
  basicSalary: number
  hra: number
  specialAllowance: number
  otherAllowances: number
  grossSalary: number
  isPfEligible: boolean
  isEsiEligible: boolean
  isPtEligible: boolean
  isActive: boolean
  estimatedPf: number
  estimatedEsi: number
  estimatedPt: number
  estimatedTds: number
  estimatedNet: number
}

export type PayrollRunDto = {
  id: string
  clientId: string
  clientName: string
  clientCode: string
  payrollPeriod: string
  month: number
  year: number
  status: PayrollRunStatus
  totalEmployees: number
  totalGrossPay: number
  totalNetPay: number
  totalEmployeePf: number
  totalEmployerPf: number
  totalEmployeeEsi: number
  totalEmployerEsi: number
  totalPt: number
  totalTds: number
  processedAt: string
  notes?: string | null
}

export type PayrollPayslipDto = {
  id: string
  payrollRunId: string
  employeeId: string
  employeeCode: string
  employeeName: string
  pan?: string | null
  uan?: string | null
  daysWorked: number
  daysInMonth: number
  basicSalary: number
  hra: number
  specialAllowance: number
  bonusIncentive: number
  grossSalary: number
  employeePf: number
  employeeEsi: number
  professionalTax: number
  salaryTds: number
  otherDeductions: number
  totalDeductions: number
  employerEps: number
  employerEpf: number
  employerEsi: number
  netSalary: number
}

export type PayrollSummaryDto = {
  totalEmployees: number
  activeEmployees: number
  totalMonthlyGross: number
  totalMonthlyPfLiability: number
  totalMonthlyEsiLiability: number
  totalMonthlyPt: number
  totalMonthlyTds: number
  latestPayrollPeriod?: string | null
}

export type EpfoEcrExportDto = {
  payrollRunId: string
  payrollPeriod: string
  clientName: string
  employeeCount: number
  totalWages: number
  totalEmployeePf: number
  totalEmployerEps: number
  totalEmployerEpf: number
  ecrText: string
}

export type SavePayrollEmployeeRequest = {
  clientId: string
  employeeCode: string
  name: string
  pan?: string | null
  uan?: string | null
  esicNumber?: string | null
  dateOfJoining: string
  designation: string
  department?: string | null
  state: string
  taxRegime: PayrollTaxRegime
  monthlyCtc: number
  basicSalary: number
  hra: number
  specialAllowance: number
  otherAllowances: number
  isPfEligible: boolean
  isEsiEligible: boolean
  isPtEligible: boolean
  isActive: boolean
}

export type EmployeeBonusOverride = {
  employeeId: string
  bonusIncentive: number
  daysWorked?: number | null
}

export type ProcessPayrollRunRequest = {
  clientId: string
  year: number
  month: number
  notes?: string | null
  overrides?: EmployeeBonusOverride[] | null
}

export type UpdatePayrollRunStatusRequest = {
  status: PayrollRunStatus
  notes?: string | null
}

export const payrollApi = {
  getSummary: (clientId?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    const qs = p.toString()
    return api<PayrollSummaryDto>(`/api/payroll/summary${qs ? `?${qs}` : ''}`)
  },
  getEmployees: (clientId?: string, activeOnly?: boolean) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (activeOnly) p.set('activeOnly', 'true')
    const qs = p.toString()
    return api<PayrollEmployeeDto[]>(`/api/payroll/employees${qs ? `?${qs}` : ''}`)
  },
  getEmployeeById: (id: string) => api<PayrollEmployeeDto>(`/api/payroll/employees/${id}`),
  createEmployee: (req: SavePayrollEmployeeRequest) =>
    api<PayrollEmployeeDto>('/api/payroll/employees', { method: 'POST', body: JSON.stringify(req) }),
  updateEmployee: (id: string, req: SavePayrollEmployeeRequest) =>
    api<PayrollEmployeeDto>(`/api/payroll/employees/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  deleteEmployee: (id: string) => api(`/api/payroll/employees/${id}`, { method: 'DELETE' }),

  getRuns: (clientId?: string, year?: number) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (year) p.set('year', year.toString())
    const qs = p.toString()
    return api<PayrollRunDto[]>(`/api/payroll/runs${qs ? `?${qs}` : ''}`)
  },
  getRunById: (id: string) => api<PayrollRunDto>(`/api/payroll/runs/${id}`),
  processRun: (req: ProcessPayrollRunRequest) =>
    api<PayrollRunDto>('/api/payroll/runs', { method: 'POST', body: JSON.stringify(req) }),
  updateRunStatus: (id: string, req: UpdatePayrollRunStatusRequest) =>
    api<PayrollRunDto>(`/api/payroll/runs/${id}/status`, { method: 'PUT', body: JSON.stringify(req) }),
  getPayslips: (runId: string) => api<PayrollPayslipDto[]>(`/api/payroll/runs/${runId}/payslips`),
  exportEcr: (runId: string) => api<EpfoEcrExportDto>(`/api/payroll/runs/${runId}/ecr`),
}


// ---------------------------------------------------------------------------
// Sprint 25: Fixed Asset Register & Dual Depreciation Engine
// ---------------------------------------------------------------------------
export type AssetClass =
  | 'Building'
  | 'PlantAndMachinery'
  | 'ComputersAndSoftware'
  | 'FurnitureAndFixtures'
  | 'OfficeEquipment'
  | 'Vehicles'
  | 'Intangibles'

export type CompanyDepreciationMethod = 'SLM' | 'WDV'
export type ShiftType = 'SingleShift' | 'DoubleShift' | 'TripleShift'
export type AssetStatus = 'Active' | 'Disposed' | 'Scrapped' | 'WrittenOff'
export type PhysicalVerificationStatus = 'FoundAndGood' | 'Damaged' | 'Missing' | 'NeedsMaintenance'

export type FixedAssetDto = {
  id: string
  clientId: string
  clientName: string
  clientCode: string
  assetTag: string
  name: string
  assetClass: AssetClass
  purchaseDate: string
  capitalizationDate: string
  purchaseCost: number
  inwardFreight: number
  installationCost: number
  preOperatingCost: number
  gstItcClaimed: number
  grossCost: number
  salvageValue: number
  usefulLifeYears: number
  companyDepreciationMethod: CompanyDepreciationMethod
  shiftType: ShiftType
  incomeTaxBlockRatePercent: number
  isEligibleForAdditionalDepreciation: boolean
  location?: string | null
  department?: string | null
  custodianName?: string | null
  status: AssetStatus
  disposalDate?: string | null
  disposalProceeds?: number | null
  disposalRemarks?: string | null
  latestBookValue: number
  latestTaxWdv: number
  createdAt: string
}

export type AssetDepreciationEntryDto = {
  id: string
  fixedAssetId: string
  assetTag: string
  assetName: string
  assetClass: AssetClass
  financialYear: string
  openingBookValue: number
  bookDepreciation: number
  closingBookValue: number
  openingTaxWdv: number
  taxDepreciation: number
  closingTaxWdv: number
  timingDifference: number
  deferredTaxImpact: number
  daysPutToUseInYear: number
  isUnder180Days: boolean
  calculatedAt: string
}

export type AssetPhysicalVerificationDto = {
  id: string
  fixedAssetId: string
  assetTag: string
  assetName: string
  verificationDate: string
  verifiedBy: string
  status: PhysicalVerificationStatus
  remarks?: string | null
  locationVerified?: string | null
  createdAt: string
}

export type FixedAssetSummaryDto = {
  totalAssets: number
  activeAssets: number
  disposedAssets: number
  totalGrossBlock: number
  totalBookDepreciation: number
  totalNetBookValue: number
  totalTaxDepreciation: number
  totalTaxWdv: number
  totalTimingDifference: number
  netDeferredTaxLiability: number
  totalVerifications: number
  verifiedInLast12Months: number
  verificationCompliancePercent: number
}

export type SaveFixedAssetRequest = {
  clientId: string
  assetTag: string
  name: string
  assetClass: AssetClass
  purchaseDate: string
  capitalizationDate: string
  purchaseCost: number
  inwardFreight: number
  installationCost: number
  preOperatingCost: number
  gstItcClaimed: number
  salvageValue?: number | null
  usefulLifeYears: number
  companyDepreciationMethod: CompanyDepreciationMethod
  shiftType: ShiftType
  incomeTaxBlockRatePercent: number
  isEligibleForAdditionalDepreciation: boolean
  location?: string | null
  department?: string | null
  custodianName?: string | null
}

export type DisposeAssetRequest = {
  disposalDate: string
  disposalProceeds: number
  remarks?: string | null
}

export type RunDualDepreciationRequest = {
  clientId: string
  financialYear: string
  assetId?: string | null
  corporateTaxRate?: number | null
}

export type RecordPhysicalVerificationRequest = {
  verificationDate: string
  verifiedBy: string
  status: PhysicalVerificationStatus
  remarks?: string | null
  locationVerified?: string | null
}

export const fixedAssetApi = {
  getSummary: (clientId?: string, financialYear?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (financialYear) p.set('financialYear', financialYear)
    const qs = p.toString()
    return api<FixedAssetSummaryDto>(`/api/fixed-assets/summary${qs ? `?${qs}` : ''}`)
  },
  getAssets: (clientId?: string, assetClass?: AssetClass, status?: AssetStatus) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (assetClass) p.set('assetClass', assetClass)
    if (status) p.set('status', status)
    const qs = p.toString()
    return api<FixedAssetDto[]>(`/api/fixed-assets${qs ? `?${qs}` : ''}`)
  },
  getAssetById: (id: string) => api<FixedAssetDto>(`/api/fixed-assets/${id}`),
  createAsset: (req: SaveFixedAssetRequest) =>
    api<FixedAssetDto>('/api/fixed-assets', { method: 'POST', body: JSON.stringify(req) }),
  updateAsset: (id: string, req: SaveFixedAssetRequest) =>
    api<FixedAssetDto>(`/api/fixed-assets/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  disposeAsset: (id: string, req: DisposeAssetRequest) =>
    api<FixedAssetDto>(`/api/fixed-assets/${id}/dispose`, { method: 'POST', body: JSON.stringify(req) }),
  deleteAsset: (id: string) => api(`/api/fixed-assets/${id}`, { method: 'DELETE' }),

  runDepreciation: (req: RunDualDepreciationRequest) =>
    api<AssetDepreciationEntryDto[]>('/api/fixed-assets/depreciation', { method: 'POST', body: JSON.stringify(req) }),
  getDepreciationEntries: (assetId?: string, clientId?: string, financialYear?: string) => {
    const p = new URLSearchParams()
    if (assetId) p.set('assetId', assetId)
    if (clientId) p.set('clientId', clientId)
    if (financialYear) p.set('financialYear', financialYear)
    const qs = p.toString()
    return api<AssetDepreciationEntryDto[]>(`/api/fixed-assets/depreciation${qs ? `?${qs}` : ''}`)
  },

  recordVerification: (assetId: string, req: RecordPhysicalVerificationRequest) =>
    api<AssetPhysicalVerificationDto>(`/api/fixed-assets/${assetId}/verifications`, { method: 'POST', body: JSON.stringify(req) }),
  getVerifications: (assetId?: string, clientId?: string) => {
    const p = new URLSearchParams()
    if (assetId) p.set('assetId', assetId)
    if (clientId) p.set('clientId', clientId)
    const qs = p.toString()
    return api<AssetPhysicalVerificationDto[]>(`/api/fixed-assets/verifications${qs ? `?${qs}` : ''}`)
  }
}


// -------------------------------------------------------------
// Trial Balance & Multi-Desk Synchronizer (Phase 1 Data In)
// -------------------------------------------------------------

export interface TrialBalanceImportDto {
  id: string
  clientId: string
  clientName?: string | null
  financialYear: string
  sourceType: string
  fileName: string
  totalDebit: number
  totalCredit: number
  isBalanced: boolean
  totalLedgersCount: number
  mappedLedgersCount: number
  status: string
  syncedAt?: string | null
  syncedDesks?: string | null
  createdAt: string
  uploadedAt?: string
  isSynced?: boolean
  lastSyncedAt?: string | null
  ledgers: TrialBalanceLedgerDto[]
}

export interface TrialBalanceLedgerDto {
  id: string
  importId: string
  ledgerName: string
  tallyGroup: string
  openingBalance: number
  debitAmount: number
  creditAmount: number
  closingBalance: number
  schedule3Group: string
  form3CdCategory?: string | null
  caroCategory?: string | null
  fixedAssetBlock?: string | null
  isMapped: boolean
}

export interface ClientLedgerMappingDto {
  id: string
  clientId: string
  ledgerName: string
  schedule3Group: string
  form3CdCategory?: string | null
  caroCategory?: string | null
  fixedAssetBlock?: string | null
  createdAt: string
  updatedAt?: string | null
}

export interface UpdateLedgerMappingRequest {
  schedule3Group: string
  form3CdCategory?: string | null
  caroCategory?: string | null
  fixedAssetBlock?: string | null
  saveAsClientDefaultRule: boolean
}

export interface UploadTrialBalanceRequest {
  clientId: string
  financialYear: string
  sourceType: string
  fileName: string
  contentPayload: string
}

export interface SyncTrialBalanceResultDto {
  importId: string
  financialYear: string
  auditSynced: boolean
  auditNotes?: string | null
  schedule3Synced: boolean
  schedule3Notes?: string | null
  form3CdSynced: boolean
  form3CdNotes?: string | null
  caroSynced: boolean
  caroNotes?: string | null
  fixedAssetsSynced: boolean
  fixedAssetsNotes?: string | null
  costAuditSynced?: boolean
  costAuditNotes?: string | null
  syncedAt: string
}

export interface FinancialKpisDto {
  grossRevenue: number
  otherIncome: number
  totalIncome: number
  totalExpenses: number
  operatingProfit: number
  ebitda: number
  profitBeforeTax: number
  profitAfterTax: number
  totalAssets: number
  totalLiabilities: number
  totalDebt: number
  shareholdersEquity: number
  currentRatio: number
}

export interface TrialBalancePreviewResultDto {
  detectedSourceType: string
  delimiterUsed: string
  headerRowIndex: number
  totalLedgersCount: number
  mappedLedgersCount: number
  totalDebit: number
  totalCredit: number
  discrepancy: number
  isBalanced: boolean
  ledgers: Array<{
    name: string
    parentGroup: string
    openingBalance: number
    debitAmount: number
    creditAmount: number
    closingBalance: number
  }>
  kpis?: FinancialKpisDto | null
  diagnostics: string[]
}

export interface PreviewTrialBalanceRequest {
  contentPayload: string
  sourceType?: string | null
}

export interface TrialBalanceSampleDto {
  key: string
  title: string
  description: string
  sourceType: string
  turnoverInr: number
  ledgersCount: number
  contentPayload: string
}

export const trialBalanceApi = {
  upload: (req: UploadTrialBalanceRequest) =>
    api<TrialBalanceImportDto>('/api/trial-balance/upload', {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  preview: (req: PreviewTrialBalanceRequest) =>
    api<TrialBalancePreviewResultDto>('/api/trial-balance/preview', {
      method: 'POST',
      body: JSON.stringify(req),
    }),

  getSamples: () =>
    api<TrialBalanceSampleDto[]>('/api/trial-balance/samples'),

  listImports: (clientId?: string, financialYear?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (financialYear) p.set('financialYear', financialYear)
    const qs = p.toString()
    return api<TrialBalanceImportDto[]>(`/api/trial-balance/imports${qs ? `?${qs}` : ''}`)
  },

  getImport: (id: string) =>
    api<TrialBalanceImportDto>(`/api/trial-balance/imports/${id}`),

  updateLedgerMapping: (importId: string, ledgerId: string, req: UpdateLedgerMappingRequest) =>
    api<TrialBalanceImportDto>(`/api/trial-balance/imports/${importId}/ledgers/${ledgerId}`, {
      method: 'PUT',
      body: JSON.stringify(req),
    }),

  syncAllDesks: (importId: string, req?: { syncAudit?: boolean; syncSchedule3?: boolean; syncForm3Cd?: boolean; syncCaro?: boolean; syncFixedAssets?: boolean; syncCostAudit?: boolean }) =>
    api<SyncTrialBalanceResultDto>(`/api/trial-balance/imports/${importId}/sync`, {
      method: 'POST',
      body: JSON.stringify(req || {}),
    }),

  getClientRules: (clientId: string) =>
    api<ClientLedgerMappingDto[]>(`/api/trial-balance/clients/${clientId}/rules`),
}


// Sprint 54: Connected Corporate Banking & Maker-Checker Payout Desk
export type ConnectedBankSummary = {
  id: string
  bankAccountId: string
  clientId: string
  clientName: string
  bankName: string
  accountNumber: string
  ifscCode: string
  accountType: string
  provider: string
  corporateId: string
  status: string
  lastSyncAt?: string
  lastSyncBalance?: number
  currentBalance: number
  syncFrequencyMinutes: number
}

export type ConnectBankRequest = {
  bankAccountId: string
  provider: string
  corporateId: string
  userId: string
  apiKey: string
  apiSecret: string
  webhookSecret?: string
}

export type LiveSyncResult = {
  bankAccountId: string
  provider: string
  syncedBalance: number
  syncedTransactionsCount: number
  syncTimestamp: string
  statementId?: string
  message: string
}

export type PayoutItem = {
  id: string
  batchId: string
  payoutType: string
  beneficiaryName: string
  beneficiaryAccountNumber: string
  beneficiaryIfsc: string
  beneficiaryPan?: string
  amount: number
  paymentMode: string
  narration: string
  invoiceOrChallanRef?: string
  status: string
  utrNumber?: string
  failureReason?: string
}

export type PayoutBatch = {
  id: string
  batchNumber: string
  bankAccountId: string
  bankName: string
  accountNumber: string
  clientId: string
  clientName: string
  title: string
  totalAmount: number
  totalCount: number
  status: string
  createdByUserId: string
  makerName: string
  makerRemarks?: string
  authorizedByUserId?: string
  checkerName?: string
  authorizedAt?: string
  authMethod?: string
  authReference?: string
  rejectionReason?: string
  createdAt: string
  items: PayoutItem[]
}

export type CreatePayoutItemInput = {
  payoutType: string
  beneficiaryName: string
  beneficiaryAccountNumber: string
  beneficiaryIfsc: string
  beneficiaryPan?: string
  amount: number
  paymentMode: string
  narration: string
  invoiceOrChallanRef?: string
}

export type CreatePayoutBatchRequest = {
  bankAccountId: string
  title: string
  makerRemarks?: string
  scheduledExecutionDate?: string
  items: CreatePayoutItemInput[]
}

export type AuthorizePayoutBatchRequest = {
  authMethod: string
  otpOrToken?: string
  partnerRemarks?: string
}

export type RejectPayoutBatchRequest = {
  reason: string
}

export type GenerateTaxChallanPayoutRequest = {
  bankAccountId: string
  challanType: string
  financialYear: string
  assessmentYear: string
  majorHeadCode: string
  minorHeadCode: string
  taxAmount: number
  surchargeAmount: number
  cessAmount: number
  interestAmount: number
  feePenaltyAmount: number
  panOrTanOrGstin: string
  scheduleDate?: string
}

export const connectedBankingApi = {
  getAccounts: (clientId?: string) =>
    api<ConnectedBankSummary[]>(`/api/connected-banking/accounts${clientId ? `?clientId=${clientId}` : ''}`),
  connectAccount: (req: ConnectBankRequest) =>
    api<ConnectedBankSummary>('/api/connected-banking/accounts/connect', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  syncFeed: (id: string) =>
    api<LiveSyncResult>(`/api/connected-banking/accounts/${id}/sync`, {
      method: 'POST'
    }),
  getPayouts: (clientId?: string, status?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.set('clientId', clientId)
    if (status) params.set('status', status)
    const qs = params.toString() ? `?${params.toString()}` : ''
    return api<PayoutBatch[]>(`/api/connected-banking/payouts${qs}`)
  },
  createPayoutBatch: (req: CreatePayoutBatchRequest) =>
    api<PayoutBatch>('/api/connected-banking/payouts', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  submitPayoutBatch: (id: string) =>
    api<{ success: boolean; message: string }>(`/api/connected-banking/payouts/${id}/submit`, {
      method: 'POST'
    }),
  authorizePayoutBatch: (id: string, req: AuthorizePayoutBatchRequest) =>
    api<PayoutBatch>(`/api/connected-banking/payouts/${id}/authorize`, {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  rejectPayoutBatch: (id: string, req: RejectPayoutBatchRequest) =>
    api<{ success: boolean; message: string }>(`/api/connected-banking/payouts/${id}/reject`, {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  generateTaxChallan: (req: GenerateTaxChallanPayoutRequest) =>
    api<PayoutBatch>('/api/connected-banking/payouts/tax-challan', {
      method: 'POST',
      body: JSON.stringify(req)
    })
}

// ==========================================
// Bank & Ledger Auto-Reconciliation Engine (Tally / Busy Sync)
// ==========================================

export type ErpType = 'TallyPrime' | 'BusyAccounting'
export type AgentSyncStatus = 'Offline' | 'Connected' | 'Syncing' | 'Error'
export type ErpVoucherType = 'Payment' | 'Receipt' | 'Journal' | 'Contra' | 'Sales' | 'Purchase'
export type VoucherReconciliationStatus = 'Unreconciled' | 'AutoMatched' | 'ManuallyReconciled' | 'Disputed' | 'Excluded'
export type OutgoingVoucherStatus = 'PendingApproval' | 'QueuedForAgent' | 'PostedToErp' | 'Failed' | 'Rejected'
export type AuditReasonCategory = 'DepreciationSec32' | 'TaxProvisionAy2526' | 'Sa700AuditAdjustment' | 'PrepaidAmortization' | 'BadDebtsWriteoff' | 'ForeignExchangeFxAdjustment' | 'OtherAuditEntry'
export type ReconciliationMatchRule = 'ExactAmountAndDate' | 'ChequeOrUtrMatch' | 'TdsNetDeductionMatch' | 'ToleranceRoundingMatch' | 'MultiInvoiceBundleMatch'
export type ReconciliationMatchStatus = 'Suggested' | 'Approved' | 'Rejected'

export type ErpSyncAgentConfigDto = {
  id: string
  clientId: string
  clientName: string
  clientCode: string
  agentName: string
  agentToken: string
  erpType: ErpType
  hostUrl: string
  companyName: string
  syncStatus: AgentSyncStatus
  lastHeartbeatAt?: string | null
  lastSyncAt?: string | null
  syncFrequencyMinutes: number
  syncDaybook: boolean
  syncMasters: boolean
  syncBankFeeds: boolean
  totalVouchersSynced: number
  totalMastersSynced: number
  isActive: boolean
  createdAt: string
}

export type CreateOrUpdateAgentConfigRequest = {
  id?: string
  clientId: string
  agentName: string
  erpType: ErpType
  hostUrl: string
  companyName: string
  syncFrequencyMinutes: number
  syncDaybook: boolean
  syncMasters: boolean
  syncBankFeeds: boolean
}

export type ErpLedgerVoucherDto = {
  id: string
  clientId: string
  clientName: string
  agentConfigId: string
  erpType: ErpType
  voucherNumber: string
  voucherGuid: string
  voucherType: ErpVoucherType
  voucherDate: string
  effectiveDate: string
  amount: number
  debitLedger: string
  creditLedger: string
  narration: string
  chequeNumber?: string | null
  instrumentDate?: string | null
  bankPartyName?: string | null
  bankClearanceDate?: string | null
  reconciliationStatus: VoucherReconciliationStatus
  createdAt: string
}

export type CreateOutgoingVoucherRequest = {
  clientId: string
  agentConfigId: string
  voucherType: ErpVoucherType
  voucherDate: string
  referenceNumber: string
  debitLedger: string
  creditLedger: string
  amount: number
  narration: string
  auditReason: AuditReasonCategory
}

export type ErpOutgoingVoucherDto = {
  id: string
  clientId: string
  clientName: string
  agentConfigId: string
  voucherType: ErpVoucherType
  voucherDate: string
  referenceNumber: string
  debitLedger: string
  creditLedger: string
  amount: number
  narration: string
  auditReason: AuditReasonCategory
  postingStatus: OutgoingVoucherStatus
  generatedXmlPayload?: string | null
  erpVoucherNumber?: string | null
  errorMessage?: string | null
  authorizedByName?: string | null
  authorizedAt?: string | null
  createdAt: string
}

export type RunAutoReconciliationRequest = {
  clientId: string
  bankAccountId: string
  fromDate?: string | null
  toDate?: string | null
}

export type BankLedgerReconciliationMatchDto = {
  id: string
  clientId: string
  clientName: string
  bankAccountId: string
  bankTransactionId: string
  transactionDate: string
  narration: string
  transactionType: string
  erpLedgerVoucherId?: string | null
  erpVoucherNumber?: string | null
  voucherDate?: string | null
  debitLedger?: string | null
  creditLedger?: string | null
  matchRule: ReconciliationMatchRule
  confidenceScore: number
  bankAmount: number
  ledgerAmount: number
  varianceAmount: number
  varianceExplanation?: string | null
  matchedVoucherNumbers: string
  status: ReconciliationMatchStatus
  reconciledByName?: string | null
  reconciledAt?: string | null
  createdAt: string
}

export type ReconcileMatchActionRequest = {
  status: ReconciliationMatchStatus
  notes?: string
}

export type ReconciliationSummaryDto = {
  totalBankTransactions: number
  reconciledCount: number
  pendingCount: number
  totalReconciledAmount: number
  totalUnreconciledAmount: number
  reconciledPercentage: number
  highConfidenceSuggestionsCount: number
}

export const ledgerSyncApi = {
  getAgentConfigs: (clientId?: string) =>
    api<ErpSyncAgentConfigDto[]>(`/api/ledger-sync/agents${clientId ? `?clientId=${clientId}` : ''}`),
  getAgentConfig: (id: string) =>
    api<ErpSyncAgentConfigDto>(`/api/ledger-sync/agents/${id}`),
  saveAgentConfig: (req: CreateOrUpdateAgentConfigRequest) =>
    api<ErpSyncAgentConfigDto>('/api/ledger-sync/agents', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  deleteAgentConfig: (id: string) =>
    api<void>(`/api/ledger-sync/agents/${id}`, {
      method: 'DELETE'
    }),
  getVouchers: (clientId?: string, fromDate?: string, toDate?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.append('clientId', clientId)
    if (fromDate) params.append('fromDate', fromDate)
    if (toDate) params.append('toDate', toDate)
    const qs = params.toString()
    return api<ErpLedgerVoucherDto[]>(`/api/ledger-sync/vouchers${qs ? `?${qs}` : ''}`)
  },
  createOutgoingVoucher: (req: CreateOutgoingVoucherRequest) =>
    api<ErpOutgoingVoucherDto>('/api/ledger-sync/outgoing-vouchers', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  authorizeOutgoingVoucher: (id: string) =>
    api<ErpOutgoingVoucherDto>(`/api/ledger-sync/outgoing-vouchers/${id}/authorize`, {
      method: 'POST'
    }),
  getOutgoingVouchers: (clientId?: string) =>
    api<ErpOutgoingVoucherDto[]>(`/api/ledger-sync/outgoing-vouchers${clientId ? `?clientId=${clientId}` : ''}`),
  runAutoReconciliation: (req: RunAutoReconciliationRequest) =>
    api<BankLedgerReconciliationMatchDto[]>('/api/ledger-sync/reconciliation/auto-match', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  getReconciliationMatches: (clientId?: string, bankAccountId?: string) => {
    const params = new URLSearchParams()
    if (clientId) params.append('clientId', clientId)
    if (bankAccountId) params.append('bankAccountId', bankAccountId)
    const qs = params.toString()
    return api<BankLedgerReconciliationMatchDto[]>(`/api/ledger-sync/reconciliation/matches${qs ? `?${qs}` : ''}`)
  },
  processReconciliationAction: (id: string, req: ReconcileMatchActionRequest) =>
    api<BankLedgerReconciliationMatchDto>(`/api/ledger-sync/reconciliation/matches/${id}/action`, {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  getReconciliationSummary: (clientId: string, bankAccountId: string) =>
    api<ReconciliationSummaryDto>(`/api/ledger-sync/reconciliation/summary?clientId=${clientId}&bankAccountId=${bankAccountId}`),
  getBridgeBundle: (agentId: string) =>
    // POST: each bundle carries a newly issued agent token; the previous token stops working
    api<WindowsTallyBridgeBundleDto>(`/api/ledger-sync/agents/${agentId}/bridge-bundle`, { method: 'POST' }),
}

export interface WindowsTallyBridgeBundleDto {
  agentId: string
  agentName: string
  companyName: string
  hostUrl: string
  scriptFileName: string
  configFileName: string
  powerShellScript: string
  appSettingsJson: string
  dotNetRunCommand: string
}

