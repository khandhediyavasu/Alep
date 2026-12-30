import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, inject, input, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, FormGroupDirective, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { catchError, filter, finalize, of, switchMap, tap } from 'rxjs';
import { ToastService } from '../../../core/services/toast.service';
import { toApiError } from '../../../core/utils/api-utils';
import { MAX_EXPIRY_DATE, MIN_EXPIRY_DATE, toApiDate } from '../../../core/utils/date-utils';
import {
  EDITABLE_INQUIRY_STATUSES,
  Inquiry,
  INQUIRY_SERVICES,
  InquiryRemark,
  InquiryStatus,
  isOpenInquiry,
} from '../../../models/inquiry.models';
import { InquiryApiService } from '../../../services/inquiry-api.service';
import { ConfirmDialogService } from '../../../shared/components/confirm-dialog';
import { PageHeader } from '../../../shared/components/page-header';
import { DmyDatePipe, IndianPhonePipe, TimestampPipe } from '../../../shared/pipes/display.pipes';

/** Ready-made remarks for the most common follow-up outcomes; a click fills the box. */
const QUICK_REMARKS: readonly string[] = [
  'Called, no answer.',
  'Asked to call back later.',
  'Documents requested.',
  'Documents received.',
  'Site visit done.',
  'Quotation sent.',
  'Negotiating on price.',
  'Confirmed; work to start.',
  'Not interested.',
];

/** Inquiry details (/inquiries/:id) with remarks and conversion to a client. */
@Component({
  selector: 'app-inquiry-detail',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatDatepickerModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressSpinnerModule,
    MatSelectModule,
    MatTooltipModule,
    PageHeader,
    DmyDatePipe,
    IndianPhonePipe,
    TimestampPipe,
  ],
  templateUrl: './inquiry-detail.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InquiryDetail {
  /** Route parameter. */
  readonly id = input.required<string>();

  private readonly inquiryApi = inject(InquiryApiService);
  private readonly confirmDialog = inject(ConfirmDialogService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly statuses = EDITABLE_INQUIRY_STATUSES;
  protected readonly quickRemarks = QUICK_REMARKS;
  protected readonly minDate = MIN_EXPIRY_DATE;
  protected readonly maxDate = MAX_EXPIRY_DATE;

  protected readonly inquiry = signal<Inquiry | null>(null);
  protected readonly loading = signal(true);
  protected readonly notFound = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly deleting = signal(false);
  protected readonly savingRemark = signal(false);
  protected readonly deletingRemarkId = signal<number | null>(null);
  protected readonly sendingEmail = signal(false);

  protected readonly remarkForm = new FormGroup({
    remark: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(1000)] }),
    nextFollowUpDate: new FormControl<Date | null>(null),
    status: new FormControl<InquiryStatus | null>(null),
  });

  protected readonly isOpen = computed(() => {
    const i = this.inquiry();
    return !!i && isOpenInquiry(i.status);
  });
  protected readonly isConverted = computed(() => this.inquiry()?.status === 'Converted');

  /** Each requested service with its full name ("Other" shows the details given). */
  protected readonly serviceRows = computed(() => {
    const i = this.inquiry();
    if (!i) return [];
    return INQUIRY_SERVICES.filter((s) => i.services.includes(s.type)).map((s) => ({
      label: s.label,
      name: s.type === 'Other' ? i.otherServiceDetails || s.name : s.name,
    }));
  });

  constructor() {
    effect(() => {
      this.id();
      untracked(() => this.load());
    });
  }

  load(): void {
    const id = Number(this.id());
    if (!Number.isInteger(id) || id <= 0) {
      this.notFound.set(true);
      this.loading.set(false);
      return;
    }

    this.loading.set(true);
    this.error.set(null);
    this.inquiryApi
      .getInquiry(id)
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (inquiry) => this.setInquiry(inquiry),
        error: (error: unknown) => {
          const info = toApiError(error);
          if (info.status === 404) this.notFound.set(true);
          else this.error.set(info.message);
        },
      });
  }

  protected useQuickRemark(text: string): void {
    const control = this.remarkForm.controls.remark;
    const current = control.value.trim();
    control.setValue(current ? `${current} ${text}` : text);
    control.markAsDirty();
  }

  protected addRemark(formDir: FormGroupDirective): void {
    const inquiry = this.inquiry();
    if (!inquiry) return;
    if (this.remarkForm.invalid) {
      this.remarkForm.markAllAsTouched();
      return;
    }

    const v = this.remarkForm.getRawValue();
    const remark = v.remark.trim();
    if (!remark) {
      this.remarkForm.controls.remark.setErrors({ required: true });
      this.remarkForm.controls.remark.markAsTouched();
      return;
    }

    this.savingRemark.set(true);
    this.inquiryApi
      .addRemark(inquiry.id, {
        remark,
        nextFollowUpDate: toApiDate(v.nextFollowUpDate),
        status: v.status && v.status !== inquiry.status ? v.status : null,
      })
      .pipe(
        finalize(() => this.savingRemark.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (updated) => {
          this.setInquiry(updated);
          formDir.resetForm(this.remarkForm.getRawValue()); // clears "submitted", so the empty box is not shown in red
          this.toast.success('Remark added.');
        },
        error: () => undefined, // error toast already shown
      });
  }

  protected deleteRemark(remark: InquiryRemark): void {
    const inquiry = this.inquiry();
    if (!inquiry) return;
    this.confirmDialog
      .confirm({ title: 'Delete remark?', message: `"${remark.remark}"`, confirmText: 'Delete', danger: true })
      .pipe(
        filter(Boolean),
        tap(() => this.deletingRemarkId.set(remark.id)),
        switchMap(() => this.inquiryApi.deleteRemark(inquiry.id, remark.id).pipe(catchError(() => of(null)))),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((updated) => {
        this.deletingRemarkId.set(null);
        if (updated) this.inquiry.set(updated);
      });
  }

  /** Emails the thank-you letter with the documents list; asks first when it has already been sent. */
  protected sendThankYouEmail(): void {
    const inquiry = this.inquiry();
    if (!inquiry?.emailAddress) return;
    const confirmed = inquiry.thankYouEmailSentAt
      ? this.confirmDialog.confirm({
          title: 'Send the thank-you email again?',
          message: `It was already sent to ${inquiry.emailAddress}.`,
          confirmText: 'Send again',
        })
      : of(true);
    confirmed
      .pipe(
        filter(Boolean),
        tap(() => this.sendingEmail.set(true)),
        switchMap(() => this.inquiryApi.sendThankYouEmail(inquiry.id).pipe(catchError(() => of(null)))),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((response) => {
        this.sendingEmail.set(false);
        if (!response) return; // error toast already shown
        if (response.data) this.inquiry.set(response.data);
        this.toast.success(response.message ?? 'Thank-you email sent.');
      });
  }

  protected deleteInquiry(): void {
    const inquiry = this.inquiry();
    if (!inquiry) return;
    this.confirmDialog
      .confirm({
        title: 'Delete inquiry?',
        message: `Delete ${inquiry.inquiryNumber} from "${inquiry.clientName}"?`,
        detail: inquiry.status === 'Converted' ? 'The client created from it is kept.' : 'Its remarks are deleted with it.',
        confirmText: 'Delete',
        danger: true,
      })
      .pipe(
        filter(Boolean),
        tap(() => this.deleting.set(true)),
        switchMap(() => this.inquiryApi.deleteInquiry(inquiry.id).pipe(catchError(() => of(null)))),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((message) => {
        this.deleting.set(false);
        if (message === null) return;
        this.toast.success(message);
        void this.router.navigate(['/inquiries']);
      });
  }

  private setInquiry(inquiry: Inquiry): void {
    this.inquiry.set(inquiry);
    this.notFound.set(false);
    this.remarkForm.reset({ remark: '', nextFollowUpDate: null, status: isOpenInquiry(inquiry.status) || inquiry.status === 'Lost' ? inquiry.status : null });
  }
}
