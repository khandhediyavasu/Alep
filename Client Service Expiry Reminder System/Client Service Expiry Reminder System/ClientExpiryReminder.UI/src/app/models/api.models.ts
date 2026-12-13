/** Envelope of every API response: `{ success, message, data, errors, traceId }`. */
export interface ApiResponse<T> {
  success: boolean;
  message: string | null;
  data: T | null;
  /** Validation errors keyed by camelCase field name (e.g. `phoneNumber`). */
  errors: Record<string, string[]> | null;
  traceId: string | null;
}

/** One page of results plus paging metadata. */
export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export type SortDirection = 'Asc' | 'Desc';

export const PAGE_SIZE_OPTIONS = [10, 25, 50, 100] as const;
