import { test } from 'node:test'
import assert from 'node:assert/strict'
import { planAction } from '../src/planAction.ts'

const sub = (planTier: string, status = 'Active', isTrialActive = false) => ({ planTier, status, isTrialActive })

test('a paying firm can renew its own plan', () => {
  assert.equal(planAction('GROWTH', sub('GROWTH')), 'renew')
})

test('a firm on trial, or whose trial ended, can pay for any plan including its own', () => {
  assert.equal(planAction('STARTER', sub('STARTER', 'Trialing', true)), 'pay')
  assert.equal(planAction('STARTER', sub('STARTER', 'Trialing', false)), 'pay')
  assert.equal(planAction('GROWTH', sub('STARTER', 'Trialing', false)), 'pay')
  assert.equal(planAction('GROWTH', null), 'pay')
})

test('a higher plan is paid for, a lower one is a downgrade', () => {
  assert.equal(planAction('ENTERPRISE', sub('GROWTH')), 'pay')
  assert.equal(planAction('STARTER', sub('GROWTH')), 'downgrade')
})
