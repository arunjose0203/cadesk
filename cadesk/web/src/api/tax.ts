import { api } from './client.ts'

// -------------------------------------------------------------
// Sprint 14: Direct Tax Computation & Regime Comparison Types
// -------------------------------------------------------------

export type TaxSlabBreakdown = {
  slabRange: string
  ratePercent: number
  taxableInSlab: number
  taxAmount: number
}

export type RegimeTaxResult = {
  regime: string
  grossSalary: number
  standardDeduction: number
  netSalary: number
  housePropertyIncome: number
  businessIncome: number
  capitalGainsStcg: number
  capitalGainsLtcg: number
  otherSourcesIncome: number
  grossTotalIncome: number
  chapterViaDeductions: number
  taxableIncome: number
  baseTax: number
  specialRateTax: number
  rebate87A: number
  surcharge: number
  cess: number
  totalTaxLiability: number
  prepaidTaxes: number
  netPayableOrRefund: number
  slabBreakdown: TaxSlabBreakdown[]
}

export type RegimeComparisonDto = {
  oldRegime: RegimeTaxResult
  newRegime: RegimeTaxResult
  recommendedRegime: string
  taxSavings: number
  recommendationReason: string
}

export type CalculateTaxRequest = {
  clientId: string
  assessmentYear: string
  financialYear: string
  taxpayerCategory?: string | null
  optedRegime?: string | null
  // Salary
  grossSalary: number
  hraReceived: number
  rentPaid: number
  isMetro: boolean
  professionalTax: number
  // House property
  annualRentReceived: number
  municipalTaxesPaid: number
  housingLoanInterest: number
  isSelfOccupied: boolean
  // Business
  businessGrossTurnover: number
  netProfit: number
  presumptiveSection?: string | null
  // Capital gains
  stcg111A: number
  stcgNormal: number
  ltcg112A: number
  ltcg112: number
  // Other sources
  savingsInterest: number
  fdInterest: number
  dividendIncome: number
  otherIncome: number
  // Deductions
  section80C: number
  section80Ccd1B: number
  section80D: number
  section80E: number
  section80G: number
  section80Tta: number
  // Taxes paid
  tdsPaid: number
  tcsPaid: number
  advanceTaxPaid: number
  selfAssessmentTaxPaid: number
  notes?: string | null
}

export type TaxComputationDto = {
  id: string
  clientId: string
  clientName?: string | null
  assessmentYear: string
  financialYear: string
  taxpayerCategory: string
  optedRegime: string
  status: string
  grossSalary: number
  salaryDeductions: number
  netSalary: number
  housePropertyIncome: number
  businessIncome: number
  capitalGainsStcg: number
  capitalGainsLtcg: number
  otherSourcesIncome: number
  grossTotalIncome: number
  chapterViaDeductions: number
  totalTaxableIncome: number
  taxOnIncome: number
  rebate87A: number
  surcharge: number
  cess: number
  totalTaxLiability: number
  tdsTcsCredit: number
  advanceTaxPaid: number
  selfAssessmentTax: number
  netTaxPayableOrRefund: number
  comparison: RegimeComparisonDto
  notes?: string | null
  createdAt: string
  updatedAt?: string | null
  businessComputation?: BusinessTaxComputationResultDto | null
  extendedPersonalComputation?: PersonalExtendedTaxResultDto | null
  trustComputation?: TrustTaxResultDto | null
}

export type CalculateTrustTaxRequest = {
  clientId: string
  assessmentYear: string
  financialYear: string
  returnFurnishedSection: '139-4A' | '139-4B' | '139-4C' | '139-4D'
  sectionExemptionClaimed: string
  statusOrCompanyType: '4' | '5' | '6' | '7'
  projectOrInstitutionName?: string | null
  registration12AbNo?: string | null
  registration12AbDate?: string | null
  incorporationDate?: string | null
  notes?: string | null
  corpusDonations80G: number
  corpusDonationsOther: number
  grantsReceivedGovt: number
  grantsReceivedCorporate: number
  otherSpecificAndGeneralDonations: number
  foreignContributions: number
  anonymousDonationsReceived: number
  receiptsFromMainObjects: number
  receiptsIncidental: number
  rentIncome: number
  dividendIncome: number
  interestIncome: number
  revenueApplicationCharitable: number
  capitalApplicationCharitable: number
  activityCategory: 'Educational' | 'MedicalRelief' | 'ReliefOfPoor' | 'Religious' | 'GeneralPublicUtility'
  disallowedApplication40aOr40A3: number
  form10AccumulationUs11_2: number
  form10Furnished: boolean
  form10FilingDate?: string | null
  specifiedViolationIncome115BBI: number
  corpusFundClosing: number
  accumulatedFundClosing: number
  securedLoans: number
  unsecuredLoans: number
  fixedAssetsGrossBlock: number
  fixedAssetsDepreciation: number
  fixedAssetsNetBlock: number
  investmentsSec11_5: number
  sundryDebtors: number
  cashAndBankBalances: number
  loansAndAdvances: number
  sundryCreditors: number
  provisions: number
  tdsCredit: number
  tcsCredit: number
  advanceTaxPaid: number
  selfAssessmentTaxPaid: number
  interest234A: number
  interest234B: number
  interest234C: number
  lateFee234F: number
}

export type TrustTaxResultDto = {
  assessmentYear: string
  financialYear: string
  returnFurnishedSection: string
  sectionExemptionClaimed: string
  grossVoluntaryNonCorpus: number
  corpusExempt11_1d: number
  otherObjectAndInvestmentReceipts: number
  totalEligibleIncome: number
  statutoryAccumulation15Pct: number
  required85PctApplication: number
  totalApplicationClaimed: number
  disallowedApplication: number
  netAllowedApplication: number
  form10Accumulation: number
  anonymousDonationsTotal: number
  anonymousDonationsTaxable115BBC: number
  shortfallTaxableNormalIncome: number
  specifiedIncome115BBI: number
  totalTaxableIncome: number
  taxOnNormalShortfall: number
  taxOnAnonymous115BBC: number
  taxOn115BBI: number
  surcharge: number
  cess: number
  interestAndFee: number
  totalTaxLiability: number
  prepaidTaxes: number
  netPayableOrRefund: number
  summaryNote: string
  normalizedInput: CalculateTrustTaxRequest
}

export type SalaryEmployerInput = {
  employerName: string
  tanOfEmployer?: string | null
  natureOfEmployment: string
  grossSalary: number
  tdsDeducted: number
  address?: string | null
  city?: string | null
  stateCode?: string | null
  pinCode?: string | null
}

export type HousePropertyInput = {
  address: string
  city?: string | null
  stateCode?: string | null
  pinCode?: string | null
  usageType: 'S' | 'L' | 'D'
  annualRent: number
  municipalTaxes: number
  loanInterest: number
  isCoOwned: boolean
  assesseeSharePercent: number
}

export type ForeignAssetInput = {
  countryName: string
  countryCode: string
  institutionName: string
  address: string
  zipCode: string
  accountNumber: string
  openDate: string
  peakBalanceInr: number
  closingBalanceInr: number
  incomeAccruedInr: number
}

export type ScheduleAlInput = {
  immovablePropertyValue: number
  immovableDescription: string
  bankDeposits: number
  sharesAndSecurities: number
  insurancePolicies: number
  loansAndAdvancesGiven: number
  cashInHand: number
  jewelleryAndBullion: number
  vehiclesAndOther: number
  liabilitiesIncurred: number
}

export type CapitalGainTradeEntry = {
  brokerSource: string
  assetCategory: '111A' | '112A' | '112' | 'STCG_NORMAL' | 'VDA'
  isinCode?: string | null
  assetName: string
  buyDate?: string | null
  sellDate?: string | null
  quantity: number
  saleValue: number
  costOfAcquisition: number
  fairMarketValueJan2018: number
  transferExpenses: number
}

export type CalculatePersonalExtendedTaxRequest = {
  clientId: string
  assessmentYear: string
  financialYear: string
  returnFormType: 'ITR-2' | 'ITR-3'
  taxpayerCategory: string
  statusType: 'I' | 'H'
  optedRegime: 'auto' | 'new' | 'old'
  notes?: string | null
  grossSalary: number
  hraReceived: number
  rentPaid: number
  isMetro: boolean
  professionalTax: number
  employers?: SalaryEmployerInput[] | null
  annualRentReceived: number
  municipalTaxesPaid: number
  housingLoanInterest: number
  isSelfOccupied: boolean
  houseProperties?: HousePropertyInput[] | null
  stcg111ASaleValue: number
  stcg111ACost: number
  stcg111A: number
  stcgNormal: number
  ltcg112ASaleValue: number
  ltcg112ACost: number
  ltcg112A: number
  ltcg112SaleValue: number
  ltcg112Cost: number
  ltcg112: number
  vdaConsideration: number
  vdaCostOfAcquisition: number
  vdaIncome115BBH: number
  savingsInterest: number
  fdInterest: number
  dividendIncome: number
  otherSourcesIncome: number
  section80C: number
  section80Ccd1B: number
  section80D: number
  section80E: number
  section80G: number
  section80Tta: number
  deduction10AA: number
  deduction35AD: number
  businessName: string
  natureOfBusinessCode: string
  isTaxAuditApplicable: boolean
  propCapital: number
  reservesAndSurplus: number
  securedLoans: number
  unsecuredLoans: number
  tradePayables: number
  otherCurrentLiabilities: number
  fixedAssetsGrossBlock: number
  fixedAssetsAccumulatedDep: number
  fixedAssetsNetBlock: number
  inventories: number
  tradeReceivables: number
  cashAndBankBalances: number
  loansAndAdvancesAsset: number
  revenueFromOperations: number
  otherBusinessIncome: number
  purchasesAndDirectCost: number
  changesInInventories: number
  employeeBenefitExpense: number
  financeCost: number
  depreciationPerBooks: number
  auditFee: number
  otherBusinessExpenses: number
  disallowSec36: number
  disallowSec37: number
  disallowSec40a: number
  disallowSec40A3: number
  disallowSec43B: number
  disallowSec43BhMsme: number
  incomeTaxDepreciationSec32: number
  broughtForwardBusinessLoss: number
  depreciationBlocks?: DepreciationBlockInput[] | null
  tdsSalary: number
  tdsOtherThanSalary: number
  tcsPaid: number
  advanceTaxPaid: number
  selfAssessmentTaxPaid: number
  interest234A: number
  interest234B: number
  interest234C: number
  lateFee234F: number
  advanceTaxChallans?: ChallanTaxPaymentInput[] | null
  tdsCreditEntries?: TdsCreditLineInput[] | null
  foreignAssets?: ForeignAssetInput[] | null
  scheduleAl?: ScheduleAlInput | null
  capitalGainTrades?: CapitalGainTradeEntry[] | null
}

export type PersonalRegimeBreakdownDto = {
  regime: 'new' | 'old'
  grossSalary: number
  salaryDeductions: number
  netSalary: number
  housePropertyIncome: number
  businessBookProfit: number
  businessDisallowances: number
  depreciationBooks: number
  depreciationIncomeTax32: number
  businessIncomeNetPgbp: number
  stcg111A: number
  stcgNormal: number
  ltcg112A: number
  ltcg112: number
  vdaIncome115BBH: number
  totalCapitalGainsAndVda: number
  otherSourcesIncome: number
  grossTotalIncome: number
  chapterViaDeductions: number
  taxableIncome: number
  slabTaxOnNormalIncome: number
  taxOnStcg111A: number
  taxOnLtcg112A: number
  taxOnLtcg112: number
  taxOnVda115BBH: number
  specialRateTax: number
  rebate87A: number
  surcharge: number
  cess: number
  amtTotalTax115JC: number
  isAmtApplied: boolean
  interestAndFee: number
  totalTaxLiability: number
  prepaidTaxes: number
  netPayableOrRefund: number
  slabBreakdown: TaxSlabBreakdown[]
}

export type PersonalExtendedTaxResultDto = {
  returnFormType: 'ITR-2' | 'ITR-3'
  statusType: 'I' | 'H'
  assessmentYear: string
  financialYear: string
  oldRegime: PersonalRegimeBreakdownDto
  newRegime: PersonalRegimeBreakdownDto
  selectedRegime: 'new' | 'old'
  recommendedRegime: string
  taxSavings: number
  recommendationReason: string
  activeSummary: PersonalRegimeBreakdownDto
  normalizedInput: CalculatePersonalExtendedTaxRequest
}

export type PersonalPrefillResponseDto = {
  prefilledRequest: CalculatePersonalExtendedTaxRequest
  sources: { module: string; found: boolean; summary: string }[]
}

export type PartnerShareInput = {
  name: string
  pan: string
  status: string
  sharePercent: number
  capitalBalance: number
  interestRatePercent: number
  interestPaid: number
  remunerationPaid: number
}

export type KeyPersonInput = {
  name: string
  designation: string
  pan?: string | null
  din?: string | null
}

export type ShareholderInput = {
  name: string
  pan: string
  shareType: string
  numberOfShares: number
  faceValuePerShare: number
  issuePricePerShare: number
  residentialStatus: string
}

export type DepreciationBlockInput = {
  blockKey: string
  label: string
  ratePercent: number
  openingWdv: number
  additionsMoreThan180Days: number
  additionsLessThan180Days: number
  deletions: number
  additionalDepreciation: number
  explicitTaxDepreciation?: number | null
}

export type ChallanTaxPaymentInput = {
  bsrCode: string
  depositDate: string
  challanSerialNo: string
  amount: number
}

export type TdsCreditLineInput = {
  tanOfDeductor: string
  deductorName: string
  tdsSection: string
  grossAmount: number
  tdsClaimed: number
}

export type CalculateBusinessTaxRequest = {
  clientId: string
  assessmentYear: string
  financialYear: string
  entityType: 'firm' | 'company'
  subType: string
  corporateRegime: 'auto' | 'normal' | '115BAA' | '115BAB'
  isSmallTurnover25Percent: boolean
  incorporationDate?: string | null
  isTaxAuditApplicable: boolean
  isIndAsApplicable: boolean
  natureOfBusinessCode: string
  notes?: string | null

  partnerOrShareCapital: number
  authorisedShareCapital: number
  reservesAndSurplus: number
  longTermBorrowings: number
  shortTermBorrowings: number
  deferredTaxLiability: number
  tradePayables: number
  otherCurrentLiabilities: number
  fixedAssetsGrossBlock: number
  fixedAssetsAccumulatedDep: number
  fixedAssetsNetBlock: number
  capitalWip: number
  nonCurrentInvestments: number
  currentInvestments: number
  inventories: number
  tradeReceivables: number
  cashAndBankBalances: number
  loansAndAdvances: number
  otherCurrentAssets: number

  revenueFromOperations: number
  otherIncome: number
  interestIncome: number
  dividendIncome: number
  rentIncome: number
  purchasesAndDirectCost: number
  changesInInventories: number
  employeeBenefitExpense: number
  partnerRemunerationDebited: number
  financeCost: number
  partnerInterestDebited: number
  depreciationPerBooks: number
  auditFee: number
  otherExpenses: number
  taxProvisionCurrent: number
  taxProvisionDeferred: number
  balanceBroughtForwardPl: number

  disallowSec36: number
  disallowSec37: number
  disallowSec40a: number
  disallowSec40A3: number
  disallowSec43B: number
  disallowSec43BhMsme: number
  otherDisallowances: number
  allowableDeductionsUs32Etc: number
  incomeTaxDepreciationSec32: number
  deductionSec10AA: number
  deductionSec35AD: number

  housePropertyIncome: number
  stcg111A: number
  stcgNormal: number
  ltcg112A: number
  ltcg112: number
  otherSourcesIncome: number
  deduction80G: number
  deduction80Jjaa: number
  deduction80M: number
  otherChapViaDeductions: number
  broughtForwardBusinessLoss: number
  unabsorbedDepreciation: number

  matCreditBroughtForward: number
  amtCreditBroughtForward: number
  matAdditionsOther: number
  matDeductionsOther: number

  advanceTaxPaid: number
  tdsCredit: number
  tcsCredit: number
  selfAssessmentTaxPaid: number
  interest234A: number
  interest234B: number
  interest234C: number
  lateFee234F: number

  partners?: PartnerShareInput[] | null
  keyPersons?: KeyPersonInput[] | null
  shareholders?: ShareholderInput[] | null
  depreciationBlocks?: DepreciationBlockInput[] | null
  advanceTaxChallans?: ChallanTaxPaymentInput[] | null
  tdsCreditEntries?: TdsCreditLineInput[] | null
}

export type BusinessRegimeSummaryDto = {
  regimeCode: string
  regimeLabel: string
  taxableIncome: number
  taxAtNormalRates: number
  taxAtSpecialRates: number
  baseTax: number
  surchargeBeforeMarginalRelief: number
  marginalRelief: number
  surcharge: number
  healthAndEducationCess: number
  grossTaxBeforeMatAmt: number
  matOrAmtBaseTax: number
  matOrAmtSurcharge: number
  matOrAmtCess: number
  matOrAmtTotalTax: number
  isMatOrAmtApplied: boolean
  matOrAmtCreditUtilized: number
  matOrAmtCreditGenerated: number
  interestAndFee: number
  totalTaxLiability: number
  prepaidTaxes: number
  netTaxPayableOrRefund: number
  isEligible: boolean
  ineligibilityOrNotes: string
}

export type BusinessTaxComputationResultDto = {
  entityType: string
  subType: string
  assessmentYear: string
  financialYear: string
  totalRevenue: number
  totalExpensesBeforeTax: number
  bookProfitBeforeTax: number
  bookProfitAfterTax: number
  totalDisallowancesAddedBack: number
  firmBookProfitUs40b: number
  maxAllowableRemuneration40bv: number
  allowableRemuneration40b: number
  disallowedRemuneration40b: number
  disallowedPartnerInterest40b: number
  depreciationPerBooks: number
  incomeTaxDepreciationSec32: number
  otherHeadIncomesExcludedFromPl: number
  computedBusinessIncomeBeforeLoss: number
  broughtForwardLossSetOff: number
  netPgbpIncome: number
  housePropertyIncome: number
  capitalGainsTotal: number
  otherSourcesIncome: number
  grossTotalIncome: number
  chapterViaAllowed: number
  totalTaxableIncome: number
  matBookProfit115JB: number
  amtAdjustedTotalIncome115JC: number
  selectedRegimeCode: string
  recommendedRegimeCode: string
  savingsVsAlternative: number
  activeSummary: BusinessRegimeSummaryDto
  alternatives: BusinessRegimeSummaryDto[]
  normalizedInput: CalculateBusinessTaxRequest
}

export type BusinessPrefillSourceNote = { module: string; found: boolean; summary: string }

export type BusinessPrefillResponseDto = {
  prefilledRequest: CalculateBusinessTaxRequest
  sources: BusinessPrefillSourceNote[]
}

export type IncomeTaxJsonExportIssue = {
  severity: 'error' | 'warning'
  path: string
  code: string
  message: string
}

export type IncomeTaxJsonExportResult = {
  formType: string
  schemaVersion: string
  assessmentYear: string
  financialYear: string
  fileName: string
  validAgainstSchema: boolean
  schemaErrorCount: number
  jsonContent: string
  issues: IncomeTaxJsonExportIssue[]
}

export type ExportItrJsonRequest = {
  fatherName?: string | null
  dob?: string | null
  residenceNo?: string | null
  localityOrArea?: string | null
  city?: string | null
  stateCode?: string | null
  pinCode?: string | null
  mobileNo?: string | null
  emailAddress?: string | null
  employerCategory?: string | null
  returnFileSec?: number | null
  place?: string | null
  ifscCode?: string | null
  bankName?: string | null
  bankAccountNo?: string | null
  bankAccountType?: string | null
  intermediaryCity?: string | null
  optOutNewRegime?: boolean | null
  salaryIncome?: number | null
  otherSourcesIncome?: number | null
  chapterVia80C?: number | null
  tdsPaid?: number | null
  advanceTaxPaid?: number | null
  capacity?: string | null
  verificationName?: string | null
  verificationPan?: string | null
  dateOfIncorporation?: string | null
  useIndAs?: boolean | null
  itrFilingDueDate?: string | null
}

export type ExportForm3CdJsonRequest = {
  auditorName?: string | null
  auditorMembershipNo?: string | null
  caFirmName?: string | null
  firmRegNum?: string | null
  auditorAddress?: string | null
  auditorCity?: string | null
  auditorStateCode?: string | null
  auditorPinCode?: string | null
  place?: string | null
  signingDate?: string | null
  auditReportDate?: string | null
  otherLawActCode?: string | null
  assesseeCity?: string | null
  assesseeStateCode?: string | null
  assesseePinCode?: string | null
  numberOfBranches?: number | null
}

export const taxApi = {
  preview: (req: CalculateTaxRequest) => api<RegimeComparisonDto>('/api/tax/preview', { method: 'POST', body: JSON.stringify(req) }),
  save: (req: CalculateTaxRequest) => api<TaxComputationDto>('/api/tax/computations', { method: 'POST', body: JSON.stringify(req) }),
  list: (clientId?: string, ay?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (ay) p.set('assessmentYear', ay)
    const qs = p.toString()
    return api<TaxComputationDto[]>(`/api/tax/computations${qs ? `?${qs}` : ''}`)
  },
  get: (id: string) => api<TaxComputationDto>(`/api/tax/computations/${id}`),
  updateStatus: (id: string, status: string) => api<TaxComputationDto>(`/api/tax/computations/${id}/status?status=${encodeURIComponent(status)}`, { method: 'PUT' }),
  delete: (id: string) => api<void>(`/api/tax/computations/${id}`, { method: 'DELETE' }),
  importAis: (req: { clientId: string; aisJson: string; financialYear?: string }) =>
    api<TaxComputationDto>('/api/tax/computations/import-ais', { method: 'POST', body: JSON.stringify(req) }),
  exportItr1: (id: string, req: ExportItrJsonRequest = {}) =>
    api<IncomeTaxJsonExportResult>(`/api/tax/computations/${id}/export-itr1`, { method: 'POST', body: JSON.stringify(req) }),
  prefillBusiness: (req: { clientId: string; financialYear?: string; assessmentYear?: string; entityType?: string }) =>
    api<BusinessPrefillResponseDto>('/api/tax/business/prefill', { method: 'POST', body: JSON.stringify(req) }),
  previewBusiness: (req: CalculateBusinessTaxRequest) =>
    api<BusinessTaxComputationResultDto>('/api/tax/business/preview', { method: 'POST', body: JSON.stringify(req) }),
  saveBusiness: (req: CalculateBusinessTaxRequest) =>
    api<TaxComputationDto>('/api/tax/business/computations', { method: 'POST', body: JSON.stringify(req) }),
  exportItr5: (id: string, req: ExportItrJsonRequest = {}) =>
    api<IncomeTaxJsonExportResult>(`/api/tax/computations/${id}/export-itr5`, { method: 'POST', body: JSON.stringify(req) }),
  exportItr6: (id: string, req: ExportItrJsonRequest = {}) =>
    api<IncomeTaxJsonExportResult>(`/api/tax/computations/${id}/export-itr6`, { method: 'POST', body: JSON.stringify(req) }),
  prefillPersonal: (req: { clientId: string; financialYear?: string; assessmentYear?: string; entityType?: string }, returnFormType: 'ITR-2' | 'ITR-3' = 'ITR-3') =>
    api<PersonalPrefillResponseDto>(`/api/tax/personal/prefill?returnFormType=${encodeURIComponent(returnFormType)}`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),
  previewPersonal: (req: CalculatePersonalExtendedTaxRequest) =>
    api<PersonalExtendedTaxResultDto>('/api/tax/personal/preview', { method: 'POST', body: JSON.stringify(req) }),
  savePersonal: (req: CalculatePersonalExtendedTaxRequest) =>
    api<TaxComputationDto>('/api/tax/personal/computations', { method: 'POST', body: JSON.stringify(req) }),
  exportItr2: (id: string, req: ExportItrJsonRequest = {}) =>
    api<IncomeTaxJsonExportResult>(`/api/tax/computations/${id}/export-itr2`, { method: 'POST', body: JSON.stringify(req) }),
  exportItr3: (id: string, req: ExportItrJsonRequest = {}) =>
    api<IncomeTaxJsonExportResult>(`/api/tax/computations/${id}/export-itr3`, { method: 'POST', body: JSON.stringify(req) }),
  previewTrust: (req: CalculateTrustTaxRequest) =>
    api<TrustTaxResultDto>('/api/tax/trust/preview', { method: 'POST', body: JSON.stringify(req) }),
  saveTrust: (req: CalculateTrustTaxRequest) =>
    api<TaxComputationDto>('/api/tax/trust/computations', { method: 'POST', body: JSON.stringify(req) }),
  exportItr7: (id: string, req: ExportItrJsonRequest = {}) =>
    api<IncomeTaxJsonExportResult>(`/api/tax/computations/${id}/export-itr7`, { method: 'POST', body: JSON.stringify(req) }),
}


// -------------------------------------------------------------
// Sprint 17: TDS Management & Form 26Q/27Q Types
// -------------------------------------------------------------

export type TdsLowerDeductionCertificateDto = {
  id: string
  clientId: string
  clientName?: string | null
  deducteePan: string
  deducteeName: string
  section: string
  certificateNumber: string
  financialYear: string
  validFrom: string
  validTo: string
  specifiedRate: number
  thresholdAmount: number
  utilizedAmount: number
  remainingAmount: number
  createdAt: string
}

export type CreateLdcRequest = {
  clientId: string
  deducteePan: string
  deducteeName: string
  section: string
  certificateNumber: string
  financialYear: string
  validFrom: string
  validTo: string
  specifiedRate: number
  thresholdAmount: number
}

export type TdsChallanDto = {
  id: string
  clientId: string
  clientName?: string | null
  quarter: string
  financialYear: string
  bsrCode: string
  challanDate: string
  challanSerialNumber: string
  sectionCode: string
  minorHead: string
  tdsAmount: number
  surcharge: number
  cess: number
  interest: number
  lateFee234E: number
  totalChallanAmount: number
  allocatedAmount: number
  unallocatedBalance: number
  deductionsCount: number
  notes?: string | null
  createdAt: string
  isBookEntry?: boolean
  isNil?: boolean
}

export type CreateTdsChallanRequest = {
  clientId: string
  quarter: string
  financialYear: string
  bsrCode: string
  challanDate: string
  challanSerialNumber: string
  sectionCode: string
  minorHead?: string | null
  tdsAmount: number
  surcharge: number
  cess: number
  interest: number
  lateFee234E: number
  notes?: string | null
  isBookEntry?: boolean
  isNil?: boolean
}

export type TdsDeductionDto = {
  id: string
  clientId: string
  clientName?: string | null
  challanId?: string | null
  challanBsr?: string | null
  challanDate?: string | null
  challanSerial?: string | null
  formType: string
  quarter: string
  financialYear: string
  deducteePan: string
  deducteeName: string
  section: string
  paymentDate: string
  amountPaid: number
  tdsRate: number
  tdsAmount: number
  surcharge: number
  cess: number
  totalTaxDeducted: number
  deductionDate: string
  certificateId?: string | null
  certificateNumber?: string | null
  higherRateReason: string
  bookingStatus: string
  createdAt: string
  deducteeCode?: string | null
  remarkCode?: string | null
  remittanceCode?: string | null
  countryCode?: string | null
  taxRateSource?: string | null
  ackNumber?: string | null
  optedOutNewRegime?: boolean | null
}

export type RecordTdsDeductionRequest = {
  clientId: string
  formType?: string | null
  quarter: string
  financialYear: string
  deducteePan: string
  deducteeName: string
  section: string
  paymentDate: string
  amountPaid: number
  deductionDate?: string | null
  certificateId?: string | null
  forceHigherRate206Ab?: boolean | null
  customRate?: number | null
  deducteeCode?: string | null
  remarkCode?: string | null
  remittanceCode?: string | null
  countryCode?: string | null
  taxRateSource?: string | null
  ackNumber?: string | null
  optedOutNewRegime?: boolean | null
}

export type MapDeductionsToChallanRequest = {
  challanId: string
  deductionIds: string[]
}

export type CalculateTdsInterestRequest = {
  deductionDate: string
  paymentDate?: string | null
  depositDate: string
  tdsAmount: number
}

export type TdsInterestResultDto = {
  delayDeductionMonths: number
  delayDeductionInterest: number
  delayDepositMonths: number
  delayDepositInterest: number
  totalInterest: number
}

export type TdsSummaryDto = {
  totalDeductionsCount: number
  totalTaxDeducted: number
  totalDeposited: number
  totalPendingDeposit: number
  activeLdcCount: number
  totalChallansCount: number
}

export type TdsDeductorProfileDto = {
  clientId: string
  tan: string
  pan: string
  deductorType: string
  deductorName: string
  branchDivision: string
  gstin?: string | null
  flatBlock: string
  premisesName?: string | null
  streetRoad?: string | null
  areaLocality?: string | null
  cityDistrict?: string | null
  stateCode: string
  pincode: string
  countryName: string
  email: string
  stdCode?: string | null
  phone: string
  mobile: string
  countryCallingCode: string
  respName: string
  respDesignation: string
  respPan: string
  respFlatBlock: string
  respPremisesName?: string | null
  respStreetRoad?: string | null
  respAreaLocality?: string | null
  respCityDistrict?: string | null
  respStateCode: string
  respPincode: string
  respCountryName: string
  respEmail: string
  respMobile: string
  respCountryCallingCode: string
  filedPreviousRegular: boolean
  previousTokenNo?: string | null
}

export type SaveTdsDeductorProfileRequest = {
  tan: string
  pan: string
  deductorType: string
  deductorName: string
  branchDivision?: string | null
  gstin?: string | null
  flatBlock: string
  premisesName?: string | null
  streetRoad?: string | null
  areaLocality?: string | null
  cityDistrict?: string | null
  stateCode: string
  pincode: string
  countryName?: string | null
  email: string
  stdCode?: string | null
  phone?: string | null
  mobile?: string | null
  countryCallingCode?: string | null
  respName: string
  respDesignation: string
  respPan: string
  respFlatBlock: string
  respPremisesName?: string | null
  respStreetRoad?: string | null
  respAreaLocality?: string | null
  respCityDistrict?: string | null
  respStateCode: string
  respPincode: string
  respCountryName?: string | null
  respEmail: string
  respMobile: string
  respCountryCallingCode?: string | null
  filedPreviousRegular?: boolean
  previousTokenNo?: string | null
}

export type ExportTdsReturnRequest = {
  clientId: string
  formType: string
  financialYear: string
  quarter: string
  fileCreationDate?: string | null
  fileSequenceNo?: number
}

export type FvuValidationIssue = {
  severity: 'error' | 'warning'
  recordType: string
  lineNumber?: number | null
  code?: string | null
  message: string
}

export type TdsReturnExportResult = {
  fileName: string
  formType: string
  officialFormNumber: string
  actLabel: string
  financialYear: string
  assessmentYear: string
  quarter: string
  validForFvu: boolean
  lineCount: number
  challanCount: number
  deducteeCount: number
  totalPaid: number
  totalDeducted: number
  totalDeposited: number
  content: string
  issues: FvuValidationIssue[]
}

export type ParsedFvuErrEntry = {
  lineNumber?: number | null
  recordType: string
  challanNo?: number | null
  deducteeNo?: number | null
  errorCode: string
  description: string
}

export type ImportForm16Request = {
  clientId: string
  content: string
  formType?: string | null
  financialYear?: string | null
  quarter?: string | null
  commit?: boolean
}

export type ImportedTdsChallanRow = {
  bsrCode: string
  challanSerialNumber: string
  challanDate: string
  minorHead: string
  taxDeposited: number
  interest: number
  lateFee: number
  totalAmount: number
  isBookEntry: boolean
  alreadyExists: boolean
}

export type ImportedTdsDeductionRow = {
  formType: string
  quarter: string
  financialYear: string
  deducteePan: string
  deducteeName: string
  section: string
  paymentDate: string
  deductionDate: string
  amountPaid: number
  rate: number
  tdsAmount: number
  certificateNo?: string | null
  challanBsr?: string | null
  challanSerial?: string | null
  challanDate?: string | null
}

export type ImportForm16Result = {
  detectedFormat: string
  deductorTan?: string | null
  deductorName?: string | null
  financialYear?: string | null
  quarter?: string | null
  formType?: string | null
  challans: ImportedTdsChallanRow[]
  deductions: ImportedTdsDeductionRow[]
  warnings: string[]
  errors: string[]
  importedChallansCount: number
  importedDeductionsCount: number
  committed: boolean
}

export const tdsApi = {
  summary: () => api<TdsSummaryDto>('/api/tds/summary'),
  listLdcs: (clientId?: string, fy?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (fy) p.set('financialYear', fy)
    const qs = p.toString()
    return api<TdsLowerDeductionCertificateDto[]>(`/api/tds/ldc${qs ? `?${qs}` : ''}`)
  },
  createLdc: (req: CreateLdcRequest) => api<TdsLowerDeductionCertificateDto>('/api/tds/ldc', { method: 'POST', body: JSON.stringify(req) }),

  listChallans: (clientId?: string, fy?: string, q?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (fy) p.set('financialYear', fy)
    if (q) p.set('quarter', q)
    const qs = p.toString()
    return api<TdsChallanDto[]>(`/api/tds/challans${qs ? `?${qs}` : ''}`)
  },
  createChallan: (req: CreateTdsChallanRequest) => api<TdsChallanDto>('/api/tds/challans', { method: 'POST', body: JSON.stringify(req) }),

  listDeductions: (clientId?: string, fy?: string, q?: string, formType?: string, status?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (fy) p.set('financialYear', fy)
    if (q) p.set('quarter', q)
    if (formType) p.set('formType', formType)
    if (status) p.set('bookingStatus', status)
    const qs = p.toString()
    return api<TdsDeductionDto[]>(`/api/tds/deductions${qs ? `?${qs}` : ''}`)
  },
  recordDeduction: (req: RecordTdsDeductionRequest) => api<TdsDeductionDto>('/api/tds/deductions', { method: 'POST', body: JSON.stringify(req) }),

  mapToChallan: (req: MapDeductionsToChallanRequest) => api<TdsChallanDto>('/api/tds/challans/map', { method: 'POST', body: JSON.stringify(req) }),

  calculateInterest: (req: CalculateTdsInterestRequest) => api<TdsInterestResultDto>('/api/tds/interest/calculate', { method: 'POST', body: JSON.stringify(req) }),

  getProfile: (clientId: string) => api<TdsDeductorProfileDto>(`/api/tds/profiles/${clientId}`),
  saveProfile: (clientId: string, req: SaveTdsDeductorProfileRequest) => api<TdsDeductorProfileDto>(`/api/tds/profiles/${clientId}`, { method: 'PUT', body: JSON.stringify(req) }),
  exportReturn: (req: ExportTdsReturnRequest) => api<TdsReturnExportResult>('/api/tds/returns/export', { method: 'POST', body: JSON.stringify(req) }),
  parseErr: (errContent: string) => api<ParsedFvuErrEntry[]>('/api/tds/returns/parse-err', { method: 'POST', body: JSON.stringify({ errContent }) }),
  importForm16: (req: ImportForm16Request) => api<ImportForm16Result>('/api/tds/import/form16', { method: 'POST', body: JSON.stringify(req) }),
}


// ---------------------------------------------------------------------------
// Sprint 26: Advance Tax Planner & Section 234A/B/C Interest Engine
// ---------------------------------------------------------------------------
export type AdvanceTaxRegime = 'NewRegime' | 'OldRegime'
export type AdvanceTaxPlanStatus = 'Draft' | 'Active' | 'Completed'

export type AdvanceTaxPlanDto = {
  id: string
  clientId: string
  clientName: string
  clientCode: string
  financialYear: string
  assessmentYear: string
  regime: AdvanceTaxRegime
  isPresumptive: boolean
  isSeniorCitizen: boolean
  estimatedGrossIncome: number
  estimatedDeductions: number
  estimatedTaxableIncome: number
  estimatedTaxBeforeCredits: number
  estimatedTdsTcs: number
  otherReliefs: number
  assessedTax: number
  status: AdvanceTaxPlanStatus
  notes?: string | null
  totalAdvanceTaxPaid: number
  totalInterest234c: number
  createdAt: string
}

export type AdvanceTaxInstallmentDto = {
  id: string
  planId: string
  installmentNumber: number
  dueDate: string
  targetPercentage: number
  cumulativeTargetAmount: number
  amountPaid: number
  shortfallAmount: number
  interest234c: number
  challanBsrCode?: string | null
  challanNumber?: string | null
  challanDate?: string | null
  isPaid: boolean
  createdAt: string
}

export type TaxInterestComputationDto = {
  id: string
  planId: string
  assessmentYear: string
  assessedTax: number
  advanceTaxPaid: number
  tdsTcsCredit: number
  selfAssessmentTaxPaid: number
  returnDueDate: string
  actualReturnFilingDate: string
  monthsDelayed234a: number
  interest234a: number
  is234bApplicable: boolean
  monthsDelayed234b: number
  interest234b: number
  interest234cTotal: number
  totalStatutoryInterest: number
  netTaxPayable: number
  computedAt: string
}

export type AdvanceTaxSummaryDto = {
  totalPlans: number
  activePlans: number
  totalEstimatedIncome: number
  totalAssessedTax: number
  totalAdvanceTaxCollected: number
  totalShortfall: number
  totalInterest234c: number
  totalInterest234b: number
  totalInterest234a: number
}

export type SaveAdvanceTaxPlanRequest = {
  clientId: string
  financialYear: string
  assessmentYear: string
  regime: AdvanceTaxRegime
  isPresumptive: boolean
  isSeniorCitizen: boolean
  estimatedGrossIncome: number
  estimatedDeductions: number
  estimatedTaxBeforeCredits: number
  estimatedTdsTcs: number
  otherReliefs: number
  notes?: string | null
}

export type RecordInstallmentPaymentRequest = {
  amountPaid: number
  challanBsrCode?: string | null
  challanNumber?: string | null
  challanDate?: string | null
}

export type CalculateStatutoryInterestRequest = {
  returnDueDate: string
  actualReturnFilingDate: string
  selfAssessmentTaxPaid: number
}

export const advanceTaxApi = {
  getSummary: (clientId?: string, financialYear?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (financialYear) p.set('financialYear', financialYear)
    const qs = p.toString()
    return api<AdvanceTaxSummaryDto>(`/api/advance-tax/summary${qs ? `?${qs}` : ''}`)
  },
  getPlans: (clientId?: string, financialYear?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (financialYear) p.set('financialYear', financialYear)
    const qs = p.toString()
    return api<AdvanceTaxPlanDto[]>(`/api/advance-tax/plans${qs ? `?${qs}` : ''}`)
  },
  getPlanById: (id: string) => api<AdvanceTaxPlanDto>(`/api/advance-tax/plans/${id}`),
  createPlan: (req: SaveAdvanceTaxPlanRequest) =>
    api<AdvanceTaxPlanDto>('/api/advance-tax/plans', { method: 'POST', body: JSON.stringify(req) }),
  updatePlan: (id: string, req: SaveAdvanceTaxPlanRequest) =>
    api<AdvanceTaxPlanDto>(`/api/advance-tax/plans/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  deletePlan: (id: string) => api(`/api/advance-tax/plans/${id}`, { method: 'DELETE' }),

  getInstallments: (planId: string) =>
    api<AdvanceTaxInstallmentDto[]>(`/api/advance-tax/plans/${planId}/installments`),
  recordPayment: (installmentId: string, req: RecordInstallmentPaymentRequest) =>
    api<AdvanceTaxInstallmentDto>(`/api/advance-tax/installments/${installmentId}/pay`, { method: 'POST', body: JSON.stringify(req) }),

  calculateInterest: (planId: string, req: CalculateStatutoryInterestRequest) =>
    api<TaxInterestComputationDto>(`/api/advance-tax/plans/${planId}/calculate-interest`, { method: 'POST', body: JSON.stringify(req) }),
  getInterestComputations: (planId: string) =>
    api<TaxInterestComputationDto[]>(`/api/advance-tax/plans/${planId}/interest-computations`),
  importAis: (planId: string, aisJson: string) =>
    api<AdvanceTaxPlanDto>(`/api/advance-tax/plans/${planId}/import-ais`, { method: 'POST', body: JSON.stringify({ aisJson }) }),
}

// -------------------------------------------------------------
// Sprint 29: Presumptive Taxation & Minimal Financials (44AD/44ADA/44AE)
// -------------------------------------------------------------

export type Presumptive44AeVehicleDto = {
  id: string
  computationId: string
  registrationNumber: string
  vehicleType: string
  grossVehicleWeightTons: number
  monthsOwned: number
  ratePerMonth: number
  deemedMonthlyProfit: number
  deemedAnnualProfit: number
  declaredProfit: number
  createdAt: string
}

export type PresumptiveTaxComputationDto = {
  id: string
  clientId: string
  clientName?: string | null
  clientPan?: string | null
  financialYear: string
  assessmentYear: string
  section: string
  entityType: string
  businessNatureCode: string
  tradeName: string
  grossTurnover: number
  digitalTurnover: number
  cashTurnover: number
  digitalPercentage: number
  isDigitalThresholdEligible: boolean
  turnoverLimit: number
  isTurnoverWithinLimit: boolean
  deemedProfitDigitalRate: number
  deemedProfitCashRate: number
  minimumDeemedProfit: number
  declaredProfit: number
  optedOutPriorYear: boolean
  optOutAssessmentYear?: string | null
  isLockoutActive: boolean
  lockoutExpiryAy?: string | null
  isAuditMandatory: boolean
  auditTriggerReason?: string | null
  sundryDebtors: number
  sundryCreditors: number
  stockInTrade: number
  cashBalance: number
  bankBalance: number
  fixedAssets: number
  otherAssets: number
  partnerOrProprietorCapital: number
  loansAndBorrowings: number
  status: string
  notes?: string | null
  createdByUserId?: string | null
  createdByName?: string | null
  approvedByUserId?: string | null
  approvedByName?: string | null
  approvedAt?: string | null
  createdAt: string
  updatedAt?: string | null
  vehicles: Presumptive44AeVehicleDto[]
}

export type SavePresumptiveComputationRequest = {
  clientId: string
  financialYear: string
  section: string
  entityType?: string | null
  businessNatureCode?: string | null
  tradeName?: string | null
  grossTurnover: number
  digitalTurnover: number
  cashTurnover: number
  declaredProfit: number
  optedOutPriorYear: boolean
  optOutAssessmentYear?: string | null
  sundryDebtors: number
  sundryCreditors: number
  stockInTrade: number
  cashBalance: number
  bankBalance: number
  fixedAssets: number
  otherAssets: number
  partnerOrProprietorCapital: number
  loansAndBorrowings: number
  notes?: string | null
}

export type SaveVehicleRequest = {
  registrationNumber: string
  vehicleType: string
  grossVehicleWeightTons: number
  monthsOwned: number
  declaredProfit: number
}

export type MinimalFinancialsStatementDto = {
  computationId: string
  clientName: string
  clientPan?: string | null
  financialYear: string
  assessmentYear: string
  section: string
  tradeName: string
  grossTurnover: number
  declaredProfit: number
  totalAssets: number
  totalLiabilitiesAndCapital: number
  difference: number
  isBalanced: boolean
  validationAlerts: string[]
  sundryDebtors: number
  sundryCreditors: number
  stockInTrade: number
  cashBalance: number
  bankBalance: number
  fixedAssets: number
  otherAssets: number
  partnerOrProprietorCapital: number
  loansAndBorrowings: number
}

export type PresumptiveSummaryDto = {
  totalComputations: number
  sec44AdCount: number
  sec44AdaCount: number
  sec44AeCount: number
  auditMandatoryCount: number
  lockoutActiveCount: number
  totalPresumptiveTurnover: number
  totalDeclaredProfit: number
}

export const presumptiveApi = {
  getComputations: (clientId?: string, fy?: string, section?: string, status?: string) => {
    const p = new URLSearchParams()
    if (clientId) p.set('clientId', clientId)
    if (fy) p.set('fy', fy)
    if (section) p.set('section', section)
    if (status) p.set('status', status)
    const qs = p.toString()
    return api<PresumptiveTaxComputationDto[]>(`/api/presumptive/computations${qs ? `?${qs}` : ''}`)
  },
  getComputationById: (id: string) => api<PresumptiveTaxComputationDto>(`/api/presumptive/computations/${id}`),
  createComputation: (req: SavePresumptiveComputationRequest) =>
    api<PresumptiveTaxComputationDto>('/api/presumptive/computations', { method: 'POST', body: JSON.stringify(req) }),
  updateComputation: (id: string, req: SavePresumptiveComputationRequest) =>
    api<PresumptiveTaxComputationDto>(`/api/presumptive/computations/${id}`, { method: 'PUT', body: JSON.stringify(req) }),
  recalculate: (id: string) =>
    api<PresumptiveTaxComputationDto>(`/api/presumptive/computations/${id}/recalculate`, { method: 'POST' }),
  addVehicle: (id: string, req: SaveVehicleRequest) =>
    api<PresumptiveTaxComputationDto>(`/api/presumptive/computations/${id}/vehicles`, { method: 'POST', body: JSON.stringify(req) }),
  removeVehicle: (id: string, vehicleId: string) =>
    api<PresumptiveTaxComputationDto>(`/api/presumptive/computations/${id}/vehicles/${vehicleId}`, { method: 'DELETE' }),
  approve: (id: string) =>
    api<PresumptiveTaxComputationDto>(`/api/presumptive/computations/${id}/approve`, { method: 'POST' }),
  getStatement: (id: string) =>
    api<MinimalFinancialsStatementDto>(`/api/presumptive/computations/${id}/statement`),
  exportItr4: (id: string, req: ExportItrJsonRequest = {}) =>
    api<IncomeTaxJsonExportResult>(`/api/presumptive/computations/${id}/export-itr4`, { method: 'POST', body: JSON.stringify(req) }),
  getSummary: () =>
    api<PresumptiveSummaryDto>('/api/presumptive/summary')
}


// ---------------------------------------------------------------- UAE Corporate Tax & EmaraTax Desk
export type UaeTaxpayerCategory = 'ResidentJuridicalPerson' | 'QualifyingFreeZonePerson' | 'NonQualifyingFreeZonePerson' | 'NonResidentPermanentEstablishment' | 'ResidentNaturalPerson'
export type FreeZoneRegime = 'Mainland' | 'CommercialDesignatedFreeZone' | 'FinancialFreeZone'
export type SmallBusinessReliefStatus = 'NotEligible' | 'EligibleNotElected' | 'Elected'
export type ReturnFilingStatus = 'Draft' | 'UnderReview' | 'PartnerApproved' | 'SubmittedToEmaraTax' | 'Acknowledged'

export type UaeTaxProfileDto = {
  id: string
  clientId: string
  clientName: string
  clientCode: string
  corporateTaxTrn: string
  emirate: string
  freeZoneName: string
  category: UaeTaxpayerCategory
  freeZoneRegime: FreeZoneRegime
  financialYearStartMonth: number
  isMneGroupConstituent: boolean
  accountingStandard: string
  auditedFinancialsAvailable: boolean
  createdAt: string
}

export type CreateOrUpdateTaxProfileRequest = {
  clientId: string
  corporateTaxTrn: string
  emirate: string
  freeZoneName: string
  category: UaeTaxpayerCategory
  freeZoneRegime: FreeZoneRegime
  financialYearStartMonth: number
  isMneGroupConstituent: boolean
  accountingStandard: string
  auditedFinancialsAvailable: boolean
}

export type CalculateUaeTaxRequest = {
  category: UaeTaxpayerCategory
  grossRevenue: number
  costOfSales: number
  operatingExpenses: number
  netAccountingProfitLoss: number
  smallBusinessReliefElection: SmallBusinessReliefStatus
  priorYear1Revenue: number
  priorYear2Revenue: number
  isMneConstituent: boolean
  qualifyingRevenue: number
  nonQualifyingRevenue: number
  exemptIncome: number
  unrealizedGainsLossesAdjustment: number
  entertainmentExpenditureTotal: number
  finesAndPenaltiesDisallowed: number
  recoverableVatDisallowed: number
  donationsToUnapprovedEntitiesDisallowed: number
  netInterestExpense: number
  adjustedEbitda: number
  broughtForwardTaxLosses: number
  foreignTaxCreditReliefAed: number
  exchangeRateToInr: number
}

export type UaeComputationResult = {
  sbrEligible: boolean
  qfzpDeMinimisPassed: boolean
  deMinimisThresholdAed: number
  disallowedInterestAed: number
  disallowedEntertainmentAed: number
  totalAdditionsAed: number
  totalDeductionsAed: number
  adjustedTaxableIncomeAed: number
  taxLossesUtilizedAed: number
  remainingTaxLossesAed: number
  finalTaxableIncomeAed: number
  incomeSubjectToZeroPctAed: number
  incomeSubjectToNinePctAed: number
  grossTaxPayableAed: number
  netTaxPayableAed: number
  netTaxPayableInr: number
}

export type SaveUaeCorporateTaxReturnRequest = {
  taxProfileId: string
  returnYear: number
  taxPeriodStart: string
  taxPeriodEnd: string
  grossRevenue: number
  costOfSales: number
  operatingExpenses: number
  netAccountingProfitLoss: number
  smallBusinessReliefElection: SmallBusinessReliefStatus
  priorYear1Revenue: number
  priorYear2Revenue: number
  qualifyingRevenue: number
  nonQualifyingRevenue: number
  exemptIncome: number
  unrealizedGainsLossesAdjustment: number
  entertainmentExpenditureTotal: number
  finesAndPenaltiesDisallowed: number
  recoverableVatDisallowed: number
  donationsToUnapprovedEntitiesDisallowed: number
  netInterestExpense: number
  adjustedEbitda: number
  broughtForwardTaxLosses: number
  foreignTaxCreditReliefAed: number
  exchangeRateToInr: number
}

export type UaeCorporateTaxReturnDto = {
  id: string
  taxProfileId: string
  clientId: string
  clientName: string
  corporateTaxTrn: string
  returnReference: string
  returnYear: number
  taxPeriodStart: string
  taxPeriodEnd: string
  dueDate: string
  status: ReturnFilingStatus
  functionalCurrency: string
  exchangeRateToInr: number

  grossRevenue: number
  costOfSales: number
  grossProfit: number
  operatingExpenses: number
  netAccountingProfitLoss: number

  smallBusinessReliefElection: SmallBusinessReliefStatus
  sbrEligible: boolean
  priorYear1Revenue: number
  priorYear2Revenue: number

  isQfzp: boolean
  qualifyingRevenue: number
  nonQualifyingRevenue: number
  deMinimisThreshold: number
  deMinimisSatisfied: boolean
  qualifyingIncome: number
  taxableNonQualifyingIncome: number

  exemptIncome: number
  unrealizedGainsLossesAdjustment: number
  entertainmentExpenditureTotal: number
  entertainmentExpenditureDisallowed: number
  finesAndPenaltiesDisallowed: number
  recoverableVatDisallowed: number
  donationsToUnapprovedEntitiesDisallowed: number

  netInterestExpense: number
  adjustedEbitda: number
  interestCapThreshold: number
  disallowedInterestExpense: number

  broughtForwardTaxLosses: number
  taxLossesUtilized: number
  carriedForwardTaxLosses: number

  adjustedTaxableIncome: number
  taxableIncomeSubjectToZeroPct: number
  taxableIncomeSubjectToNinePct: number
  corporateTaxPayableAed: number
  foreignTaxCreditReliefAed: number
  netTaxPayableAed: number
  netTaxPayableInr: number

  ftaSubmissionReference?: string | null
  preparedByName?: string | null
  approvedByName?: string | null
  approvedAt?: string | null
  partnerNotes?: string | null
  createdAt: string
}

export type ApproveUaeReturnRequest = {
  partnerNotes?: string
}

export type EmaraTaxSubmissionExportDto = {
  returnReference: string
  corporateTaxTrn: string
  legalEntityName: string
  formVersion: string
  submissionXml: string
  submissionJson: string
  totalTaxPayableAed: number
  totalTaxPayableInr: number
}

export const uaeTaxApi = {
  getProfiles: (clientId?: string) =>
    api<UaeTaxProfileDto[]>(`/api/uae-tax/profiles${clientId ? `?clientId=${clientId}` : ''}`),
  getProfile: (id: string) =>
    api<UaeTaxProfileDto>(`/api/uae-tax/profiles/${id}`),
  saveProfile: (req: CreateOrUpdateTaxProfileRequest) =>
    api<UaeTaxProfileDto>('/api/uae-tax/profiles', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  calculateTax: (req: CalculateUaeTaxRequest) =>
    api<UaeComputationResult>('/api/uae-tax/calculate', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  saveReturn: (req: SaveUaeCorporateTaxReturnRequest) =>
    api<UaeCorporateTaxReturnDto>('/api/uae-tax/returns', {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  getReturn: (id: string) =>
    api<UaeCorporateTaxReturnDto>(`/api/uae-tax/returns/${id}`),
  getProfileReturns: (profileId: string) =>
    api<UaeCorporateTaxReturnDto[]>(`/api/uae-tax/profiles/${profileId}/returns`),
  approveReturn: (id: string, req: ApproveUaeReturnRequest) =>
    api<UaeCorporateTaxReturnDto>(`/api/uae-tax/returns/${id}/approve`, {
      method: 'POST',
      body: JSON.stringify(req)
    }),
  recordFiling: (id: string, ftaReference: string) =>
    api<UaeCorporateTaxReturnDto>(`/api/uae-tax/returns/${id}/filing-reference`, {
      method: 'POST',
      body: JSON.stringify({ ftaReference })
    }),
  exportEmaraTax: (id: string) =>
    api<EmaraTaxSubmissionExportDto>(`/api/uae-tax/returns/${id}/export-emaratax`)
}
