import { test } from 'node:test'
import assert from 'node:assert/strict'
import { validateOnboardingStep1, validateOnboardingStep2 } from '../src/onboardingValidation.ts'
import { ApiError, friendlyErrorMessage } from '../src/api.ts'

test('onboarding Step 1 blocks empty fields and malformed FRN, PAN, and GSTIN', () => {
  const empty = validateOnboardingStep1({ firmName: '', frn: '', firmPan: '', firmGstin: '' })
  assert.ok(empty.firmName)
  assert.ok(empty.frn)
  assert.ok(empty.firmPan)
  assert.equal(empty.firmGstin, undefined)

  const invalid = validateOnboardingStep1({
    firmName: 'Test LLP',
    frn: 'abc',
    firmPan: '123',
    firmGstin: 'BADGST',
  })
  assert.match(invalid.frn, /6 digits followed by W, N, S, E, or C/)
  assert.match(invalid.firmPan, /5 letters, 4 digits, and 1 letter/)
  assert.ok(invalid.firmGstin)

  const valid = validateOnboardingStep1({
    firmName: 'Malabar Associates',
    frn: '104523w',
    firmPan: 'aaafr1234a',
    firmGstin: '27AAAFR1234A1Z5',
  })
  assert.deepEqual(valid, {})
})

test('onboarding Step 2 enforces 6-digit membership, valid email, and password strength', () => {
  const invalid = validateOnboardingStep2({
    partnerName: 'CA Rajesh',
    membershipNo: '12',
    email: 'notanemail',
    password: 'a',
  })
  assert.match(invalid.membershipNo, /6 digits/)
  assert.match(invalid.email, /valid email/)
  assert.match(invalid.password, /at least 10 characters/)

  const emailInPwd = validateOnboardingStep2({
    partnerName: 'CA Rajesh',
    membershipNo: '054321',
    email: 'rajesh@firm.in',
    password: 'rajesh-password-1',
  })
  assert.match(emailInPwd.password, /email name/)

  const valid = validateOnboardingStep2({
    partnerName: 'CA Rajesh',
    membershipNo: '054321',
    email: 'rajesh@firm.in',
    password: 'Correct-Horse-42!',
  })
  assert.deepEqual(valid, {})
})

test('friendlyErrorMessage normalizes network errors and ApiError payloads consistently', () => {
  assert.equal(
    friendlyErrorMessage(new TypeError('Failed to fetch')),
    'Unable to reach the server. Please check your connection and try again.',
  )
  assert.equal(
    friendlyErrorMessage(new ApiError(401, 'Email or password is incorrect.')),
    'Email or password is incorrect.',
  )
  assert.equal(
    friendlyErrorMessage(new ApiError(400, 'Bad Request', { email: ['Enter a valid email address.'] })),
    'Enter a valid email address.',
  )
})
