import { ParamMap, Params } from '@angular/router';
import { fromApiDate } from './date-utils';

/**
 * Helpers for keeping list filters in the URL query string, so filtered views can be bookmarked,
 * shared, and restored with the browser's Back button.
 */

/** Stable key of a set of query parameters (order-independent), to recognise our own URL writes. */
export function paramsKey(params: Params | ParamMap): string {
  const entries: [string, string][] = isParamMap(params)
    ? params.keys.map((key) => [key, params.get(key) ?? ''])
    : Object.entries(params)
        .filter(([, value]) => value !== null && value !== undefined && value !== '')
        .map(([key, value]) => [key, String(value)]);
  return JSON.stringify(entries.sort(([a], [b]) => a.localeCompare(b)));
}

/** Drops empty values and values equal to their default, for short URLs. */
export function compactParams(values: Params, defaults: Params = {}): Params {
  const result: Params = {};
  for (const [key, value] of Object.entries(values)) {
    if (value === null || value === undefined || value === '') continue;
    if (defaults[key] !== undefined && String(defaults[key]) === String(value)) continue;
    result[key] = String(value);
  }
  return result;
}

export function readText(params: ParamMap, key: string): string {
  return (params.get(key) ?? '').trim().substring(0, 100);
}

export function readOption<T extends string>(params: ParamMap, key: string, allowed: readonly T[]): T | null {
  const value = params.get(key);
  return value !== null && (allowed as readonly string[]).includes(value) ? (value as T) : null;
}

export function readInt(params: ParamMap, key: string, fallback: number, min: number, max: number): number {
  const value = Number.parseInt(params.get(key) ?? '', 10);
  return Number.isFinite(value) && value >= min && value <= max ? value : fallback;
}

/** `yyyy-MM-dd` → Date, or null when absent or invalid. */
export function readDate(params: ParamMap, key: string): Date | null {
  return fromApiDate(params.get(key));
}

function isParamMap(value: Params | ParamMap): value is ParamMap {
  return typeof (value as ParamMap).get === 'function' && Array.isArray((value as ParamMap).keys);
}
