import type { B2csAmendment } from './gstr1.ts'

/* What is typed in the corrections panel, and how it becomes GSTR-1 amendments. */

export type B2csAmendmentDraft = { id: number; month: string; pos: string; rate: string; taxable: string; cess: string }

export const newB2csAmendment = (id: number, pos: string): B2csAmendmentDraft => ({ id, month: '', pos, rate: '18', taxable: '', cess: '' })

export const toB2csAmendments = (rows: B2csAmendmentDraft[]): B2csAmendment[] => rows.map(r => ({
  originalPeriod: r.month ? `${r.month.slice(5, 7)}${r.month.slice(0, 4)}` : '',
  placeOfSupply: r.pos,
  rate: Number(r.rate),
  taxableValue: r.taxable.trim() === '' ? NaN : Number(r.taxable),
  cess: Number(r.cess || 0),
}))
