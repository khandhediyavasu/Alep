import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  input,
  OnInit,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { AbstractControl, FormControl, FormGroup, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { Router, RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { ToastService } from '../../../core/services/toast.service';
import { ApiErrorInfo, toApiError } from '../../../core/utils/api-utils';
import { fromApiDate, MAX_EXPIRY_DATE, MIN_EXPIRY_DATE, toApiDate } from '../../../core/utils/date-utils';
import { formatIndianMobile, normalizeIndianMobile } from '../../../core/utils/phone-utils';
import { HasUnsavedChanges } from '../../../guards/unsaved-changes.guard';
import {
  EDITABLE_INQUIRY_STATUSES,
  Inquiry,
  INQUIRY_SERVICES,
  INQUIRY_SOURCES,
  InquirySaveRequest,
  InquiryServiceType,
  InquirySource,
  InquiryStatus,
} from '../../../models/inquiry.models';
import { ClientApiService } from '../../../services/client-api.service';
import { InquiryApiService } from '../../../services/inquiry-api.service';
import { PageHeader } from '../../../shared/components/page-header';
import { emailValidator, indianMobileValidator, requiredTrimmedValidator } from '../../../shared/validators/app-validators';
import { toControlPath } from '../../clients/client-form/client-form';

type FieldName =
  | 'clientName'
  | 'contactPerson'
  | 'area'
  | 'phoneNumber'
  | 'emailAddress'
  | 'inquiryDate'
  | 'services'
  | 'otherServiceDetails'
  | 'requirement'
  | 'quotedAmount'
  | 'nextFollowUpDate'
  | 'remark';

const LABELS: Record<FieldName, string> = {
  clientName: 'Party name',
  contactPerson: 'Contact person',
  area: 'Area',
  phoneNumber: 'Phone number',
  emailAddress: 'Email address',
  inquiryDate: 'Inquiry date',
  services: 'Services',
  otherServiceDetails: 'Other service details',
  requirement: 'Requirement',
  quotedAmount: 'Quoted amount',
  nextFollowUpDate: 'Next follow-up',
  remark: 'Remark',
};

/** When "Other" is ticked, say what it is. */
function otherDetailsValidator(group: AbstractControl): ValidationErrors | null {
  const services = (group.get('services')?.value ?? []) as InquiryServiceType[];
  const details = group.get('otherServiceDetails');
  if (!details) return null;
  const missing = services.includes('Other') && !String(details.value ?? '').trim();
  const { otherRequired: had, ...rest } = details.errors ?? {};
  if (missing && !had) details.setErrors({ ...rest, otherRequired: true });
  else if (!missing && had) details.setErrors(Object.keys(rest).length ? rest : null);
  return null;
}

/** Add inquiry (/inquiries/new) and Edit inquiry (/inquiries/:id/edit). */
@Component({
  selector: 'app-inquiry-form',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatFormFieldModule,
    MatInputModule,
    MatDatepickerModule,
    MatAutocompleteModule,
    MatButtonModule,
    MatChipsModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatSelectModule,
    PageHeader,
  ],
  templateUrl: './inquiry-form.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(window:beforeunload)': 'onBeforeUnload($event)' },
})
export class InquiryForm implements OnInit, HasUnsavedChanges {
  /** Route parameter (absent on /inquiries/new). */
  readonly id = input<string>();

  private readonly inquiryApi = inject(InquiryApiService);
  private readonly clientApi = inject(ClientApiService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly services = INQUIRY_SERVICES;
  protected readonly sources = INQUIRY_SOURCES;
  protected readonly statuses = EDITABLE_INQUIRY_STATUSES;
  protected readonly minDate = MIN_EXPIRY_DATE;
  protected readonly maxDate = MAX_EXPIRY_DATE;

  protected readonly form = new FormGroup(
    {
      clientName: new FormControl('', {
        nonNullable: true,
        validators: [requiredTrimmedValidator, Validators.minLength(2), Validators.maxLength(200)],
      }),
      contactPerson: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(100)] }),
      area: new FormControl('', { nonNullable: true, validators: [requiredTrimmedValidator, Validators.maxLength(100)] }),
      phoneNumber: new FormControl('', { nonNullable: true, validators: [requiredTrimmedValidator, indianMobileValidator] }),
      emailAddress: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(256), emailValidator] }),
      inquiryDate: new FormControl<Date | null>(startOfToday(), Validators.required),
      source: new FormControl<InquirySource>('PhoneCall', { nonNullable: true }),
      status: new FormControl<InquiryStatus>('New', { nonNullable: true }),
      services: new FormControl<InquiryServiceType[]>([], { nonNullable: true, validators: Validators.required }),
      otherServiceDetails: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(200)] }),
      requirement: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(2000)] }),
      quotedAmount: new FormControl<number | null>(null, [Validators.min(0), Validators.max(9_999_999_999.99)]),
      nextFollowUpDate: new FormControl<Date | null>(null),
      remark: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(1000)] }),
    },
    { validators: otherDetailsValidator },
  );

  protected readonly inquiryId = computed(() => {
    const value = Number(this.id());
    return Number.isInteger(value) && value > 0 ? value : null;
  });
  protected readonly isEdit = computed(() => this.id() !== undefined);

  protected readonly loading = signal(false);
  protected readonly notFound = signal(false);
  protected readonly saving = signal(false);
  protected readonly submitted = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly original = signal<Inquiry | null>(null);
  protected readonly isConverted = computed(() => this.original()?.status === 'Converted');

  private readonly areas = signal<string[]>([]);
  protected readonly values = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });

  protected readonly areaOptions = computed(() => {
    const text = (this.values().area ?? '').trim().toLowerCase();
    return this.areas().filter((a) => a.toLowerCase().includes(text) && a.toLowerCase() !== text).slice(0, 50);
  });

  protected readonly phonePreview = computed(() => {
    const normalized = normalizeIndianMobile(this.values().phoneNumber);
    return normalized ? `Saved as ${formatIndianMobile(normalized)}` : '10-digit mobile; +91 or 0 prefix is fine';
  });

  protected readonly hasOther = computed(() => (this.values().services ?? []).includes('Other'));
  protected readonly statusHint = computed(
    () => EDITABLE_INQUIRY_STATUSES.find((s) => s.status === this.values().status)?.hint ?? '',
  );

  ngOnInit(): void {
    this.clientApi
      .getAreas()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((areas) => this.areas.set(areas));

    if (this.isEdit()) this.loadInquiry();
  }

  hasUnsavedChanges(): boolean {
    return this.form.dirty && !this.saving();
  }

  protected onBeforeUnload(event: BeforeUnloadEvent): void {
    if (this.hasUnsavedChanges()) event.preventDefault();
  }

  protected clearDate(field: 'nextFollowUpDate'): void {
    const control = this.form.controls[field];
    control.setValue(null);
    control.markAsDirty();
  }

  protected showServicesError(): boolean {
    const control = this.form.controls.services;
    return control.invalid && (this.submitted() || control.touched);
  }

  protected errorFor(field: FieldName): string {
    const errors = this.form.controls[field].errors;
    if (!errors) return '';
    const label = LABELS[field];
    if (errors['server']) return errors['server'] as string;
    if (errors['otherRequired']) return 'Describe the other service.';
    if (field === 'services' && errors['required']) return 'Choose at least one service.';
    if (errors['required']) return `${label} is required.`;
    if (errors['minlength']) return `${label} must be at least ${errors['minlength'].requiredLength} characters.`;
    if (errors['maxlength']) return `${label} must be at most ${errors['maxlength'].requiredLength} characters.`;
    if (errors['indianMobile']) return 'Enter a valid 10-digit Indian mobile number (starting with 6, 7, 8 or 9).';
    if (errors['email']) return 'Enter a valid email address.';
    if (errors['min'] || errors['max']) return `${label} must be between 0 and 9,99,99,99,999.`;
    if (errors['matDatepickerParse']) return 'Enter the date as DD-MM-YYYY.';
    if (errors['matDatepickerMin'] || errors['matDatepickerMax']) return 'Date must be between 01-01-2000 and 31-12-2099.';
    return `${label} is not valid.`;
  }

  protected save(): void {
    this.submitted.set(true);
    this.formError.set(null);
    this.form.updateValueAndValidity();

    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.focusFirstInvalid();
      return;
    }

    const v = this.form.getRawValue();
    const request: InquirySaveRequest = {
      clientName: v.clientName.trim(),
      contactPerson: v.contactPerson.trim() || null,
      area: v.area.trim(),
      phoneNumber: v.phoneNumber.trim(),
      emailAddress: v.emailAddress.trim() || null,
      inquiryDate: toApiDate(v.inquiryDate),
      source: v.source,
      status: this.isConverted() ? 'Converted' : v.status,
      services: v.services,
      otherServiceDetails: v.services.includes('Other') ? v.otherServiceDetails.trim() || null : null,
      requirement: v.requirement.trim() || null,
      quotedAmount: v.quotedAmount ?? null,
      nextFollowUpDate: toApiDate(v.nextFollowUpDate),
      remark: this.isEdit() ? null : v.remark.trim() || null,
    };

    const id = this.inquiryId();
    const call = id ? this.inquiryApi.updateInquiry(id, request) : this.inquiryApi.createInquiry(request);

    this.saving.set(true);
    call
      .pipe(
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (response) => {
          this.form.markAsPristine();
          this.toast.success(response.message ?? 'Inquiry saved.');
          void this.router.navigate(['/inquiries', response.data?.id ?? id]);
        },
        error: (error: unknown) => this.applyServerErrors(toApiError(error)),
      });
  }

  private loadInquiry(): void {
    const id = this.inquiryId();
    if (!id) {
      this.notFound.set(true);
      return;
    }

    this.loading.set(true);
    this.inquiryApi
      .getInquiry(id)
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (inquiry) => {
          this.original.set(inquiry);
          this.form.reset({
            clientName: inquiry.clientName,
            contactPerson: inquiry.contactPerson ?? '',
            area: inquiry.area,
            phoneNumber: inquiry.phoneNumber,
            emailAddress: inquiry.emailAddress ?? '',
            inquiryDate: fromApiDate(inquiry.inquiryDate),
            source: inquiry.source,
            status: inquiry.status,
            services: [...inquiry.services],
            otherServiceDetails: inquiry.otherServiceDetails ?? '',
            requirement: inquiry.requirement ?? '',
            quotedAmount: inquiry.quotedAmount,
            nextFollowUpDate: fromApiDate(inquiry.nextFollowUpDate),
            remark: '',
          });
          if (inquiry.status === 'Converted') this.form.controls.status.disable({ emitEvent: false });
        },
        error: (error: unknown) => {
          if (toApiError(error).status === 404) this.notFound.set(true);
          else this.formError.set(toApiError(error).message);
        },
      });
  }

  private applyServerErrors(error: ApiErrorInfo): void {
    if (error.status === 404) {
      this.notFound.set(true);
      return;
    }

    const unmatched: string[] = [];
    for (const [key, messages] of Object.entries(error.fieldErrors)) {
      const control = this.form.get(toControlPath(key));
      if (control && messages.length) {
        control.setErrors({ ...control.errors, server: messages[0] });
        control.markAsTouched();
      } else {
        unmatched.push(...messages);
      }
    }
    this.formError.set(unmatched.length ? unmatched.join(' ') : Object.keys(error.fieldErrors).length ? null : error.message);
    this.focusFirstInvalid();
  }

  private focusFirstInvalid(): void {
    setTimeout(() => {
      const element = this.host.nativeElement.querySelector<HTMLElement>('input.ng-invalid, textarea.ng-invalid');
      element?.focus();
    });
  }
}

function startOfToday(): Date {
  const now = new Date();
  return new Date(now.getFullYear(), now.getMonth(), now.getDate());
}
