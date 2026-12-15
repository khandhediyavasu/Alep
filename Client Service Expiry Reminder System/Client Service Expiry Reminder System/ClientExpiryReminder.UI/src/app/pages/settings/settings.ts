import { ChangeDetectionStrategy, Component, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormControl,
  FormGroup,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatChipInputEvent, MatChipsModule } from '@angular/material/chips';
import { MatExpansionModule } from '@angular/material/expansion';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { filter, finalize, switchMap, tap } from 'rxjs';
import { ToastService } from '../../core/services/toast.service';
import { ApiErrorInfo, toApiError } from '../../core/utils/api-utils';
import { formatTimestamp } from '../../core/utils/date-utils';
import { HasUnsavedChanges } from '../../guards/unsaved-changes.guard';
import { ReminderSettings, ReminderStatus, WEEK_DAYS, WeekDay } from '../../models/notification.models';
import { NotificationApiService } from '../../services/notification-api.service';
import { ConfirmDialogService } from '../../shared/components/confirm-dialog';
import { PageHeader } from '../../shared/components/page-header';
import { EMAIL_PATTERN } from '../../shared/validators/app-validators';
import { DevicesPanel } from './devices-panel';

/** Days offered as tick-boxes; any other day already saved is shown too. */
const DAY_CHOICES = [90, 60, 30, 15, 7, 3, 1, 0];

function nonEmptyList(control: AbstractControl<unknown[]>): ValidationErrors | null {
  return control.value?.length ? null : { required: true };
}

/** /settings: when reminders go out, who gets them, and the scheduler's status. */
@Component({
  selector: 'app-settings',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatChipsModule,
    MatCheckboxModule,
    MatExpansionModule,
    MatSlideToggleModule,
    MatButtonModule,
    MatIconModule,
    MatTooltipModule,
    MatProgressSpinnerModule,
    PageHeader,
    DevicesPanel,
  ],
  templateUrl: './settings.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(window:beforeunload)': 'onBeforeUnload($event)' },
})
export class Settings implements OnInit, HasUnsavedChanges {
  private readonly api = inject(NotificationApiService);
  private readonly toast = inject(ToastService);
  private readonly confirm = inject(ConfirmDialogService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly form = new FormGroup({
    reminderEnabled: new FormControl(true, { nonNullable: true }),
    runTime: new FormControl('09:00', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/^([01]\d|2[0-3]):[0-5]\d$/)],
    }),
    intervalDays: new FormControl<number[]>([], { nonNullable: true, validators: [nonEmptyList] }),
    expiringSoonDays: new FormControl(30, {
      nonNullable: true,
      validators: [Validators.required, Validators.min(1), Validators.max(365)],
    }),
    maxRetryAttempts: new FormControl(3, {
      nonNullable: true,
      validators: [Validators.required, Validators.min(0), Validators.max(10)],
    }),
    pushEnabled: new FormControl(true, { nonNullable: true }),
    emailEnabled: new FormControl(false, { nonNullable: true }),
    adminEmailRecipients: new FormControl<string[]>([], { nonNullable: true }),
    clientEmailEnabled: new FormControl(false, { nonNullable: true }),
    clientPushEnabled: new FormControl(true, { nonNullable: true }),
    inquirySummaryEnabled: new FormControl(true, { nonNullable: true }),
    inquirySummaryDay: new FormControl<WeekDay>('Monday', { nonNullable: true }),
    inquiryEmailEnabled: new FormControl(true, { nonNullable: true }),
    inquiryPushEnabled: new FormControl(true, { nonNullable: true }),
  });

  protected readonly weekDays = WEEK_DAYS;

  protected readonly loading = signal(true);
  protected readonly loadError = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly running = signal(false);
  protected readonly testing = signal(false);
  protected readonly sendingSummary = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly status = signal<ReminderStatus | null>(null);
  protected readonly intervalError = signal<string | null>(null);
  protected readonly recipientError = signal<string | null>(null);

  ngOnInit(): void {
    this.load();
  }

  hasUnsavedChanges(): boolean {
    return this.form.dirty && !this.saving();
  }

  protected onBeforeUnload(event: BeforeUnloadEvent): void {
    if (this.hasUnsavedChanges()) event.preventDefault();
  }

  protected load(): void {
    this.loading.set(true);
    this.loadError.set(null);
    this.api
      .getSettings()
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (settings) => this.resetForm(settings),
        error: (error: unknown) => this.loadError.set(toApiError(error).message),
      });
    this.loadStatus();
  }

  protected loadStatus(): void {
    this.api
      .getStatus()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({ next: (status) => this.status.set(status), error: () => this.status.set(null) });
  }

  // ----- Reminder days (tick-boxes) -----

  /** The standard choices plus any other day that is already saved. */
  protected dayOptions(): number[] {
    const days = new Set([...DAY_CHOICES, ...this.form.controls.intervalDays.value]);
    return [...days].sort((a, b) => b - a);
  }

  protected dayLabel(day: number): string {
    if (day === 0) return 'On expiry day';
    return day === 1 ? '1 day' : `${day} days`;
  }

  protected setIntervals(days: number[] | null): void {
    const control = this.form.controls.intervalDays;
    control.setValue([...(days ?? [])].sort((a, b) => b - a));
    control.markAsDirty();
    control.markAsTouched();
    this.intervalError.set(control.value.length ? null : 'Choose at least one day.');
  }

  /** Open "Advanced" when one of its fields needs fixing. */
  protected advancedHasError(): boolean {
    const { expiringSoonDays, maxRetryAttempts } = this.form.controls;
    return expiringSoonDays.invalid || maxRetryAttempts.invalid;
  }

  // ----- Admin email recipients (chips) -----

  protected addRecipient(event: MatChipInputEvent): void {
    const control = this.form.controls.adminEmailRecipients;
    const entries = event.value
      .split(/[,;\s]+/)
      .map((e) => e.trim())
      .filter(Boolean);
    if (!entries.length) return;

    const invalid = entries.filter((e) => !EMAIL_PATTERN.test(e));
    if (invalid.length) {
      this.recipientError.set(`Not a valid email address: ${invalid.join(', ')}`);
      return;
    }

    const current = control.value;
    const added = entries.filter((e) => !current.some((c) => c.toLowerCase() === e.toLowerCase()));
    control.setValue([...current, ...added]);
    control.markAsDirty();
    control.updateValueAndValidity();
    this.recipientError.set(null);
    event.chipInput.clear();
  }

  protected removeRecipient(email: string): void {
    const control = this.form.controls.adminEmailRecipients;
    control.setValue(control.value.filter((e) => e !== email));
    control.markAsDirty();
  }

  // ----- Save / discard -----

  protected save(): void {
    this.formError.set(null);
    const v = this.form.getRawValue();
    if (v.emailEnabled && v.adminEmailRecipients.length === 0) {
      this.recipientError.set('Add at least one recipient, or turn admin email off.');
    } else if (this.inquiryEmailOn() && v.adminEmailRecipients.length === 0) {
      this.recipientError.set('Add at least one recipient, or turn the inquiry summary email off.');
    }
    if (this.form.invalid || this.recipientError() || this.intervalError()) {
      this.form.markAllAsTouched();
      this.formError.set('Fix the highlighted settings, then save again.');
      return;
    }

    this.saving.set(true);
    this.api
      .updateSettings(v)
      .pipe(
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (response) => {
          if (response.data) this.resetForm(response.data);
          this.toast.success(response.message ?? 'Settings saved.');
          this.loadStatus();
        },
        error: (error: unknown) => this.applyServerErrors(toApiError(error)),
      });
  }

  protected discard(): void {
    this.load();
  }

  // ----- Actions -----

  protected sendTestEmail(): void {
    if (this.form.dirty) {
      this.toast.info('Save your changes first; the test email goes to the saved recipients.');
      return;
    }
    this.testing.set(true);
    this.api
      .sendTestEmail()
      .pipe(
        finalize(() => this.testing.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (response) => {
          if (response.data?.deliveryStatus !== 'Sent') this.toast.error(response.message ?? 'Test email failed.');
          else if (this.status()?.emailSavedToFolder) this.toast.info(response.message ?? 'Test email saved, not delivered.');
          else this.toast.success(response.message ?? 'Test email sent.');
        },
      });
  }

  /** The weekly inquiry summary goes out by email. */
  protected inquiryEmailOn(): boolean {
    const { inquirySummaryEnabled, inquiryEmailEnabled } = this.form.controls;
    return inquirySummaryEnabled.value && inquiryEmailEnabled.value;
  }

  /** Admin addresses are needed for reminder emails or inquiry summary emails. */
  protected adminEmailsNeeded(): boolean {
    return this.form.controls.emailEnabled.value || this.inquiryEmailOn();
  }

  protected sendInquirySummary(): void {
    if (this.form.dirty) {
      this.toast.info('Save your changes first; the summary uses the saved settings.');
      return;
    }
    this.sendingSummary.set(true);
    this.api
      .sendInquirySummary()
      .pipe(
        finalize(() => this.sendingSummary.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (response) => {
          const result = response.data;
          const message = response.message ?? result?.message ?? 'Done.';
          if (result && result.failed > 0) this.toast.error(message);
          else if (result?.nothingToReport) this.toast.info(message);
          else this.toast.success(message);
        },
      });
  }

  protected runNow(): void {
    this.confirm
      .confirm({
        title: 'Send due reminders now?',
        message: 'This checks every client service now and sends any reminder that is due today.',
        detail: 'Reminders already sent are never sent again, so this is safe to repeat.',
        confirmText: 'Send now',
      })
      .pipe(
        filter(Boolean),
        tap(() => this.running.set(true)),
        switchMap(() => this.api.runNow().pipe(finalize(() => this.running.set(false)))),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (response) => {
          if (response.data && response.data.failed > 0) this.toast.error(response.message ?? 'Some reminders failed.');
          else this.toast.success(response.message ?? 'Done.');
          this.loadStatus();
        },
      });
  }

  protected formatTimestamp(value: string | null | undefined): string {
    return formatTimestamp(value);
  }

  protected errorFor(field: 'runTime' | 'expiringSoonDays' | 'maxRetryAttempts'): string {
    const errors = this.form.controls[field].errors;
    if (!errors) return '';
    if (errors['server']) return errors['server'] as string;
    if (field === 'runTime') return 'Enter a time such as 09:00 (24-hour).';
    if (field === 'expiringSoonDays') return 'Enter a number of days from 1 to 365.';
    return 'Enter a number from 0 to 10.';
  }

  private resetForm(settings: ReminderSettings): void {
    this.form.reset(settings);
    this.intervalError.set(null);
    this.recipientError.set(null);
    this.formError.set(null);
  }

  private applyServerErrors(error: ApiErrorInfo): void {
    const unmatched: string[] = [];
    for (const [key, messages] of Object.entries(error.fieldErrors)) {
      if (key === 'intervalDays') this.intervalError.set(messages[0]);
      else if (key === 'adminEmailRecipients') this.recipientError.set(messages[0]);
      else {
        const control = this.form.get(key);
        if (control && messages.length) {
          control.setErrors({ server: messages[0] });
          control.markAsTouched();
        } else unmatched.push(...messages);
      }
    }
    this.formError.set(unmatched.length ? unmatched.join(' ') : error.message);
  }
}
