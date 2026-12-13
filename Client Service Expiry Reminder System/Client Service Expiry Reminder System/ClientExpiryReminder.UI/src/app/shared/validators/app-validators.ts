import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';
import { normalizeIndianMobile } from '../../core/utils/phone-utils';

/** Same pattern as the API's email rule. */
export const EMAIL_PATTERN = /^\s*[^@\s]+@[^@\s]+\.[^@\s]{2,}\s*$/;

/** Indian mobile (any accepted input form). Empty values are left to `required`. */
export const indianMobileValidator: ValidatorFn = (control: AbstractControl): ValidationErrors | null => {
  const value = control.value as string | null;
  if (!value || !value.trim()) return null;
  return normalizeIndianMobile(value) ? null : { indianMobile: true };
};

/** Email in the same shape the API accepts. Empty values are left to `required`. */
export const emailValidator: ValidatorFn = (control: AbstractControl): ValidationErrors | null => {
  const value = control.value as string | null;
  if (!value || !value.trim()) return null;
  return EMAIL_PATTERN.test(value) ? null : { email: true };
};

/** Required, ignoring surrounding spaces. */
export const requiredTrimmedValidator: ValidatorFn = (control: AbstractControl): ValidationErrors | null => {
  const value = control.value;
  return typeof value === 'string' ? (value.trim() ? null : { required: true }) : value == null ? { required: true } : null;
};

/** Group validator: at least one of the named controls has a value. */
export function atLeastOneValidator(controlNames: readonly string[], errorKey = 'atLeastOne'): ValidatorFn {
  return (group: AbstractControl): ValidationErrors | null => {
    const hasValue = controlNames.some((name) => {
      const value = group.get(name)?.value;
      return value !== null && value !== undefined && value !== '';
    });
    return hasValue ? null : { [errorKey]: true };
  };
}
