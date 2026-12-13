import { format, isValid, parse, parseISO } from 'date-fns';

/** Date format of the API (`DateOnly`). */
export const API_DATE_FORMAT = 'yyyy-MM-dd';

/** Date format shown to users everywhere. */
export const DISPLAY_DATE_FORMAT = 'dd-MM-yyyy';

/** Same limits as the API and the database CHECK constraints. */
export const MIN_EXPIRY_DATE = new Date(2000, 0, 1);
export const MAX_EXPIRY_DATE = new Date(2099, 11, 31);

/** Date picked in the UI → `yyyy-MM-dd` for the API. */
export function toApiDate(value: Date | null | undefined): string | null {
  return value instanceof Date && isValid(value) ? format(value, API_DATE_FORMAT) : null;
}

/** `yyyy-MM-dd` from the API → local Date (midnight), for date pickers. */
export function fromApiDate(value: string | null | undefined): Date | null {
  if (!value) return null;
  const date = parse(value.substring(0, 10), API_DATE_FORMAT, new Date());
  return isValid(date) ? date : null;
}

/** `yyyy-MM-dd` → `dd-MM-yyyy`, by rearranging the text (no time-zone shifts possible). */
export function formatApiDate(value: string | null | undefined, fallback = '—'): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(value ?? '');
  return match ? `${match[3]}-${match[2]}-${match[1]}` : fallback;
}

/** ISO UTC timestamp → local `dd-MM-yyyy hh:mm a`. */
export function formatTimestamp(value: string | null | undefined, fallback = '—'): string {
  if (!value) return fallback;
  const date = parseISO(value);
  return isValid(date) ? format(date, `${DISPLAY_DATE_FORMAT} hh:mm a`) : fallback;
}

/** Whole days from `today` to `date` (both treated as calendar dates). */
export function daysBetween(today: Date, date: Date): number {
  const start = Date.UTC(today.getFullYear(), today.getMonth(), today.getDate());
  const end = Date.UTC(date.getFullYear(), date.getMonth(), date.getDate());
  return Math.round((end - start) / 86_400_000);
}

/** Plain-language days remaining: "In 15 days", "Tomorrow", "Today", "Expired 3 days ago". */
export function describeDays(days: number): string {
  if (days > 1) return `In ${days} days`;
  if (days === 1) return 'Tomorrow';
  if (days === 0) return 'Expires today';
  if (days === -1) return 'Expired yesterday';
  return `Expired ${-days} days ago`;
}
