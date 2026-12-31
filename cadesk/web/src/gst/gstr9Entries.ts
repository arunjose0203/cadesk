/*
 * GSTR-9 figures that a sales register does not hold: Tables 4F, 4G, 4K, 4L, 5J, 5K, 6 to 16 and 18.
 * The firm types them from GSTR-3B, GSTR-2B and the books. One list (GSTR9_ENTRY_TABLES) drives the
 * form, the checks, the CSV working and the JSON, so they cannot drift apart.
 *
 * Keys are those of the GSTN GSTR-9 save format. Pure functions; tests in web/tests/gstr9.test.ts.
 */
import { UQC_CODES, type Issue } from './gstr1.ts'

export type Head = 'txval' | 'igst' | 'cgst' | 'sgst' | 'cess' | 'interest' | 'fee' | 'penalty' | 'other'
export type RowValue = Record<Head, number>
export type EntryValues = Record<string, Partial<RowValue>>
export type InwardHsnRow = { hsn: string; uqc: string; quantity: number; rate: number; txval: number; igst: number; cgst: number; sgst: number; cess: number }

export const HEAD_LABELS: Record<Head, string> = {
  txval: 'Taxable', igst: 'IGST', cgst: 'CGST', sgst: 'SGST', cess: 'Cess', interest: 'Interest', fee: 'Late fee', penalty: 'Penalty', other: 'Other',
}
const JSON_HEAD: Record<Head, string> = {
  txval: 'txval', igst: 'iamt', cgst: 'camt', sgst: 'samt', cess: 'csamt', interest: 'intr', fee: 'fee', penalty: 'pen', other: 'other',
}

export type EntryRow = {
  code: string
  label: string
  heads: Head[]
  /** Key inside the table; a list key takes an itc_typ (ip inputs, cg capital goods, is input services). */
  key?: string
  itcType?: 'ip' | 'cg' | 'is'
  /** For comparison only: the portal fills this in, so it is not sent. */
  notSent?: boolean
  /** Added to the form recently: sent only when it has a figure. */
  optional?: boolean
}
export type EntryTable = { table: string; json?: string; title: string; hint?: string; rows: EntryRow[] }

const TAX: Head[] = ['igst', 'cgst', 'sgst', 'cess']
const FULL: Head[] = ['txval', ...TAX]
const IMPORT: Head[] = ['igst', 'cess']
const TRAN: Head[] = ['cgst', 'sgst']
const DEMAND: Head[] = [...TAX, 'interest', 'fee', 'penalty']
const itc = (code: string, label: string, key: string, heads: Head[], types: ('ip' | 'cg' | 'is')[]): EntryRow[] =>
  types.map(t => ({ code: `${code}-${t}`, label: `${label}: ${{ ip: 'inputs', cg: 'capital goods', is: 'input services' }[t]}`, heads, key, itcType: t }))

export const GSTR9_ENTRY_TABLES: EntryTable[] = [
  {
    table: '4 and 5', title: 'Supplies not in the sales register',
    hint: 'Advances and reverse charge come from GSTR-3B 3.1(a) and 3.1(d). For amendments enter only the difference from the original.',
    rows: [
      { code: '4F', label: 'Advances: tax paid, invoice not issued', heads: FULL },
      { code: '4G', label: 'Inward supplies on reverse charge', heads: FULL },
      { code: '4G1', label: 'Section 9(5) supplies, reported by the e-commerce operator', heads: FULL },
      { code: '4K', label: 'Taxable supplies increased by amendments (+)', heads: FULL },
      { code: '4L', label: 'Taxable supplies reduced by amendments (−)', heads: FULL },
      { code: '5C1', label: 'Section 9(5) supplies, reported by the supplier', heads: ['txval'] },
      { code: '5J', label: 'Untaxed supplies increased by amendments (+)', heads: ['txval'] },
      { code: '5K', label: 'Untaxed supplies reduced by amendments (−)', heads: ['txval'] },
    ],
  },
  {
    table: '6', json: 'table6', title: 'ITC availed during the year',
    hint: '6A is filled in by the portal from GSTR-3B Table 4A. Enter it here to check that your split adds up; it is not sent.',
    rows: [
      { code: '6A', label: 'ITC availed as per GSTR-3B (4A)', heads: TAX, notSent: true },
      { code: '6A1', label: 'ITC of the previous year availed this year (included in 6A)', heads: TAX, key: 'itc_otr', optional: true },
      ...itc('6B', 'Inward supplies (not import or reverse charge)', 'supp_non_rchrg', TAX, ['ip', 'cg', 'is']),
      ...itc('6C', 'Reverse charge, unregistered suppliers', 'supp_rchrg_unreg', TAX, ['ip', 'cg', 'is']),
      ...itc('6D', 'Reverse charge, registered suppliers', 'supp_rchrg_reg', TAX, ['ip', 'cg', 'is']),
      ...itc('6E', 'Import of goods', 'iog', IMPORT, ['ip', 'cg']),
      { code: '6F', label: 'Import of services', heads: IMPORT, key: 'ios' },
      { code: '6G', label: 'ITC from an input service distributor', heads: TAX, key: 'isd' },
      { code: '6H', label: 'ITC reclaimed after reversal', heads: TAX, key: 'itc_clmd' },
      { code: '6K', label: 'Transition credit, TRAN-I', heads: TRAN, key: 'tran1' },
      { code: '6L', label: 'Transition credit, TRAN-II', heads: TRAN, key: 'tran2' },
      { code: '6M', label: 'Any other ITC not listed above', heads: TAX, key: 'other' },
    ],
  },
  {
    table: '7', json: 'table7', title: 'ITC reversed and ineligible',
    rows: [
      { code: '7A', label: 'Rule 37 (supplier not paid in 180 days)', heads: TAX, key: 'rule37' },
      { code: '7A1', label: 'Rule 37A (supplier did not file GSTR-3B)', heads: TAX, key: 'rule37A', optional: true },
      { code: '7A2', label: 'Rule 38 (banks: 50% option)', heads: TAX, key: 'rule38', optional: true },
      { code: '7B', label: 'Rule 39 (input service distributor)', heads: TAX, key: 'rule39' },
      { code: '7C', label: 'Rule 42 (common inputs and services)', heads: TAX, key: 'rule42' },
      { code: '7D', label: 'Rule 43 (common capital goods)', heads: TAX, key: 'rule43' },
      { code: '7E', label: 'Section 17(5) blocked credit', heads: TAX, key: 'sec17' },
      { code: '7F', label: 'TRAN-I credit reversed', heads: TRAN, key: 'revsl_tran1' },
      { code: '7G', label: 'TRAN-II credit reversed', heads: TRAN, key: 'revsl_tran2' },
      { code: '7H', label: 'Other reversals', heads: TAX, key: 'other' },
    ],
  },
  {
    table: '8', json: 'table8', title: 'ITC compared with GSTR-2B',
    hint: '8A is filled in by the portal. Enter it to work out 8D; it is not sent.',
    rows: [
      { code: '8A', label: 'ITC as per GSTR-2B', heads: TAX, notSent: true },
      { code: '8C', label: 'ITC of this year availed next year', heads: TAX, key: 'itc_inwd_supp' },
      { code: '8E', label: 'ITC available but not availed', heads: TAX, key: 'itc_nt_availd' },
      { code: '8F', label: 'ITC available but ineligible', heads: TAX, key: 'itc_nt_eleg' },
      { code: '8G', label: 'IGST and cess paid on import of goods', heads: IMPORT, key: 'iog_taxpaid' },
      { code: '8H1', label: 'Import ITC of this year availed next year', heads: IMPORT, key: 'iog_nxt_yr', optional: true },
    ],
  },
  {
    table: '9', json: 'table9', title: 'Tax payable', hint: 'Tax paid in cash and through ITC is filled in by the portal from GSTR-3B.',
    rows: [{ code: '9', label: 'Payable for the year', heads: [...DEMAND, 'other'] }],
  },
  {
    table: '10 to 13', json: 'table10', title: 'This year\'s transactions declared in next year\'s returns',
    rows: [
      { code: '10', label: 'Supplies and tax added by amendments (+)', heads: FULL, key: 'dbn_amd' },
      { code: '11', label: 'Supplies and tax reduced by amendments (−)', heads: FULL, key: 'cdn_amd' },
      { code: '12', label: 'ITC of this year reversed next year', heads: TAX, key: 'itc_rvsl' },
      { code: '13', label: 'ITC of this year availed next year', heads: TAX, key: 'itc_availd' },
    ],
  },
  {
    table: '14', json: 'table14', title: 'Differential tax on Tables 10 and 11',
    rows: [
      { code: '14-payable', label: 'Payable', heads: [...TAX, 'interest'], key: 'txpyble' },
      { code: '14-paid', label: 'Paid', heads: [...TAX, 'interest'], key: 'txpaid' },
    ],
  },
  {
    table: '15', json: 'table15', title: 'Demands and refunds',
    rows: [
      { code: '15A', label: 'Refund claimed', heads: TAX, key: 'rfd_clmd' },
      { code: '15B', label: 'Refund sanctioned', heads: TAX, key: 'rfd_sanc' },
      { code: '15C', label: 'Refund rejected', heads: TAX, key: 'rfd_rejt' },
      { code: '15D', label: 'Refund pending', heads: TAX, key: 'rfd_pend' },
      { code: '15E', label: 'Demand of taxes', heads: DEMAND, key: 'tax_dmnd' },
      { code: '15F', label: 'Taxes paid against 15E', heads: DEMAND, key: 'tax_paid' },
      { code: '15G', label: 'Demand pending out of 15E', heads: DEMAND, key: 'dmnd_pend' },
    ],
  },
  {
    table: '16', json: 'table16', title: 'Composition, deemed supply and goods on approval',
    rows: [
      { code: '16A', label: 'Supplies from composition taxpayers', heads: ['txval'], key: 'comp_supp' },
      { code: '16B', label: 'Deemed supply under section 143 (job work)', heads: FULL, key: 'deemed_supp' },
      { code: '16C', label: 'Goods sent on approval, not returned', heads: FULL, key: 'not_returned' },
    ],
  },
]

const r2 = (n: number) => Math.round((n + Number.EPSILON) * 100) / 100
const HEADS = Object.keys(HEAD_LABELS) as Head[]

export function valueOf(rows: EntryValues, code: string): RowValue {
  const v = rows[code] ?? {}
  return Object.fromEntries(HEADS.map(h => [h, r2(Number(v[h]) || 0)])) as RowValue
}
const add = (rows: EntryValues, parts: [string, number][]): RowValue =>
  Object.fromEntries(HEADS.map(h => [h, r2(parts.reduce((n, [code, sign]) => n + sign * valueOf(rows, code)[h], 0))])) as RowValue
const plus = (...codes: string[]): [string, number][] => codes.map(c => [c, 1])
const hasFigure = (v: Partial<RowValue>) => HEADS.some(h => (Number(v[h]) || 0) !== 0)
const tableHasFigure = (t: EntryTable, rows: EntryValues) => t.rows.some(r => !r.notSent && hasFigure(rows[r.code] ?? {}))

const SIX_B = ['6B-ip', '6B-cg', '6B-is']
const SIX_E = ['6E-ip', '6E-cg']
const SIX_BH = [...SIX_B, '6C-ip', '6C-cg', '6C-is', '6D-ip', '6D-cg', '6D-is', ...SIX_E, '6F', '6G', '6H']
const SEVEN = ['7A', '7A1', '7A2', '7B', '7C', '7D', '7E', '7F', '7G', '7H']
const minus = (codes: string[]): [string, number][] => codes.map(c => [c, -1])

/** The rows the return adds up. Empty until something is entered in Tables 6, 7 or 8. */
export function gstr9Totals(rows: EntryValues): ({ code: string; label: string } & Pick<RowValue, 'txval' | 'igst' | 'cgst' | 'sgst' | 'cess'>)[] {
  if (!GSTR9_ENTRY_TABLES.some(t => ['6', '7', '8'].includes(t.table) && t.rows.some(r => hasFigure(rows[r.code] ?? {})))) return []
  const out = (code: string, label: string, parts: [string, number][]) => {
    const v = add(rows, parts)
    return { code, label, txval: 0, igst: v.igst, cgst: v.cgst, sgst: v.sgst, cess: v.cess }
  }
  const o6 = plus(...SIX_BH, '6K', '6L', '6M')
  return [
    out('6I', 'ITC split, B to H', plus(...SIX_BH)),
    out('6J', 'Difference from GSTR-3B (6I − (6A − 6A1))', [...plus(...SIX_BH, '6A1'), ...minus(['6A'])]),
    out('6O', 'Total ITC availed', o6),
    out('7I', 'Total ITC reversed', plus(...SEVEN)),
    out('7J', 'Net ITC available for use (6O − 7I)', [...o6, ...minus(SEVEN)]),
    out('8D', 'ITC in 2B not accounted for (8A − 6B − 8C)', [...plus('8A'), ...minus([...SIX_B, '8C'])]),
    out('8I', 'Import tax without ITC (8G − 6E − 8H1)', [...plus('8G'), ...minus([...SIX_E, '8H1'])]),
    out('8K', 'ITC that lapses (8E + 8F + 8I)', [...plus('8E', '8F', '8G'), ...minus([...SIX_E, '8H1'])]),
  ]
}

export function checkEntries(rows: EntryValues, inwardHsn: InwardHsnRow[]): Issue[] {
  const issues: Issue[] = []
  for (const t of GSTR9_ENTRY_TABLES) {
    for (const r of t.rows) {
      const bad = r.heads.filter(h => (Number(rows[r.code]?.[h]) || 0) < 0)
      if (bad.length) issues.push({ severity: 'error', doc: r.code, message: `${bad.map(h => HEAD_LABELS[h]).join(', ')} cannot be negative. The return does the subtraction itself.` })
    }
  }
  const taxOf = (v: { igst: number; cgst: number; sgst: number; cess: number }) => [v.igst, v.cgst, v.sgst, v.cess]
  const totals = new Map(gstr9Totals(rows).map(t => [t.code, t]))
  const j6 = totals.get('6J'), d8 = totals.get('8D')
  if (j6 && hasFigure(rows['6A'] ?? {}) && taxOf(j6).some(n => Math.abs(n) >= 1)) {
    issues.push({ severity: 'warning', doc: '6J', message: 'The ITC split in 6B to 6H does not add up to GSTR-3B. The portal warns about any difference in 6J.' })
  }
  if (d8 && hasFigure(rows['8A'] ?? {})) {
    if (taxOf(d8).some(n => n < -1)) issues.push({ severity: 'warning', doc: '8D', message: 'ITC availed is more than GSTR-2B shows. Expect a query; check invoices the supplier has not reported.' })
    const e = add(rows, plus('8E', '8F'))
    if (taxOf(d8).some((n, i) => n > 1 && Math.abs(n - taxOf(e)[i]) >= 1)) issues.push({ severity: 'warning', doc: '8E', message: '8E and 8F should together equal 8D: split the unclaimed 2B credit into not availed and ineligible.' })
  }
  const pay = valueOf(rows, '14-payable'), paid = valueOf(rows, '14-paid')
  if ((['igst', 'cgst', 'sgst', 'cess', 'interest'] as const).some(h => paid[h] > pay[h])) {
    issues.push({ severity: 'warning', doc: '14', message: 'Tax paid is more than the differential tax payable.' })
  }
  for (const [i, h] of inwardHsn.entries()) {
    if ([h.quantity, h.txval, h.igst, h.cgst, h.sgst, h.cess].some(n => n < 0)) issues.push({ severity: 'error', row: i + 1, doc: h.hsn, message: 'Table 18: amounts cannot be negative.' })
  }
  return issues
}

/** Tables 6 to 16. A table with no figures is left out so it cannot blank what the portal filled in. */
export function entryTablesJson(rows: EntryValues): Record<string, unknown> {
  const out: Record<string, unknown> = {}
  const amounts = (r: EntryRow) => {
    const v = valueOf(rows, r.code)
    return Object.fromEntries(r.heads.map(h => [JSON_HEAD[h], v[h]]))
  }
  for (const t of GSTR9_ENTRY_TABLES) {
    if (!t.json || !tableHasFigure(t, rows)) continue
    if (t.table === '9') {
      const v = valueOf(rows, '9')
      out[t.json] = Object.fromEntries(t.rows[0].heads.map(h => [JSON_HEAD[h], { txpyble: v[h] }]))
      continue
    }
    if (t.table === '14') {
      const pay = valueOf(rows, '14-payable'), paid = valueOf(rows, '14-paid')
      out[t.json] = Object.fromEntries(t.rows[0].heads.map(h => [JSON_HEAD[h], { txpyble: pay[h], txpaid: paid[h] }]))
      continue
    }
    const body: Record<string, unknown> = {}
    for (const r of t.rows) {
      if (r.notSent || !r.key) continue
      const used = hasFigure(rows[r.code] ?? {})
      if (r.itcType) {
        if (used) body[r.key] = [...((body[r.key] as unknown[]) ?? []), { itc_typ: r.itcType, ...amounts(r) }]
      } else if (r.code === '7H') {
        if (used) body.other = [{ desc: 'Other reversals', ...amounts(r) }]
      } else if (used || !r.optional) body[r.key] = amounts(r)
    }
    // Table 8G is declared with all four heads in the save format; only IGST and cess can be paid on import.
    if (t.table === '8') {
      const g = body.iog_taxpaid as Record<string, number>
      body.iog_taxpaid = { iamt: g.iamt, camt: 0, samt: 0, csamt: g.csamt }
    }
    out[t.json] = body
  }
  return out
}

export function entryCsvRows(rows: EntryValues): (string | number)[][] {
  return GSTR9_ENTRY_TABLES.flatMap(t => t.rows.flatMap(r => {
    const v = valueOf(rows, r.code)
    return r.heads.filter(h => v[h] !== 0).map(h => [r.code, r.label, HEAD_LABELS[h], v[h]])
  }))
}

export const INWARD_HSN_HEADERS = ['HSN/SAC', 'UQC', 'Quantity', 'Rate', 'Taxable Value', 'IGST', 'CGST', 'SGST', 'Cess']

/** Table 18 from a spreadsheet with INWARD_HSN_HEADERS as its first row. */
export function parseInwardHsn(table: string[][]): { rows: InwardHsnRow[]; issues: Issue[] } {
  const issues: Issue[] = []
  const norm = (s: string) => s.toLowerCase().replace(/[^a-z]/g, '')
  const headerAt = table.findIndex(r => r.some(c => ['hsnsac', 'hsn', 'hsncode', 'sac'].includes(norm(c ?? ''))))
  if (headerAt < 0) return { rows: [], issues: [{ severity: 'error', message: `The first row must have these headings: ${INWARD_HSN_HEADERS.join(', ')}.` }] }
  const head = table[headerAt].map(c => norm(c ?? ''))
  const col = (...names: string[]) => head.findIndex(h => names.includes(h))
  const at = {
    hsn: col('hsnsac', 'hsn', 'hsncode', 'sac'), uqc: col('uqc', 'unit'), quantity: col('quantity', 'qty'), rate: col('rate', 'gstrate', 'taxrate'),
    txval: col('taxablevalue', 'taxable'), igst: col('igst'), cgst: col('cgst'), sgst: col('sgst', 'sgstutgst'), cess: col('cess'),
  }
  const missing = (['rate', 'txval'] as const).filter(k => at[k] < 0)
  if (missing.length) return { rows: [], issues: [{ severity: 'error', message: `Missing column: ${missing.map(k => (k === 'rate' ? 'Rate' : 'Taxable Value')).join(', ')}.` }] }
  const merged = new Map<string, InwardHsnRow>()
  table.slice(headerAt + 1).forEach((r, i) => {
    const row = headerAt + i + 2
    const text = (n: number) => (n < 0 ? '' : (r[n] ?? '').trim())
    if (!r.some(c => (c ?? '').trim())) return
    const hsn = text(at.hsn).replace(/\s/g, '')
    if (/^total/i.test(hsn) || (!hsn && /^total/i.test(r.find(c => (c ?? '').trim()) ?? ''))) return
    if (!/^\d{2,8}$/.test(hsn)) { issues.push({ severity: 'error', row, doc: hsn, message: 'HSN/SAC must be 2 to 8 digits.' }); return }
    const number = (n: number, name: string) => {
      const raw = text(n).replace(/[,₹%\s]/g, '')
      if (!raw) return 0
      const v = Number(raw)
      if (!Number.isFinite(v)) { issues.push({ severity: 'error', row, doc: hsn, message: `${name} "${text(n)}" is not a number.` }); return 0 }
      return v
    }
    const service = hsn.startsWith('99')
    let uqc = text(at.uqc).toUpperCase().slice(0, 3)
    if (!service && (!UQC_CODES.has(uqc) || uqc === 'NA')) {
      if (uqc) issues.push({ severity: 'warning', row, doc: hsn, message: `Unit "${text(at.uqc)}" is not a GST unit code; OTH is used.` })
      uqc = 'OTH'
    }
    const v: InwardHsnRow = {
      hsn, uqc: service ? 'NA' : uqc, quantity: service ? 0 : number(at.quantity, 'Quantity'), rate: number(at.rate, 'Rate'), txval: number(at.txval, 'Taxable value'),
      igst: number(at.igst, 'IGST'), cgst: number(at.cgst, 'CGST'), sgst: number(at.sgst, 'SGST'), cess: number(at.cess, 'Cess'),
    }
    const key = `${v.hsn}|${v.uqc}|${v.rate}`
    const m = merged.get(key)
    if (!m) { merged.set(key, v); return }
    for (const k of ['quantity', 'txval', 'igst', 'cgst', 'sgst', 'cess'] as const) m[k] = r2(m[k] + v[k])
  })
  const rows = [...merged.values()].sort((a, b) => a.hsn.localeCompare(b.hsn) || a.rate - b.rate)
  if (!rows.length && !issues.length) issues.push({ severity: 'error', message: 'The file has no HSN rows.' })
  return { rows, issues }
}
