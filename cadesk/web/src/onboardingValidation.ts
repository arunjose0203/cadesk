export type Step1Input = {
  firmName: string
  frn: string
  firmPan: string
  firmGstin?: string
}

export type Step2Input = {
  partnerName: string
  membershipNo: string
  email: string
  password: string
}

export type FieldErrors = Record<string, string>

const FRN_REGEX = /^\d{6}[WNSEC]$/
const PAN_REGEX = /^[A-Z]{5}\d{4}[A-Z]$/
const GSTIN_REGEX = /^\d{2}[A-Z]{5}\d{4}[A-Z][1-9A-Z]Z[0-9A-Z]$/
const MEMBERSHIP_REGEX = /^\d{6}$/
const EMAIL_REGEX = /^[^\s@]+@[^\s@]+\.[^\s@]{2,}$/

/** Validates Step 1 (firm profile and ICAI/tax identifiers) of the onboarding wizard. */
export function validateOnboardingStep1(input: Step1Input): FieldErrors {
  const errors: FieldErrors = {}
  const firmName = input.firmName.trim()
  const frn = input.frn.trim().toUpperCase()
  const pan = input.firmPan.trim().toUpperCase()
  const gstin = (input.firmGstin ?? '').trim().toUpperCase()

  if (!firmName) {
    errors.firmName = 'Firm legal name is required.'
  } else if (firmName.length > 200) {
    errors.firmName = 'Firm legal name must be 200 characters or fewer.'
  }

  if (!frn) {
    errors.frn = 'ICAI Firm Registration Number (FRN) is required.'
  } else if (!FRN_REGEX.test(frn)) {
    errors.frn = 'FRN must be 6 digits followed by W, N, S, E, or C (e.g. 104523W).'
  }

  if (!pan) {
    errors.firmPan = 'Firm PAN is required.'
  } else if (!PAN_REGEX.test(pan)) {
    errors.firmPan = 'PAN must be 5 letters, 4 digits, and 1 letter (e.g. AAAFR1234A).'
  }

  if (gstin && !GSTIN_REGEX.test(gstin)) {
    errors.firmGstin = 'GSTIN must be 15 characters (e.g. 27AAAFR1234A1Z5).'
  }

  return errors
}

/** Validates Step 2 (managing partner credentials) matching backend AuthService policy. */
export function validateOnboardingStep2(input: Step2Input): FieldErrors {
  const errors: FieldErrors = {}
  const partnerName = input.partnerName.trim()
  const membershipNo = input.membershipNo.trim()
  const email = input.email.trim()
  const password = input.password

  if (!partnerName) {
    errors.partnerName = 'Partner full name is required.'
  } else if (partnerName.length > 200) {
    errors.partnerName = 'Partner full name must be 200 characters or fewer.'
  }

  if (!membershipNo) {
    errors.membershipNo = 'ICAI Membership Number is required.'
  } else if (!MEMBERSHIP_REGEX.test(membershipNo)) {
    errors.membershipNo = 'Membership number must be exactly 6 digits (e.g. 054321).'
  }

  if (!email) {
    errors.email = 'Official work email address is required.'
  } else if (!EMAIL_REGEX.test(email) || email.length > 254) {
    errors.email = 'Enter a valid email address (e.g. partner@firm.in).'
  }

  if (!password) {
    errors.password = 'Account password is required.'
  } else if (password.length < 10) {
    errors.password = 'Password must be at least 10 characters.'
  } else if (password.length > 128) {
    errors.password = 'Password must be at most 128 characters.'
  } else {
    const localPart = email.split('@')[0]
    if (localPart && password.toLowerCase().includes(localPart.toLowerCase())) {
      errors.password = "Don't use your email name inside the password."
    } else if (new Set(password).size < 4) {
      errors.password = 'Use a less repetitive password (at least 4 distinct characters).'
    }
  }

  return errors
}

/** Summarizes field errors into a single human-readable banner message. */
export function summarizeFieldErrors(errors: FieldErrors): string {
  return Object.values(errors).join(' ')
}
