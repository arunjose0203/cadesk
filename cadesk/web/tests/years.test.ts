import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readdirSync, readFileSync } from 'node:fs'
import { join, relative } from 'node:path'
import { assessmentYearOf, currentFinancialYear, financialYears, fyEnd, fyStart, lastFinishedFinancialYear, previousFinancialYear } from '../src/shell/years.ts'
import { percentOrDash } from '../src/shell/percent.ts'

const on = (y: number, m: number, d: number) => new Date(y, m - 1, d)

test('the year list starts at the current year and moves on by itself on 1 April', () => {
  assert.deepEqual(financialYears(3, on(2027, 3, 31)), ['2026-27', '2025-26', '2024-25'])
  assert.deepEqual(financialYears(3, on(2027, 4, 1)), ['2027-28', '2026-27', '2025-26'])
})

test('the last finished year is the one before the current year', () => {
  assert.equal(currentFinancialYear(on(2027, 1, 2)).fy, '2026-27')
  assert.equal(lastFinishedFinancialYear(on(2027, 1, 2)), '2025-26')
  assert.equal(lastFinishedFinancialYear(on(2027, 4, 1)), '2026-27')
})

test('the other dates of a year follow from it, also over the turn of a century', () => {
  assert.equal(assessmentYearOf('2026-27'), '2027-28')
  assert.equal(assessmentYearOf('2098-99'), '2099-00')
  assert.equal(previousFinancialYear('2026-27'), '2025-26')
  assert.equal(fyStart('2026-27'), '2026-04-01')
  assert.equal(fyEnd('2026-27'), '2027-03-31')
})

test('a percentage with nothing behind it is a dash, and a real zero is still shown', () => {
  assert.equal(percentOrDash(null), '–')
  assert.equal(percentOrDash(undefined), '–')
  assert.equal(percentOrDash(0), '0%')
  assert.equal(percentOrDash(87.5), '87.5%')
})

/* ---- Guards on the screens themselves ---- */

const src = join(import.meta.dirname, '../src')
const screens = (readdirSync(src, { recursive: true }) as string[])
  .filter(f => /\.tsx?$/.test(f))
  .map(f => ({ name: relative('.', f).replaceAll('\\', '/'), text: readFileSync(join(src, f), 'utf8').replace(/\/\*[\s\S]*?\*\/|^\s*\/\/.*$/gm, '') }))

test('no screen has a year built in', () => {
  // These follow the return files and Acts that CaDesk supports, which change with a release and not with the calendar.
  const tiedToReturnForms = ['TaxPage.tsx', 'TaxAuditDeskPage.tsx', 'PresumptiveTaxPage.tsx', 'tax/']
  const found = screens
    .filter(s => !tiedToReturnForms.some(t => s.name.startsWith(t)))
    .flatMap(s => s.text.split('\n').filter(l => /['"]20\d\d-\d\d['"]/.test(l) && !/placeholder=|"fp":/.test(l)).map(l => `${s.name}: ${l.trim()}`))
  assert.deepEqual(found, [])
})

test('no screen shows a "Sprint" label', () => {
  const found = screens.flatMap(s => s.text.split('\n').filter(l => /\bSprint \d+/.test(l)).map(l => `${s.name}: ${l.trim()}`))
  assert.deepEqual(found, [])
})

test('no screen falls back to 100%', () => {
  const found = screens.flatMap(s => s.text.split('\n').filter(l => /\?\? 100\}%|>100% Compliant</.test(l)).map(l => `${s.name}: ${l.trim()}`))
  assert.deepEqual(found, [])
})
