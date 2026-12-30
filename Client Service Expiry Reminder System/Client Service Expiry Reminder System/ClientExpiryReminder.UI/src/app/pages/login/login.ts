import { ChangeDetectionStrategy, Component, DestroyRef, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Router } from '@angular/router';
import { finalize } from 'rxjs';
import { environment } from '../../../environments/environment';
import { COMPANY } from '../../core/company';
import { AuthService } from '../../core/services/auth.service';
import { InstallService } from '../../core/services/install.service';
import { toApiError } from '../../core/utils/api-utils';
import { PasswordField } from '../../shared/components/password-field';
import { applyServerErrors } from '../../shared/server-errors';
import { emailValidator, requiredTrimmedValidator } from '../../shared/validators/app-validators';

/** /login. Accounts are created by a super admin on the Users page; there is no self sign-up. */
@Component({
  selector: 'app-login',
  imports: [
    ReactiveFormsModule,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    PasswordField,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <main class="login">
      <section class="intro">
        <header class="brand">
          <span class="brand-logo"><img [src]="company.logo" alt="" width="40" height="24" /></span>
          <span class="brand-name">{{ company.name }}</span>
        </header>
        <div class="pitch">
          <p class="headline">Every renewal, on time.</p>
          <ul>
            <li><mat-icon>event_available</mat-icon> CTE, CCA, CGWA and other expiry dates in one place</li>
            <li><mat-icon>notifications_active</mat-icon> Reminders by email and phone before they run out</li>
            <li><mat-icon>contact_phone</mat-icon> Inquiries followed up until they become clients</li>
          </ul>
        </div>
      </section>

      <section class="form-side">
        <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <div>
            <h1>Sign in</h1>
            <p class="muted">to {{ appName }}</p>
          </div>

          @if (formError()) {
            <div class="form-banner" role="alert">
              <mat-icon>error</mat-icon>
              <span>{{ formError() }}</span>
            </div>
          }

          <mat-form-field>
            <mat-label>Email address</mat-label>
            <input matInput type="email" formControlName="email" maxlength="256" required autocomplete="username" />
            @if (form.controls.email.invalid) {
              <mat-error>{{ emailError() }}</mat-error>
            }
          </mat-form-field>

          <app-password-field [control]="form.controls.password" autocomplete="current-password" />

          <button mat-flat-button type="submit" class="submit" [disabled]="submitting()">
            @if (submitting()) {
              <mat-spinner diameter="18" class="button-spinner" />
            }
            Sign in
          </button>

          <p class="muted small">No account, or forgot your password? Ask your super admin.</p>

          @if (install.canInstall()) {
            <button mat-stroked-button type="button" (click)="install.install()">
              <mat-icon>install_mobile</mat-icon>
              Install app
            </button>
          } @else if (install.needsIosSteps) {
            <p class="muted small">To install the app, open this page in Safari, tap Share, then <b>Add to Home Screen</b>.</p>
          }
        </form>
      </section>
    </main>
  `,
  styles: `
    .login { position: relative; display: grid; grid-template-columns: minmax(0, 1.1fr) minmax(0, 1fr); align-items: center;
      gap: 32px; min-height: 100dvh; box-sizing: border-box; padding: 32px max(40px, calc(50vw - 600px)) 14vh;
      overflow: hidden; background: linear-gradient(#ffffff, #eefaf0); }
    .login::before { content: ''; position: absolute; inset: auto 0 0; height: 34vh;
      background: url('/hills.svg') center bottom / 100% 100% no-repeat; }
    .login > * { position: relative; }
    .brand { display: flex; align-items: center; gap: 12px; margin-bottom: clamp(20px, 6vh, 56px); }
    .brand-logo { display: grid; place-items: center; width: 56px; height: 56px; border-radius: 16px; background: #fff;
      box-shadow: var(--app-shadow); }
    .brand-logo img { width: 42px; height: auto; }
    .brand-name { font-size: 1.1rem; font-weight: 700; color: var(--brand-800); }
    .pitch { max-width: 480px; }
    .headline { margin: 0 0 24px; font-size: clamp(2.1rem, 4.4vw, 3.4rem); font-weight: 800; line-height: 1.06;
      letter-spacing: -0.035em; text-wrap: balance; color: var(--brand-900); }
    ul { display: grid; gap: 14px; margin: 0; padding: 0; list-style: none; color: #3c4a3f; line-height: 1.45; }
    li { display: flex; gap: 12px; }
    li mat-icon { flex: none; color: var(--brand-600); }
    .form-side { display: grid; justify-items: center; }
    form { display: grid; gap: 18px; width: 100%; max-width: 420px; box-sizing: border-box; padding: 36px 32px;
      border-radius: 24px; background: #fff; box-shadow: 0 2px 6px rgba(18, 69, 42, 0.06), 0 24px 60px rgba(18, 69, 42, 0.16); }
    h1 { margin: 0; font-size: 1.9rem; font-weight: 800; letter-spacing: -0.03em; color: var(--ink); }
    p.muted { margin: 4px 0 0; }
    .form-banner { margin-bottom: 0; }
    .submit { height: 48px; font-size: 1rem; }

    @media (max-width: 799.98px) {
      .login { grid-template-columns: minmax(0, 1fr); align-content: start; gap: 24px; padding: 28px 16px 24vh; }
      .login::before { height: 26vh; }
      .brand { justify-content: center; margin: 0; }
      .pitch { display: none; }
      form { padding: 28px 22px; }
    }
  `,
})
export class Login {
  /** Query parameter: the page to open after signing in. */
  readonly returnUrl = input<string>();

  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly install = inject(InstallService);
  protected readonly company = COMPANY;
  protected readonly appName = environment.appName;
  protected readonly submitting = signal(false);
  protected readonly formError = signal<string | null>(null);

  protected readonly form = new FormGroup({
    email: new FormControl('', { nonNullable: true, validators: [requiredTrimmedValidator, emailValidator] }),
    password: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
  });

  protected emailError(): string {
    const errors = this.form.controls.email.errors;
    if (errors?.['server']) return errors['server'] as string;
    return errors?.['required'] ? 'Email address is required.' : 'Enter a valid email address.';
  }

  protected submit(): void {
    this.formError.set(null);
    if (this.submitting()) return;
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const { email, password } = this.form.getRawValue();
    this.submitting.set(true);
    this.auth
      .login(email.trim(), password)
      .pipe(
        finalize(() => this.submitting.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => {
          const url = this.returnUrl();
          // Only pages of this app.
          void this.router.navigateByUrl(url && /^\/(?!\/)/.test(url) ? url : '/dashboard');
        },
        error: (error: unknown) => this.formError.set(applyServerErrors(this.form, toApiError(error))),
      });
  }
}
