import { FormGroup } from '@angular/forms';
import { ApiErrorInfo } from '../core/utils/api-utils';

/**
 * Shows the API's field errors on the matching controls (as `server`). Returns what is left to show
 * above the form, or null when every error has its own field.
 */
export function applyServerErrors(form: FormGroup, error: ApiErrorInfo): string | null {
  const unmatched: string[] = [];
  const entries = Object.entries(error.fieldErrors);
  for (const [key, messages] of entries) {
    const control = form.get(key);
    if (control && messages.length) {
      control.setErrors({ ...control.errors, server: messages[0] });
      control.markAsTouched();
    } else {
      unmatched.push(...messages);
    }
  }
  if (unmatched.length) return unmatched.join(' ');
  return entries.length ? null : error.message;
}
