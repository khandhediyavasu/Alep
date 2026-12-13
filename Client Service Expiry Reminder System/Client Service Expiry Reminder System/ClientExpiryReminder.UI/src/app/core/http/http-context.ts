import { HttpContext, HttpContextToken } from '@angular/common/http';

/** Set on a request to keep it from showing the global progress bar. */
export const SKIP_LOADING = new HttpContextToken<boolean>(() => false);

/** Set on a request whose caller shows its own error message. */
export const SKIP_ERROR_TOAST = new HttpContextToken<boolean>(() => false);

export function silentRequest(): HttpContext {
  return new HttpContext().set(SKIP_LOADING, true).set(SKIP_ERROR_TOAST, true);
}
