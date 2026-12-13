import { HttpErrorResponse } from '@angular/common/http';
import { toApiError, toHttpParams } from './api-utils';
import { daysBetween, describeDays, formatApiDate, fromApiDate, toApiDate } from './date-utils';
import { formatIndianMobile, normalizeIndianMobile } from './phone-utils';
import { statusForDays } from './status-utils';

describe('normalizeIndianMobile (mirrors the API)', () => {
  it.each([
    ['9876543210', '9876543210'],
    ['98765 43210', '9876543210'],
    ['+91 98765 43210', '9876543210'],
    ['+91-9876543210', '9876543210'],
    ['919876543210', '9876543210'],
    ['09876543210', '9876543210'],
    ['(98765) 43210', '9876543210'],
    ['  6000000000 ', '6000000000'],
  ])('accepts %s', (input, expected) => {
    expect(normalizeIndianMobile(input)).toBe(expected);
  });

  it.each(['', '   ', '5876543210', '987654321', '98765432101', '+1 9876543210', '+9876543210', '98765abc10', '2658 1234'])(
    'rejects "%s"',
    (input) => {
      expect(normalizeIndianMobile(input)).toBeNull();
    },
  );

  it('formats 10 digits for display', () => {
    expect(formatIndianMobile('9876543210')).toBe('+91 98765 43210');
    expect(formatIndianMobile('12345')).toBe('12345');
  });
});

describe('date utils', () => {
  it('converts between the API format and Date without shifting the day', () => {
    const date = fromApiDate('2026-12-31');
    expect(date?.getFullYear()).toBe(2026);
    expect(date?.getMonth()).toBe(11);
    expect(date?.getDate()).toBe(31);
    expect(toApiDate(date)).toBe('2026-12-31');
  });

  it('rejects invalid input', () => {
    expect(fromApiDate('2026-02-30')).toBeNull();
    expect(fromApiDate(null)).toBeNull();
    expect(toApiDate(new Date('nope'))).toBeNull();
    expect(toApiDate(null)).toBeNull();
  });

  it('shows dates as DD-MM-YYYY', () => {
    expect(formatApiDate('2027-03-05')).toBe('05-03-2027');
    expect(formatApiDate(null)).toBe('—');
  });

  it('counts calendar days', () => {
    expect(daysBetween(new Date(2026, 11, 11, 23, 59), new Date(2026, 11, 12, 0, 1))).toBe(1);
    expect(daysBetween(new Date(2026, 11, 11), new Date(2026, 11, 1))).toBe(-10);
    expect(daysBetween(new Date(2026, 11, 11), new Date(2027, 11, 11))).toBe(365);
  });

  it.each([
    [15, 'In 15 days'],
    [1, 'Tomorrow'],
    [0, 'Expires today'],
    [-1, 'Expired yesterday'],
    [-45, 'Expired 45 days ago'],
  ])('describes %i days as "%s"', (days, text) => {
    expect(describeDays(days)).toBe(text);
  });
});

describe('statusForDays (same rule as the API)', () => {
  it.each([
    [-1, 'Expired'],
    [0, 'ExpiringSoon'],
    [30, 'ExpiringSoon'],
    [31, 'Active'],
  ])('%i days → %s', (days, status) => {
    expect(statusForDays(days, 30)).toBe(status);
  });
});

describe('api utils', () => {
  it('skips empty query values', () => {
    const params = toHttpParams({ search: ' abc ', area: '', phone: null, status: undefined, page: 2 });
    expect(params.toString()).toBe('search=abc&page=2');
  });

  it('uses the API message and field errors', () => {
    const error = new HttpErrorResponse({
      status: 400,
      error: { success: false, message: 'Validation failed.', data: null, errors: { phoneNumber: ['Bad'] }, traceId: 't1' },
    });
    expect(toApiError(error)).toEqual({
      status: 400,
      message: 'Validation failed.',
      fieldErrors: { phoneNumber: ['Bad'] },
      traceId: 't1',
    });
  });

  it('explains an unreachable server', () => {
    const info = toApiError(new HttpErrorResponse({ status: 0 }));
    expect(info.message).toContain('Cannot reach the server');
  });
});
