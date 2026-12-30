import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { finalize } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { toApiError } from '../../core/utils/api-utils';
import { AppUser, PASSWORD_MAX_LENGTH, PASSWORD_MIN_LENGTH, USER_ROLES, UserRole } from '../../models/auth.models';
import { UserApiService } from '../../services/user-api.service';
import { PasswordField } from '../../shared/components/password-field';
import { applyServerErrors } from '../../shared/server-errors';
import { emailValidator, requiredTrimmedValidator } from '../../shared/validators/app-validators';

export interface UserDialogData {
  /** Null to add a user. */
  user: AppUser | null;
}

/** Add or edit someone who can sign in. Closes with true when saved. */
@Component({
  selector: 'app-user-dialog',
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatSlideToggleModule,
    MatButtonModule,
    MatIconModule,
    PasswordField,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <form [formGroup]="form" (ngSubmit)="save()" novalidate>
      <h2 mat-dialog-title>{{ data.user ? 'Edit user' : 'Add user' }}</h2>
      <mat-dialog-content>
        <div class="dialog-fields">
          @if (formError()) {
            <div class="form-banner" role="alert">
              <mat-icon>error</mat-icon>
              <span>{{ formError() }}</span>
            </div>
          }

          <mat-form-field>
            <mat-label>Name</mat-label>
            <input matInput formControlName="fullName" maxlength="150" required autocomplete="off" />
            @if (form.controls.fullName.invalid) {
              <mat-error>{{ errorFor('fullName') }}</mat-error>
            }
          </mat-form-field>

          <mat-form-field>
            <mat-label>Email address</mat-label>
            <input matInput type="email" formControlName="email" maxlength="256" required autocomplete="off" />
            <mat-hint>They sign in with this address</mat-hint>
            @if (form.controls.email.invalid) {
              <mat-error>{{ errorFor('email') }}</mat-error>
            }
          </mat-form-field>

          @if (!data.user) {
            <app-password-field hint="At least 8 characters. Tell it to them yourself." [control]="form.controls.password" />
          }

          <mat-form-field>
            <mat-label>Role</mat-label>
            <mat-select formControlName="role">
              @for (r of roles; track r.role) {
                <mat-option [value]="r.role">{{ r.label }}</mat-option>
              }
            </mat-select>
            <mat-hint>{{ isSelf ? "You can't change your own role." : roleHint() }}</mat-hint>
          </mat-form-field>

          @if (data.user && !isSelf) {
            <mat-slide-toggle formControlName="isActive">Can sign in</mat-slide-toggle>
          }
        </div>
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        <button mat-button type="button" mat-dialog-close>Cancel</button>
        <button mat-flat-button type="submit" [disabled]="saving()">{{ data.user ? 'Save' : 'Add user' }}</button>
      </mat-dialog-actions>
    </form>
  `,
})
export class UserDialog {
  protected readonly data = inject<UserDialogData>(MAT_DIALOG_DATA);
  private readonly dialogRef = inject<MatDialogRef<UserDialog, boolean>>(MatDialogRef);
  private readonly api = inject(UserApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly roles = USER_ROLES;
  protected readonly isSelf = this.data.user?.id === this.auth.user()?.id;
  protected readonly saving = signal(false);
  protected readonly formError = signal<string | null>(null);

  protected readonly form = new FormGroup({
    fullName: new FormControl(this.data.user?.fullName ?? '', {
      nonNullable: true,
      validators: [requiredTrimmedValidator, Validators.minLength(2)],
    }),
    email: new FormControl(this.data.user?.email ?? '', {
      nonNullable: true,
      validators: [requiredTrimmedValidator, emailValidator],
    }),
    password: new FormControl('', {
      nonNullable: true,
      validators: this.data.user
        ? []
        : [Validators.required, Validators.minLength(PASSWORD_MIN_LENGTH), Validators.maxLength(PASSWORD_MAX_LENGTH)],
    }),
    role: new FormControl<UserRole>({ value: this.data.user?.role ?? 'User', disabled: this.isSelf }, { nonNullable: true }),
    isActive: new FormControl(this.data.user?.isActive ?? true, { nonNullable: true }),
  });

  protected roleHint(): string {
    return USER_ROLES.find((r) => r.role === this.form.controls.role.value)?.hint ?? '';
  }

  protected errorFor(field: 'fullName' | 'email'): string {
    const errors = this.form.controls[field].errors;
    if (errors?.['server']) return errors['server'] as string;
    if (field === 'email') return errors?.['required'] ? 'Email address is required.' : 'Enter a valid email address.';
    return errors?.['required'] ? 'Name is required.' : 'Name must be at least 2 characters.';
  }

  protected save(): void {
    this.formError.set(null);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const { password, ...v } = this.form.getRawValue();
    const request = { ...v, fullName: v.fullName.trim(), email: v.email.trim() };
    const call = this.data.user
      ? this.api.updateUser(this.data.user.id, request)
      : this.api.createUser({ ...request, password });

    this.saving.set(true);
    call
      .pipe(
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (message) => {
          this.toast.success(message);
          if (this.isSelf) this.auth.refreshUser();
          this.dialogRef.close(true);
        },
        error: (error: unknown) => this.formError.set(applyServerErrors(this.form, toApiError(error))),
      });
  }
}
