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
import {
  AbstractControl,
  FormArray,
  FormControl,
  FormGroup,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { ToastService } from '../../../core/services/toast.service';
import { ApiErrorInfo, toApiError } from '../../../core/utils/api-utils';
import {
  daysBetween,
  describeDays,
  fromApiDate,
  MAX_EXPIRY_DATE,
  MIN_EXPIRY_DATE,
  toApiDate,
} from '../../../core/utils/date-utils';
import { formatIndianMobile, normalizeIndianMobile } from '../../../core/utils/phone-utils';
import { statusForDays } from '../../../core/utils/status-utils';
import {
  ACCOUNT_STATUSES,
  Client,
  ClientAccountStatus,
  ClientSaveRequest,
  OtherService,
  SERVICE_TYPES,
  ServiceStatus,
} from '../../../models/client.models';
import { Inquiry, inquiryServiceLabel, InquiryServiceType } from '../../../models/inquiry.models';
import { ClientApiService } from '../../../services/client-api.service';
import { InquiryApiService } from '../../../services/inquiry-api.service';
import { HasUnsavedChanges } from '../../../guards/unsaved-changes.guard';
import { PageHeader } from '../../../shared/components/page-header';
import { emailValidator, indianMobileValidator, requiredTrimmedValidator } from '../../../shared/validators/app-validators';

type FieldName = 'clientName' | 'area' | 'phoneNumber' | 'emailAddress' | 'gpcbId' | DateFieldName;
type DateFieldName = 'cteExpiryDate' | 'ccaExpiryDate' | 'cgwaExpiryDate';
type OtherFieldName = 'serviceName' | 'expiryDate';

const DATE_FIELDS: readonly DateFieldName[] = ['cteExpiryDate', 'ccaExpiryDate', 'cgwaExpiryDate'];

/** Keep in step with ClientSaveRequest.MaxOtherServices in the API. */
export const MAX_OTHER_SERVICES = 20;
const OTHER_NAME_MAX = 100;

const LABELS: Record<FieldName, string> = {
  clientName: 'Client name',
  area: 'Area',
  phoneNumber: 'Phone number',
  emailAddress: 'Email address',
  gpcbId: 'GPCB ID',
  cteExpiryDate: 'CTE valid upto',
  ccaExpiryDate: 'CCA valid upto',
  cgwaExpiryDate: 'CGWA valid upto',
};

interface DateHint {
  text: string;
  status: ServiceStatus;
}

type OtherServiceGroup = FormGroup<{
  /** Id of an existing other service; null for a new row. */
  id: FormControl<number | null>;
  serviceName: FormControl<string>;
  expiryDate: FormControl<Date | null>;
}>;

function otherServiceGroup(service?: OtherService): OtherServiceGroup {
  return new FormGroup({
    id: new FormControl<number | null>(service?.id ?? null),
    serviceName: new FormControl(service?.serviceName ?? '', {
      nonNullable: true,
      validators: [requiredTrimmedValidator, Validators.maxLength(OTHER_NAME_MAX)],
    }),
    expiryDate: new FormControl<Date | null>(fromApiDate(service?.expiryDate ?? null), Validators.required),
  });
}

/** A standard date or at least one other service row. */
function atLeastOneServiceValidator(group: AbstractControl): ValidationErrors | null {
  if (group.get('accountStatus')?.value === 'Enquiry') return null; // an enquiry may not hold any service yet
  const hasStandard = DATE_FIELDS.some((field) => group.get(field)?.value != null);
  const others = group.get('otherServices') as FormArray | null;
  return hasStandard || (others?.length ?? 0) > 0 ? null : { atLeastOneService: true };
}

/** Two rows with the same name (ignoring case and spaces) are flagged on the later one. */
function uniqueOtherNamesValidator(array: AbstractControl): ValidationErrors | null {
  const seen = new Set<string>();
  let duplicate = false;
  for (const row of (array as FormArray<OtherServiceGroup>).controls) {
    const control = row.controls.serviceName;
    const name = control.value.trim().toLowerCase();
    const isDuplicate = name !== '' && seen.has(name);
    seen.add(name);
    duplicate ||= isDuplicate;

    const { duplicate: had, ...rest } = control.errors ?? {};
    if (isDuplicate && !had) control.setErrors({ ...rest, duplicate: true });
    else if (!isDuplicate && had) control.setErrors(Object.keys(rest).length ? rest : null);
  }
  return duplicate ? { duplicateOtherName: true } : null;
}

/** Add client (/clients/new) and Edit client (/clients/:id/edit). */
@Component({
  selector: 'app-client-form',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatFormFieldModule,
    MatInputModule,
    MatDatepickerModule,
    MatAutocompleteModule,
    MatButtonModule,
    MatIconModule,
    MatTooltipModule,
    MatProgressSpinnerModule,
    MatSelectModule,
    PageHeader,
  ],
  templateUrl: './client-form.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(window:beforeunload)': 'onBeforeUnload($event)' },
})
export class ClientForm implements OnInit, HasUnsavedChanges {
  /** Route parameter (absent on /clients/new). */
  readonly id = input<string>();

  /** Query parameter on /clients/new?fromInquiry=7: convert that inquiry into this client. */
  readonly fromInquiry = input<string>();

  private readonly clientApi = inject(ClientApiService);
  private readonly inquiryApi = inject(InquiryApiService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly services = SERVICE_TYPES;
  protected readonly minDate = MIN_EXPIRY_DATE;
  protected readonly maxDate = MAX_EXPIRY_DATE;
  protected readonly maxOtherServices = MAX_OTHER_SERVICES;
  protected readonly accountStatuses = ACCOUNT_STATUSES;

  protected readonly form = new FormGroup(
    {
      clientName: new FormControl('', {
        nonNullable: true,
        validators: [requiredTrimmedValidator, Validators.minLength(2), Validators.maxLength(200)],
      }),
      area: new FormControl('', { nonNullable: true, validators: [requiredTrimmedValidator, Validators.maxLength(100)] }),
      phoneNumber: new FormControl('', { nonNullable: true, validators: [requiredTrimmedValidator, indianMobileValidator] }),
      emailAddress: new FormControl('', {
        nonNullable: true,
        validators: [requiredTrimmedValidator, Validators.maxLength(256), emailValidator],
      }),
      gpcbId: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(50)] }),
      accountStatus: new FormControl<ClientAccountStatus>('Active', { nonNullable: true }),
      cteExpiryDate: new FormControl<Date | null>(null),
      ccaExpiryDate: new FormControl<Date | null>(null),
      cgwaExpiryDate: new FormControl<Date | null>(null),
      otherServices: new FormArray<OtherServiceGroup>([], { validators: uniqueOtherNamesValidator }),
    },
    { validators: atLeastOneServiceValidator },
  );

  protected readonly clientId = computed(() => {
    const value = Number(this.id());
    return Number.isInteger(value) && value > 0 ? value : null;
  });
  protected readonly isEdit = computed(() => this.id() !== undefined);

  protected readonly loading = signal(false);
  protected readonly notFound = signal(false);
  protected readonly saving = signal(false);
  protected readonly submitted = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly original = signal<Client | null>(null);

  /** The inquiry being converted (Add client opened with ?fromInquiry=). */
  protected readonly sourceInquiry = signal<Inquiry | null>(null);
  protected readonly isConversion = computed(() => !this.isEdit() && this.sourceInquiry() !== null);

  /** CTE / CCA / CGWA dates the party asked about in the inquiry, to flag on the date fields. */
  protected readonly requestedStandard = computed(() => {
    const services = this.sourceInquiry()?.services ?? [];
    return new Set<string>(services.filter((s) => s === 'CTE' || s === 'CCA' || s === 'CGWA'));
  });

  private readonly areas = signal<string[]>([]);
  private readonly values = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });

  protected get otherServices(): FormArray<OtherServiceGroup> {
    return this.form.controls.otherServices;
  }

  protected readonly areaOptions = computed(() => {
    const text = (this.values().area ?? '').trim().toLowerCase();
    return this.areas().filter((a) => a.toLowerCase().includes(text) && a.toLowerCase() !== text).slice(0, 50);
  });

  /** "Saved as +91 98765 43210" once the phone number is valid. */
  protected readonly phonePreview = computed(() => {
    const normalized = normalizeIndianMobile(this.values().phoneNumber);
    return normalized ? `Saved as ${formatIndianMobile(normalized)}` : '10-digit mobile; +91 or 0 prefix is fine';
  });

  /** Live "In 15 days" / "Expired 3 days ago" hint under each standard date. */
  protected readonly dateHints = computed(() => {
    const values = this.values();
    const hints: Partial<Record<DateFieldName, DateHint>> = {};
    for (const field of DATE_FIELDS) {
      const hint = toHint(values[field]);
      if (hint) hints[field] = hint;
    }
    return hints;
  });

  protected readonly accountStatusHint = computed(
    () => ACCOUNT_STATUSES.find((s) => s.status === this.values().accountStatus)?.hint ?? '',
  );

  /** The same hint for each other-service row, by index. */
  protected readonly otherHints = computed(() => (this.values().otherServices ?? []).map((o) => toHint(o?.expiryDate)));

  ngOnInit(): void {
    this.clientApi
      .getAreas()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((areas) => this.areas.set(areas));

    if (this.isEdit()) this.loadClient();
    else if (this.fromInquiry()) this.loadInquiry();
  }

  hasUnsavedChanges(): boolean {
    return this.form.dirty && !this.saving();
  }

  protected onBeforeUnload(event: BeforeUnloadEvent): void {
    if (this.hasUnsavedChanges()) event.preventDefault();
  }

  protected clearDate(field: DateFieldName): void {
    const control = this.form.controls[field];
    control.setValue(null);
    control.markAsDirty();
    control.markAsTouched();
  }

  protected addOtherService(): void {
    if (this.otherServices.length >= MAX_OTHER_SERVICES) return;
    this.otherServices.push(otherServiceGroup());
    this.form.markAsDirty();
    // Put the cursor in the new row's name box.
    setTimeout(() => {
      const inputs = this.host.nativeElement.querySelectorAll<HTMLInputElement>('input[data-other-name]');
      inputs.item(inputs.length - 1)?.focus();
    });
  }

  protected removeOtherService(index: number): void {
    this.otherServices.removeAt(index);
    this.form.markAsDirty();
  }

  protected clearOtherDate(index: number): void {
    const control = this.otherServices.at(index).controls.expiryDate;
    control.setValue(null);
    control.markAsDirty();
    control.markAsTouched();
  }

  protected showServiceError(): boolean {
    return (
      this.form.hasError('atLeastOneService') &&
      (this.submitted() || DATE_FIELDS.some((field) => this.form.controls[field].touched))
    );
  }

  protected errorFor(field: FieldName): string {
    const errors = this.form.controls[field].errors;
    if (!errors) return '';
    const label = LABELS[field];
    if (errors['server']) return errors['server'] as string;
    if (errors['required']) return `${label} is required.`;
    if (errors['minlength']) return `${label} must be at least ${errors['minlength'].requiredLength} characters.`;
    if (errors['maxlength']) return `${label} must be at most ${errors['maxlength'].requiredLength} characters.`;
    if (errors['indianMobile']) return 'Enter a valid 10-digit Indian mobile number (starting with 6, 7, 8 or 9).';
    if (errors['email']) return 'Enter a valid email address.';
    return dateError(errors) ?? `${label} is not valid.`;
  }

  protected otherErrorFor(index: number, field: OtherFieldName): string {
    const errors = this.otherServices.at(index).controls[field].errors;
    if (!errors) return '';
    if (errors['server']) return errors['server'] as string;
    if (field === 'serviceName') {
      if (errors['required']) return 'Enter the name of the service.';
      if (errors['maxlength']) return `Service name must be at most ${OTHER_NAME_MAX} characters.`;
      if (errors['duplicate']) return 'This service is already listed.';
      return 'Service name is not valid.';
    }
    return dateError(errors) ?? (errors['required'] ? 'Enter the valid upto date of this service.' : 'Date is not valid.');
  }

  protected save(): void {
    this.submitted.set(true);
    this.formError.set(null);

    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.focusFirstInvalid();
      return;
    }

    const v = this.form.getRawValue();
    const request: ClientSaveRequest = {
      clientName: v.clientName.trim(),
      area: v.area.trim(),
      phoneNumber: v.phoneNumber.trim(),
      emailAddress: v.emailAddress.trim(),
      gpcbId: v.gpcbId.trim() || null,
      accountStatus: v.accountStatus,
      cteExpiryDate: toApiDate(v.cteExpiryDate),
      ccaExpiryDate: toApiDate(v.ccaExpiryDate),
      cgwaExpiryDate: toApiDate(v.cgwaExpiryDate),
      otherServices: v.otherServices.map((o) => ({
        id: o.id,
        serviceName: o.serviceName.trim(),
        expiryDate: toApiDate(o.expiryDate),
      })),
    };

    const id = this.clientId();
    const inquiry = this.isConversion() ? this.sourceInquiry() : null;
    const call = id
      ? this.clientApi.updateClient(id, request)
      : inquiry
        ? this.inquiryApi.convertToClient(inquiry.id, request)
        : this.clientApi.createClient(request);

    this.saving.set(true);
    call
      .pipe(
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (response) => {
          this.form.markAsPristine();
          this.toast.success(response.message ?? 'Client saved.');
          void this.router.navigate(['/clients', response.data?.id ?? id]);
        },
        error: (error: unknown) => this.applyServerErrors(toApiError(error)),
      });
  }

  /**
   * Fills the form from the inquiry being converted: contact details, and one "other service" row (date still
   * to enter) for each requested service that is not CTE / CCA / CGWA, e.g. EPR or ETP.
   */
  private loadInquiry(): void {
    const id = Number(this.fromInquiry());
    if (!Number.isInteger(id) || id <= 0) return;

    this.loading.set(true);
    this.inquiryApi
      .getInquiry(id)
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (inquiry) => {
          if (inquiry.status === 'Converted') {
            this.formError.set(
              `${inquiry.inquiryNumber} is already converted to a client` +
                (inquiry.convertedClientName ? ` (${inquiry.convertedClientName}).` : '.') +
                ' Saving here adds a separate new client.',
            );
            return;
          }

          this.sourceInquiry.set(inquiry);
          this.otherServices.clear({ emitEvent: false });
          for (const name of otherServiceNames(inquiry)) {
            const row = otherServiceGroup();
            row.controls.serviceName.setValue(name);
            this.otherServices.push(row, { emitEvent: false });
          }
          this.form.reset({
            clientName: inquiry.clientName,
            area: inquiry.area,
            phoneNumber: inquiry.phoneNumber,
            emailAddress: inquiry.emailAddress ?? '',
            gpcbId: '',
            accountStatus: 'Active',
            cteExpiryDate: null,
            ccaExpiryDate: null,
            cgwaExpiryDate: null,
            otherServices: this.otherServices.getRawValue(),
          });
        },
        error: (error: unknown) => this.formError.set(`Could not load the inquiry: ${toApiError(error).message}`),
      });
  }

  private loadClient(): void {
    const id = this.clientId();
    if (!id) {
      this.notFound.set(true);
      return;
    }

    this.loading.set(true);
    this.clientApi
      .getClient(id)
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (client) => {
          this.original.set(client);
          this.otherServices.clear({ emitEvent: false });
          for (const service of client.otherServices ?? []) {
            this.otherServices.push(otherServiceGroup(service), { emitEvent: false });
          }
          this.form.reset({
            clientName: client.clientName,
            area: client.area,
            phoneNumber: client.phoneNumber,
            emailAddress: client.emailAddress,
            gpcbId: client.gpcbId ?? '',
            accountStatus: client.accountStatus ?? 'Active',
            cteExpiryDate: fromApiDate(client.cteExpiryDate),
            ccaExpiryDate: fromApiDate(client.ccaExpiryDate),
            cgwaExpiryDate: fromApiDate(client.cgwaExpiryDate),
            otherServices: this.otherServices.getRawValue(),
          });
        },
        error: (error: unknown) => {
          if (toApiError(error).status === 404) this.notFound.set(true);
          else this.formError.set(toApiError(error).message);
        },
      });
  }

  /** Puts the API's field errors on the matching inputs; anything else goes in the banner. */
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

    // The "at least one service" rule is reported against all three date fields.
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

/** Inquiry services that become "other service" rows on the client ("Other" uses the details the party gave). */
function otherServiceNames(inquiry: Inquiry): string[] {
  const standard: InquiryServiceType[] = ['CTE', 'CCA', 'CGWA'];
  return inquiry.services
    .filter((s) => !standard.includes(s))
    .map((s) => (s === 'Other' ? (inquiry.otherServiceDetails ?? '').trim().slice(0, OTHER_NAME_MAX) : inquiryServiceLabel(s)))
    .filter((name, index, all) => name !== '' && all.indexOf(name) === index)
    .slice(0, MAX_OTHER_SERVICES);
}

function toHint(date: Date | null | undefined): DateHint | null {
  if (!(date instanceof Date) || Number.isNaN(date.getTime())) return null;
  const days = daysBetween(new Date(), date);
  return { text: describeDays(days), status: statusForDays(days) };
}

function dateError(errors: ValidationErrors): string | null {
  if (errors['matDatepickerParse']) return 'Enter the date as DD-MM-YYYY.';
  if (errors['matDatepickerMin'] || errors['matDatepickerMax']) return 'Date must be between 01-01-2000 and 31-12-2099.';
  return null;
}

/** "OtherServices[1].ServiceName" (API) → "otherServices.1.serviceName" (form path). */
export function toControlPath(key: string): string {
  return key
    .replace(/\[(\d+)\]/g, '.$1')
    .split('.')
    .map((part) => part.charAt(0).toLowerCase() + part.slice(1))
    .join('.');
}
