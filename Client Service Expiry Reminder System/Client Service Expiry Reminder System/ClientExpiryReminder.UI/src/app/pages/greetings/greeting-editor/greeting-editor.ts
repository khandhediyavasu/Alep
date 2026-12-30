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
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatTooltipModule } from '@angular/material/tooltip';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { Router, RouterLink } from '@angular/router';
import { catchError, debounceTime, EMPTY, filter, finalize, of, startWith, Subject, switchMap, tap, timer } from 'rxjs';
import { COMPANY } from '../../../core/company';
import { ToastService } from '../../../core/services/toast.service';
import { ApiErrorInfo, toApiError } from '../../../core/utils/api-utils';
import { formatApiDate, fromApiDate, MAX_EXPIRY_DATE, MIN_EXPIRY_DATE, toApiDate } from '../../../core/utils/date-utils';
import { TextFormat, toggleFormat } from '../../../core/utils/text-format';
import { HasUnsavedChanges } from '../../../guards/unsaved-changes.guard';
import {
  Greeting,
  GREETING_THEMES,
  GreetingRecipient,
  GreetingSaveRequest,
  GreetingTheme,
} from '../../../models/greeting.models';
import { GreetingApiService } from '../../../services/greeting-api.service';
import { ConfirmDialogService } from '../../../shared/components/confirm-dialog';
import { PageHeader } from '../../../shared/components/page-header';
import { TimestampPipe } from '../../../shared/pipes/display.pipes';
import { emailValidator, requiredTrimmedValidator } from '../../../shared/validators/app-validators';

type FieldName = 'name' | 'subject' | 'heading' | 'message' | 'greetingDate';

const LABELS: Record<FieldName, string> = {
  name: 'Name',
  subject: 'Subject',
  heading: 'Heading',
  message: 'Message',
  greetingDate: 'Date',
};

/** A starting text that suits any festival. */
const DEFAULT_MESSAGE = `Dear {client},

Warm wishes to you, your team and your families on this special occasion. May it bring you happiness, good health and success.

Thank you for your continued trust in us.

Warm regards,
${COMPANY.name}`;

/** Buttons above the message. */
const FORMATS: readonly { format: TextFormat; label: string; icon: string; shortcut?: string }[] = [
  { format: 'bold', label: 'Bold', icon: 'format_bold', shortcut: 'B' },
  { format: 'italic', label: 'Italic', icon: 'format_italic', shortcut: 'I' },
  { format: 'underline', label: 'Underline', icon: 'format_underlined', shortcut: 'U' },
  { format: 'strike', label: 'Strikethrough', icon: 'strikethrough_s' },
  { format: 'bullets', label: 'Bulleted list', icon: 'format_list_bulleted' },
  { format: 'numbers', label: 'Numbered list', icon: 'format_list_numbered' },
];

const MESSAGE_MAX_LENGTH = 4000;

/** Tells a client and an inquiry with the same id apart. */
const keyOf = (r: GreetingRecipient): string => (r.clientId !== null ? `client-${r.clientId}` : `inquiry-${r.inquiryId}`);

/** How often the recipient list is refreshed while emails are going out. */
const POLL_MS = 3000;

/** New greeting (/greetings/new) and one greeting (/greetings/:id): write, preview and send. */
@Component({
  selector: 'app-greeting-editor',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatCheckboxModule,
    MatDatepickerModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressSpinnerModule,
    MatSelectModule,
    MatSlideToggleModule,
    MatTooltipModule,
    PageHeader,
    TimestampPipe,
  ],
  templateUrl: './greeting-editor.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(window:beforeunload)': 'onBeforeUnload($event)' },
})
export class GreetingEditor implements OnInit, HasUnsavedChanges {
  /** Route parameter (absent on /greetings/new). */
  readonly id = input<string>();

  private readonly api = inject(GreetingApiService);
  private readonly confirmDialog = inject(ConfirmDialogService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);
  private readonly sanitizer = inject(DomSanitizer);
  private readonly destroyRef = inject(DestroyRef);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly themes = GREETING_THEMES;
  protected readonly formats = FORMATS;
  protected readonly keyOf = keyOf;
  protected readonly minDate = MIN_EXPIRY_DATE;
  protected readonly maxDate = MAX_EXPIRY_DATE;

  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [requiredTrimmedValidator, Validators.maxLength(100)] }),
    subject: new FormControl('', { nonNullable: true, validators: [requiredTrimmedValidator, Validators.maxLength(200)] }),
    heading: new FormControl('', { nonNullable: true, validators: [requiredTrimmedValidator, Validators.maxLength(150)] }),
    message: new FormControl(DEFAULT_MESSAGE, {
      nonNullable: true,
      validators: [requiredTrimmedValidator, Validators.maxLength(MESSAGE_MAX_LENGTH)],
    }),
    theme: new FormControl<GreetingTheme>('Festival', { nonNullable: true }),
    greetingDate: new FormControl<Date | null>(null),
    repeatsYearly: new FormControl(false, { nonNullable: true }),
    autoSend: new FormControl(false, { nonNullable: true }),
  });
  protected readonly testAddress = new FormControl('', { nonNullable: true, validators: [Validators.required, emailValidator] });

  protected readonly greetingId = computed(() => {
    const value = Number(this.id());
    return Number.isInteger(value) && value > 0 ? value : null;
  });
  protected readonly isEdit = computed(() => this.id() !== undefined);

  protected readonly greeting = signal<Greeting | null>(null);
  protected readonly loading = signal(false);
  protected readonly notFound = signal(false);
  protected readonly saving = signal(false);
  protected readonly deleting = signal(false);
  protected readonly formError = signal<string | null>(null);

  protected readonly previewSubject = signal('');
  protected readonly previewHtml = signal<SafeHtml | null>(null);

  protected readonly recipients = signal<GreetingRecipient[]>([]);
  protected readonly recipientsError = signal<string | null>(null);
  protected readonly selected = signal<ReadonlySet<string>>(new Set());
  protected readonly queueing = signal(false);
  protected readonly testing = signal(false);
  private readonly refreshRecipients$ = new Subject<void>();

  protected readonly values = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });
  protected readonly counts = computed(() => {
    const rows = this.recipients();
    const count = (status: GreetingRecipient['status']) => rows.filter((r) => r.status === status).length;
    return { sent: count('Sent'), failed: count('Failed'), waiting: count('Pending') };
  });
  protected readonly selectable = computed(() => this.recipients().filter((r) => r.status !== 'Pending'));
  protected readonly allSelected = computed(
    () => this.selectable().length > 0 && this.selectable().every((r) => this.selected().has(keyOf(r))),
  );

  ngOnInit(): void {
    this.form.valueChanges
      .pipe(
        startWith(null),
        debounceTime(400),
        filter(() => this.form.controls.subject.valid && this.form.controls.heading.valid && this.form.controls.message.valid),
        // A preview that fails (e.g. an unknown {word}) keeps the last good one; Save explains what is wrong.
        switchMap(() => this.api.preview(this.previewRequest()).pipe(catchError(() => EMPTY))),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((preview) => {
        this.previewSubject.set(preview.subject);
        // The API encodes everything typed, and the iframe is sandboxed without allow-scripts. (allow-same-origin: for the logo.)
        this.previewHtml.set(
          this.sanitizer.bypassSecurityTrustHtml(
            preview.html.replace('cid:company-logo', new URL(COMPANY.logo, location.origin).href),
          ),
        );
      });

    this.refreshRecipients$
      .pipe(
        switchMap(() =>
          this.api.getRecipients(this.greetingId()!).pipe(
            tap(() => this.recipientsError.set(null)),
            catchError((error: unknown) => {
              this.recipientsError.set(toApiError(error).message);
              return EMPTY;
            }),
          ),
        ),
        tap((rows) => this.setRecipients(rows)),
        // Keep refreshing until every email has gone out.
        switchMap((rows) => (rows.some((r) => r.status === 'Pending') ? timer(POLL_MS) : EMPTY)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe(() => this.refreshRecipients$.next());

    if (this.isEdit()) this.load();
  }

  hasUnsavedChanges(): boolean {
    return this.form.dirty && !this.saving();
  }

  protected onBeforeUnload(event: BeforeUnloadEvent): void {
    if (this.hasUnsavedChanges()) event.preventDefault();
  }

  protected errorFor(field: FieldName): string {
    const errors = this.form.controls[field].errors;
    if (!errors) return '';
    if (errors['server']) return errors['server'] as string;
    if (errors['required']) return `${LABELS[field]} is required.`;
    if (errors['maxlength']) return `${LABELS[field]} must be at most ${errors['maxlength'].requiredLength} characters.`;
    if (errors['matDatepickerParse']) return 'Enter the date as DD-MM-YYYY.';
    if (errors['matDatepickerMin'] || errors['matDatepickerMax']) return 'Date must be between 01-01-2000 and 31-12-2099.';
    return `${LABELS[field]} is not valid.`;
  }

  // ----- Formatting -----

  protected onMessageKey(event: KeyboardEvent, box: HTMLTextAreaElement): void {
    if (!(event.ctrlKey || event.metaKey) || event.altKey || event.shiftKey) return;
    const match = FORMATS.find((f) => f.shortcut === event.key.toUpperCase());
    if (!match) return;
    event.preventDefault();
    this.format(box, match.format);
  }

  /** Turns a format on or off for the selected text of the message. */
  protected format(box: HTMLTextAreaElement, format: TextFormat): void {
    const edit = toggleFormat(box.value, box.selectionStart, box.selectionEnd, format);
    if (box.value.length - (edit.to - edit.from) + edit.text.length > MESSAGE_MAX_LENGTH) {
      this.toast.info(`The message is too long to add formatting (${MESSAGE_MAX_LENGTH} characters at most).`);
      return;
    }

    box.focus();
    box.setSelectionRange(edit.from, edit.to);
    // execCommand is old, but the only way to change the text that keeps Ctrl+Z working.
    if (!document.execCommand?.('insertText', false, edit.text)) {
      box.setRangeText(edit.text);
      box.dispatchEvent(new Event('input', { bubbles: true }));
    }
    box.setSelectionRange(edit.selectFrom, edit.selectTo);
  }

  // ----- Save / delete -----

  protected save(): void {
    this.formError.set(null);
    if (this.form.controls.autoSend.value && !this.form.controls.greetingDate.value && this.form.controls.greetingDate.valid) {
      this.form.controls.greetingDate.setErrors({ server: 'Choose the date to send it on.' });
    }
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.focusFirstInvalid();
      return;
    }

    const request = this.request();
    const before = this.greeting();
    const autoChanged =
      request.autoSend &&
      (!before?.autoSend || before.greetingDate !== request.greetingDate || before.repeatsYearly !== request.repeatsYearly);
    const confirmed = autoChanged
      ? this.confirmDialog.confirm({
          title: 'Send this greeting automatically?',
          message:
            `It will be emailed to every active client and open inquiry on ${formatApiDate(request.greetingDate)}` +
            `${request.repeatsYearly ? ' and every year after' : ''}, at the daily reminder time.`,
          detail:
            request.greetingDate === toApiDate(new Date())
              ? 'That is today: if the reminder time has passed, it goes out within a minute.'
              : 'Anyone who already got it in the last 60 days is left out.',
          confirmText: 'Save and schedule',
        })
      : of(true);

    const id = this.greetingId();
    confirmed
      .pipe(
        filter(Boolean),
        tap(() => this.saving.set(true)),
        switchMap(() => (id ? this.api.updateGreeting(id, request) : this.api.createGreeting(request))),
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (response) => {
          this.form.markAsPristine();
          this.toast.success(response.message ?? 'Greeting saved.');
          if (!id) void this.router.navigate(['/greetings', response.data!.id], { replaceUrl: true });
          else this.setGreeting(response.data!);
        },
        error: (error: unknown) => this.applyServerErrors(toApiError(error)),
      });
  }

  protected deleteGreeting(): void {
    const greeting = this.greeting();
    if (!greeting) return;
    this.confirmDialog
      .confirm({
        title: 'Delete greeting?',
        message: `Delete "${greeting.name}"?`,
        detail: 'Emails already sent stay in Notification History.',
        confirmText: 'Delete',
        danger: true,
      })
      .pipe(
        filter(Boolean),
        tap(() => this.deleting.set(true)),
        switchMap(() => this.api.deleteGreeting(greeting.id).pipe(catchError(() => of(null)))),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((message) => {
        this.deleting.set(false);
        if (message === null) return; // error toast already shown
        this.form.markAsPristine();
        this.toast.success(message);
        void this.router.navigate(['/greetings']);
      });
  }

  // ----- Sending -----

  protected toggle(key: string, checked: boolean): void {
    const next = new Set(this.selected());
    if (checked) next.add(key);
    else next.delete(key);
    this.selected.set(next);
  }

  protected toggleAll(checked: boolean): void {
    this.selected.set(new Set(checked ? this.selectable().map(keyOf) : []));
  }

  protected reloadRecipients(): void {
    this.refreshRecipients$.next();
  }

  protected send(): void {
    const greeting = this.greeting();
    const chosen = this.recipients().filter((r) => this.selected().has(keyOf(r)));
    if (!greeting || !chosen.length) return;

    const again = chosen.filter((r) => r.status === 'Sent').length;
    this.confirmDialog
      .confirm({
        title: `Send "${greeting.name}" now?`,
        message: `This emails ${chosen.length === 1 ? chosen[0].name : `${chosen.length} people`}. It cannot be undone.`,
        detail: again ? `${again} of them already got this greeting and will get it again.` : undefined,
        confirmText: 'Send now',
      })
      .pipe(
        filter(Boolean),
        tap(() => this.queueing.set(true)),
        switchMap(() =>
          this.api
            .send(
              greeting.id,
              chosen.flatMap((r) => r.clientId ?? []),
              chosen.flatMap((r) => r.inquiryId ?? []),
            )
            .pipe(catchError(() => of(null))),
        ),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((response) => {
        this.queueing.set(false);
        if (response?.data?.testMode) this.toast.info(response.message ?? 'Saved, not delivered.');
        else if (response) this.toast.success(response.message ?? 'Sending.');
        this.selected.set(new Set());
        this.refreshRecipients$.next();
      });
  }

  protected sendTest(): void {
    const greeting = this.greeting();
    if (!greeting) return;
    if (this.testAddress.invalid) {
      this.testAddress.markAsTouched();
      return;
    }
    this.testing.set(true);
    this.api
      .sendTest(greeting.id, this.testAddress.value.trim())
      .pipe(
        finalize(() => this.testing.set(false)),
        catchError(() => EMPTY), // error toast already shown
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((message) => this.toast.success(message));
  }

  // ----- Helpers -----

  private load(): void {
    const id = this.greetingId();
    if (!id) {
      this.notFound.set(true);
      return;
    }
    this.loading.set(true);
    this.api
      .getGreeting(id)
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (greeting) => {
          this.setGreeting(greeting);
          this.refreshRecipients$.next();
        },
        error: (error: unknown) => {
          const info = toApiError(error);
          if (info.status === 404) this.notFound.set(true);
          else this.formError.set(info.message);
        },
      });
  }

  private setGreeting(greeting: Greeting): void {
    this.greeting.set(greeting);
    this.form.reset({
      name: greeting.name,
      subject: greeting.subject,
      heading: greeting.heading,
      message: greeting.message,
      theme: greeting.theme,
      greetingDate: fromApiDate(greeting.greetingDate),
      repeatsYearly: greeting.repeatsYearly,
      autoSend: greeting.autoSend,
    });
  }

  /** First load: tick everyone who has not had it yet (once per email address). Later refreshes keep the user's choice. */
  private setRecipients(rows: GreetingRecipient[]): void {
    const first = this.recipients().length === 0;
    this.recipients.set(rows);
    if (first) {
      this.selected.set(new Set(rows.filter((r) => !r.sameEmailAs && (r.status === null || r.status === 'Failed')).map(keyOf)));
    }
  }

  private request(): GreetingSaveRequest {
    const v = this.form.getRawValue();
    return {
      name: v.name.trim(),
      subject: v.subject.trim(),
      heading: v.heading.trim(),
      message: v.message.trim(),
      theme: v.theme,
      greetingDate: toApiDate(v.greetingDate),
      repeatsYearly: v.repeatsYearly && !!v.greetingDate,
      autoSend: v.autoSend,
    };
  }

  /** The preview only needs the wording: a missing name or date must not stop it. */
  private previewRequest(): GreetingSaveRequest {
    const request = this.request();
    return { ...request, name: request.name || 'Preview', autoSend: false };
  }

  private applyServerErrors(error: ApiErrorInfo): void {
    if (error.status === 404) {
      this.notFound.set(true);
      return;
    }
    const unmatched: string[] = [];
    for (const [key, messages] of Object.entries(error.fieldErrors)) {
      const control = this.form.get(key);
      if (control && messages.length) {
        control.setErrors({ ...control.errors, server: messages[0] });
        control.markAsTouched();
      } else unmatched.push(...messages);
    }
    this.formError.set(unmatched.length ? unmatched.join(' ') : Object.keys(error.fieldErrors).length ? null : error.message);
    this.focusFirstInvalid();
  }

  private focusFirstInvalid(): void {
    setTimeout(() =>
      this.host.nativeElement.querySelector<HTMLElement>('form input.ng-invalid, form textarea.ng-invalid')?.focus(),
    );
  }
}
