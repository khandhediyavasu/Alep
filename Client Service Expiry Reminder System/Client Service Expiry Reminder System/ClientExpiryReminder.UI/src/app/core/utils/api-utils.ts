import { HttpErrorResponse, HttpParams } from '@angular/common/http';
import { ApiResponse } from '../../models/api.models';

/** Builds query parameters, skipping null, undefined and blank values. */
export function toHttpParams(query: object): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(query)) {
    if (value === null || value === undefined) continue;
    const text = String(value).trim();
    if (text !== '') params = params.set(key, text);
  }
  return params;
}

/** Extracts `data` from the response envelope. */
export function unwrapData<T>(response: ApiResponse<T>): T {
  return response.data as T;
}

/** An API failure in a form the UI can show. */
export interface ApiErrorInfo {
  /** HTTP status; 0 when the server could not be reached. */
  status: number;
  message: string;
  /** Validation errors keyed by camelCase field name. */
  fieldErrors: Record<string, string[]>;
  traceId: string | null;
}

const DEFAULT_MESSAGES: Record<number, string> = {
  0: 'Cannot reach the server. Check your connection and that the API is running, then try again.',
  400: 'Some of the information is not valid.',
  401: 'Your session has expired. Please sign in again.',
  403: 'You do not have permission to do that.',
  404: 'The requested item was not found.',
  409: 'This record was changed by someone else. Reload and try again.',
  500: 'Something went wrong on the server. Please try again.',
};

export function toApiError(error: unknown): ApiErrorInfo {
  if (!(error instanceof HttpErrorResponse)) {
    return { status: -1, message: 'Something went wrong. Please try again.', fieldErrors: {}, traceId: null };
  }

  const body = isApiResponse(error.error) ? error.error : null;
  const fallback = DEFAULT_MESSAGES[error.status] ?? (error.status >= 500 ? DEFAULT_MESSAGES[500] : 'The request failed.');

  return {
    status: error.status,
    message: body?.message?.trim() || fallback,
    fieldErrors: body?.errors ?? {},
    traceId: body?.traceId ?? null,
  };
}

function isApiResponse(value: unknown): value is ApiResponse<unknown> {
  return typeof value === 'object' && value !== null && 'success' in value;
}
