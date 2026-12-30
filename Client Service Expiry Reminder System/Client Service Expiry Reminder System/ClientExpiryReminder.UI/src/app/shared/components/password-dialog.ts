import { ChangeDetectionStrategy, Component, DestroyRef, inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AbstractControl, FormControl, FormGroup, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { finalize } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { toApiError } from '../../core/utils/api-utils';
import { AppUser, PASSWORD_MAX_LENGTH, PASSWORD_MIN_LENGTH } from '../../models/auth.models';
import { UserApiService } from '../../services/user-api.service';
import { applyServerErrors } from '../server-errors';
import { PasswordField } from './password-field';

interface PasswordDialogData {
  /** Whose password a super admin resets; null for the signed-in user's own. */
  user: AppUser | null;
}

const passwordLength = [Validators.required, Validators.minLength(PASSWORD_MIN_LENGTH), Validators.maxLength(PASSWORD_MAX_LENGTH)];

function repeatMatches(group: AbstractControl): ValidationErrors | null {
  const repeat = group.get('repeatPassword');
  if (!repeat?.value) return null;
  const differs = repeat.value !== group.get('newPassword')?.value;
  if (differs) repeat.setErrors({ server: 'The two passwords are not the same.' });
  else if (repeat.hasError('server')) repeat.setErrors(null);
  return null;
}

/** Change your own password, or (super admin) set someone else's. */
@Component({
  selector: 'app-password-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatButtonModule, MatIconModule, PasswordField],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <form [formGroup]="form" (ngSubmit)="save()" novalidate>
      <h2 mat-dialog-title>{{ data.user ? 'Reset password' : 'Change password' }}</h2>
      <mat-dialog-content>
        <div class="dialog-fields">
          @if (formError()) {
            <div class="form-banner" role="alert">
              <mat-icon>error</mat-icon>
              <span>{{ formError() }}</span>
            </div>
          }
          @if (data.user; as user) {
            <p class="muted small">
              Set a new password for <b>{{ user.fullName }}</b> and tell it to them. They will be signed out everywhere.
            </p>
          } @else {
            <p class="muted small">Your other devices will be signed out.</p>
            <app-password-field
              label="Current password"
              [control]="form.controls.currentPassword"
              autocomplete="current-password"
            />
          }
          <app-password-field label="New password" hint="At least 8 characters" [control]="form.controls.newPassword" />
          <app-password-field label="Repeat new password" [control]="form.controls.repeatPassword" />
        </div>
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        <button mat-button type="button" mat-dialog-close>Cancel</button>
        <button mat-flat-button type="submit" [disabled]="saving()">Save password</button>
      </mat-dialog-actions>
    </form>
  `,
})
export class PasswordDialog {
  protected readonly data = inject<PasswordDialogData>(MAT_DIALOG_DATA);
  private readonly dialogRef = inject(MatDialogRef<PasswordDialog>);
  private readonly auth = inject(AuthService);
  private readonly userApi = inject(UserApiService);
  private readonly toast = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly saving = signal(false);
  protected readonly formError = signal<string | null>(null);

  protected readonly form = new FormGroup(
    {
      currentPassword: new FormControl('', { nonNullable: true, validators: this.data.user ? [] : [Validators.required] }),
      newPassword: new FormControl('', { nonNullable: true, validators: passwordLength }),
      repeatPassword: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    },
    { validators: repeatMatches },
  );

  protected save(): void {
    this.formError.set(null);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const { currentPassword, newPassword } = this.form.getRawValue();
    const call = this.data.user
      ? this.userApi.resetPassword(this.data.user.id, newPassword)
      : this.auth.changePassword(currentPassword, newPassword);

    this.saving.set(true);
    call
      .pipe(
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (message) => {
          this.toast.success(message);
          this.dialogRef.close();
        },
        error: (error: unknown) => this.formError.set(applyServerErrors(this.form, toApiError(error))),
      });
  }
}

@Injectable({ providedIn: 'root' })
export class PasswordDialogService {
  private readonly dialog = inject(MatDialog);

  /** For the signed-in user's own password. */
  changeOwn(): void {
    this.open(null);
  }

  resetFor(user: AppUser): void {
    this.open(user);
  }

  private open(user: AppUser | null): void {
    this.dialog.open<PasswordDialog, PasswordDialogData>(PasswordDialog, {
      data: { user },
      width: '440px',
      maxWidth: '92vw',
    });
  }
}
