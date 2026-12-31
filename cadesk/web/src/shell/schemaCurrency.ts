export type BuiltInSchemaKey =
  | 'ITR-1'
  | 'ITR-2'
  | 'ITR-3'
  | 'ITR-4'
  | 'ITR-5'
  | 'ITR-6'
  | 'ITR-7'
  | 'FORM-3CD'
  | 'TDS-FVU'
  | 'GSTR-1'
  | 'GSTR-9'

export type SchemaMeta = {
  formName: string
  authority: string
  builtInVersion: string
  verifiedThroughStartYear: number
  verifiedThroughLabel: string
  isAssessmentYear: boolean
}

export const SCHEMA_META: Record<BuiltInSchemaKey, SchemaMeta> = {
  'ITR-1': { formName: 'ITR-1 (Sahaj)', authority: 'CBDT', builtInVersion: 'AY 2026-27 V1.1', verifiedThroughStartYear: 2026, verifiedThroughLabel: 'AY 2026-27', isAssessmentYear: true },
  'ITR-2': { formName: 'ITR-2 (Cap Gains / VDA)', authority: 'CBDT', builtInVersion: 'AY 2026-27 V1.2', verifiedThroughStartYear: 2026, verifiedThroughLabel: 'AY 2026-27', isAssessmentYear: true },
  'ITR-3': { formName: 'ITR-3 (Business / 44AB)', authority: 'CBDT', builtInVersion: 'AY 2026-27 V1.1', verifiedThroughStartYear: 2026, verifiedThroughLabel: 'AY 2026-27', isAssessmentYear: true },
  'ITR-4': { formName: 'ITR-4 (Sugam Presumptive)', authority: 'CBDT', builtInVersion: 'AY 2026-27 V1.1', verifiedThroughStartYear: 2026, verifiedThroughLabel: 'AY 2026-27', isAssessmentYear: true },
  'ITR-5': { formName: 'ITR-5 (Firm / LLP)', authority: 'CBDT', builtInVersion: 'AY 2026-27 V1.1', verifiedThroughStartYear: 2026, verifiedThroughLabel: 'AY 2026-27', isAssessmentYear: true },
  'ITR-6': { formName: 'ITR-6 (Company)', authority: 'CBDT', builtInVersion: 'AY 2026-27 V1.0', verifiedThroughStartYear: 2026, verifiedThroughLabel: 'AY 2026-27', isAssessmentYear: true },
  'ITR-7': { formName: 'ITR-7 (Trust / Institution)', authority: 'CBDT', builtInVersion: 'AY 2026-27 V0.1', verifiedThroughStartYear: 2026, verifiedThroughLabel: 'AY 2026-27', isAssessmentYear: true },
  'FORM-3CD': { formName: 'Form 3CA/3CB/3CD', authority: 'CBDT', builtInVersion: 'Schema V2.5_0', verifiedThroughStartYear: 2026, verifiedThroughLabel: 'AY 2026-27', isAssessmentYear: true },
  'TDS-FVU': { formName: 'TDS Statements (24Q/26Q/27Q -> 138/140/144)', authority: 'Protean FVU', builtInVersion: 'FVU 9.5 / 1.2 (2026)', verifiedThroughStartYear: 2026, verifiedThroughLabel: 'FY 2026-27', isAssessmentYear: false },
  'GSTR-1': { formName: 'GSTR-1 Offline JSON', authority: 'GSTN Offline Tool', builtInVersion: 'v3.1+ (Post-July 2025 3B lock)', verifiedThroughStartYear: 2026, verifiedThroughLabel: 'FY 2026-27', isAssessmentYear: false },
  'GSTR-9': { formName: 'GSTR-9 / 9C Annual Tables', authority: 'GSTN', builtInVersion: 'FY 2024-25 / 2025-26 Rules', verifiedThroughStartYear: 2025, verifiedThroughLabel: 'FY 2025-26', isAssessmentYear: false },
}

export function parsePeriodStartYear(period?: string | null): number | null {
  if (!period) return null
  const m = period.match(/\d{4}/)
  if (!m) return null
  const year = Number.parseInt(m[0], 10)
  return Number.isNaN(year) ? null : year
}

export function evaluateSchemaCurrency(schemaKey: BuiltInSchemaKey, targetPeriod?: string | null, now = new Date()): {
  meta: SchemaMeta
  isStale: boolean
  warning: string | null
} {
  const meta = SCHEMA_META[schemaKey]
  const ist = new Date(now.getTime() + 5.5 * 3600_000)
  const fyStart = ist.getUTCMonth() >= 3 ? ist.getUTCFullYear() : ist.getUTCFullYear() - 1
  // Income-tax returns / Form 3CD filed during ongoing FY Y-(Y+1) target AY Y-(Y+1).
  // Annual GSTR-9 filed during ongoing FY Y-(Y+1) targets prior completed FY (Y-1)-Y.
  const activeFilingYear = schemaKey === 'GSTR-9' ? fyStart - 1 : fyStart
  const targetYear = parsePeriodStartYear(targetPeriod) ?? activeFilingYear
  const isStale = targetYear > meta.verifiedThroughStartYear

  if (!isStale) return { meta, isStale: false, warning: null }

  const prefix = meta.isAssessmentYear ? 'AY' : 'FY'
  const rawLabel = targetPeriod?.trim()
  const defaultLabel = `${prefix} ${activeFilingYear}-${String((activeFilingYear + 1) % 100).padStart(2, '0')}`
  const activeLabel = rawLabel
    ? /^(AY|FY)\b/i.test(rawLabel) ? rawLabel : `${prefix} ${rawLabel}`
    : defaultLabel

  return {
    meta,
    isStale: true,
    warning: `Built-in ${meta.formName} schema (${meta.builtInVersion}) is verified through ${meta.verifiedThroughLabel}, which predates ${activeLabel}. Validate exported files in the official ${meta.authority} utility before filing.`,
  }
}
