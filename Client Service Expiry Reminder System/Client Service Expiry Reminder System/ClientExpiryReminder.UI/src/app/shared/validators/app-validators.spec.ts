import { FormControl, FormGroup } from '@angular/forms';
import { atLeastOneValidator, emailValidator, indianMobileValidator, requiredTrimmedValidator } from './app-validators';

describe('form validators', () => {
  it('indianMobile: leaves empty to required, rejects invalid numbers', () => {
    expect(indianMobileValidator(new FormControl(''))).toBeNull();
    expect(indianMobileValidator(new FormControl('+91 98765 43210'))).toBeNull();
    expect(indianMobileValidator(new FormControl('12345'))).toEqual({ indianMobile: true });
  });

  it('email: same shape as the API', () => {
    expect(emailValidator(new FormControl('a@b.co'))).toBeNull();
    expect(emailValidator(new FormControl('a@b'))).toEqual({ email: true });
    expect(emailValidator(new FormControl('a b@c.com'))).toEqual({ email: true });
  });

  it('requiredTrimmed: spaces only is empty', () => {
    expect(requiredTrimmedValidator(new FormControl('   '))).toEqual({ required: true });
    expect(requiredTrimmedValidator(new FormControl(' x '))).toBeNull();
  });

  it('atLeastOne: needs one service date', () => {
    const group = new FormGroup(
      {
        cte: new FormControl<Date | null>(null),
        cca: new FormControl<Date | null>(null),
        cgwa: new FormControl<Date | null>(null),
      },
      { validators: atLeastOneValidator(['cte', 'cca', 'cgwa'], 'atLeastOneService') },
    );
    expect(group.hasError('atLeastOneService')).toBe(true);

    group.controls.cca.setValue(new Date(2027, 0, 1));
    expect(group.valid).toBe(true);
  });
});
