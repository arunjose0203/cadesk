/* India's financial year runs 1 April to 31 March. Every year list and default year in the app comes from here,
   worked out from today's date, so a new year appears by itself each April. */

const short = (n: number) => String(n % 100).padStart(2, '0')
const named = (start: number) => `${start}-${short(start + 1)}`
const startOf = (fy: string) => Number(fy.slice(0, 4))

export function currentFinancialYear(today = new Date()): { fy: string; ay: string } {
  const y = today.getMonth() >= 3 ? today.getFullYear() : today.getFullYear() - 1
  return { fy: named(y), ay: named(y + 1) }
}

/** For yearly work done after the year closes: audits, annual returns, final accounts. */
export function lastFinishedFinancialYear(today = new Date()): string {
  return previousFinancialYear(currentFinancialYear(today).fy)
}

/** The current year and the ones before it, newest first. */
export function financialYears(count = 6, today = new Date()): string[] {
  const y = startOf(currentFinancialYear(today).fy)
  return Array.from({ length: count }, (_, i) => named(y - i))
}

/** "2026-27" → "2027-28" */
export const assessmentYearOf = (fy: string) => named(startOf(fy) + 1)
/** "2026-27" → "2025-26" */
export const previousFinancialYear = (fy: string) => named(startOf(fy) - 1)
/** "2026-27" → "2026-04-01" */
export const fyStart = (fy: string) => `${startOf(fy)}-04-01`
/** "2026-27" → "2027-03-31" */
export const fyEnd = (fy: string) => `${startOf(fy) + 1}-03-31`
