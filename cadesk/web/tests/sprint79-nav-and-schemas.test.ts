import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import * as rootApi from '../src/api.ts'
import { evaluateSchemaCurrency, parsePeriodStartYear } from '../src/shell/schemaCurrency.ts'

test('api.ts modular barrel re-exports domain API clients', () => {
  for (const key of [
    'api',
    'uploadFile',
    'taxApi',
    'taxAuditApi',
    'tdsApi',
    'gstApi',
    'auditApi',
    'mcaApi',
    'trialBalanceApi',
    'taxNoticesApi',
    'taxLitigationApi',
    'subscriptionApi',
    'systemApi',
  ] as const) {
    assert.ok(key in rootApi && rootApi[key] != null, `Expected ${key} export on src/api.ts`)
  }
})

test('eslint fetch ban exempts only src/api/client.ts after api split', () => {
  const cfgPath = resolve(import.meta.dirname, '..', 'eslint.config.js')
  const cfg = readFileSync(cfgPath, 'utf8')
  assert.match(cfg, /src\/api\/client\.ts/)
  assert.doesNotMatch(cfg, /'src\/api\.ts'/)
})

test('nav.ts groups core everyday desks up front and collapses specialist desks under More desks', () => {
  const navPath = resolve(import.meta.dirname, '..', 'src', 'shell', 'nav.ts')
  const navSource = readFileSync(navPath, 'utf8')

  assert.match(navSource, /id:\s*'more-desks'[\s\S]*defaultCollapsed:\s*true/)
  assert.match(navSource, /id:\s*'banking'[\s\S]*can\('bank\.read'\)/)
  assert.match(navSource, /id:\s*'tax'[\s\S]*id:\s*'tds'[\s\S]*id:\s*'gstr1-export'[\s\S]*id:\s*'taxaudit'[\s\S]*id:\s*'mca'/)

  const readme = readFileSync(resolve(import.meta.dirname, '..', '..', 'README.md'), 'utf8')
  assert.match(readme, /docs\/HISTORY\.md/)
})

test('parsePeriodStartYear and evaluateSchemaCurrency flag post-verified FY/AY exports cleanly', () => {
  assert.equal(parsePeriodStartYear('AY 2026-27'), 2026)
  assert.equal(parsePeriodStartYear('FY 2025-26'), 2025)
  assert.equal(parsePeriodStartYear('2027-28'), 2027)
  assert.equal(parsePeriodStartYear(undefined), null)

  const dec2026 = new Date('2026-12-31T10:00:00Z')

  const itrCurrent = evaluateSchemaCurrency('ITR-1', 'AY 2026-27', dec2026)
  assert.equal(itrCurrent.isStale, false)
  assert.equal(itrCurrent.warning, null)

  const itrNext = evaluateSchemaCurrency('ITR-1', 'AY 2027-28', dec2026)
  assert.equal(itrNext.isStale, true)
  assert.match(itrNext.warning ?? '', /AY 2026-27/)
  assert.match(itrNext.warning ?? '', /AY 2027-28/)
  assert.match(itrNext.warning ?? '', /CBDT/)

  const gstr9Current = evaluateSchemaCurrency('GSTR-9', 'FY 2025-26', dec2026)
  assert.equal(gstr9Current.isStale, false)

  const gstr9Future = evaluateSchemaCurrency('GSTR-9', 'FY 2026-27', dec2026)
  assert.equal(gstr9Future.isStale, true)
  assert.match(gstr9Future.warning ?? '', /FY 2025-26/)

  const apr2027 = new Date('2027-04-02T10:00:00Z')
  for (const key of ['ITR-1', 'FORM-3CD', 'TDS-FVU', 'GSTR-1', 'GSTR-9'] as const) {
    const res = evaluateSchemaCurrency(key, undefined, apr2027)
    assert.equal(res.isStale, true, `Expected ${key} to flag stale on 2027-04-02`)
    assert.ok(res.warning && res.warning.length > 0)
  }
})
