/**
 * Indian mobile numbers: mirrors the API's PhoneNumberHelper so the form rejects exactly what the
 * server would. Accepted: 9876543210, 98765 43210, +91 98765 43210, +91-9876543210, 919876543210,
 * 09876543210, (98765) 43210. Stored as 10 digits starting with 6-9.
 */
const ALLOWED_CHARACTERS = /^\+?[\d\s\-().]+$/;
const NORMALISED_MOBILE = /^[6-9]\d{9}$/;

/** 10-digit form of a valid Indian mobile, or null if invalid. */
export function normalizeIndianMobile(input: string | null | undefined): string | null {
  const trimmed = (input ?? '').trim();
  if (!trimmed || !ALLOWED_CHARACTERS.test(trimmed)) return null;

  let digits = trimmed.replace(/\D/g, '');
  if (digits.length === 12 && digits.startsWith('91')) {
    digits = digits.substring(2);
  } else if (digits.length === 11 && digits.startsWith('0')) {
    digits = digits.substring(1);
  } else if (trimmed.startsWith('+')) {
    return null; // "+" must be followed by country code 91
  }

  return NORMALISED_MOBILE.test(digits) ? digits : null;
}

/** `9876543210` → `+91 98765 43210`; anything else is returned unchanged. */
export function formatIndianMobile(value: string | null | undefined): string {
  const digits = (value ?? '').trim();
  return /^\d{10}$/.test(digits) ? `+91 ${digits.substring(0, 5)} ${digits.substring(5)}` : digits;
}
