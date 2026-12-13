import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { LowerCasePipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { catchError, filter, finalize, of, switchMap, tap } from 'rxjs';
import { ToastService } from '../../../core/services/toast.service';
import { toApiError } from '../../../core/utils/api-utils';
import {
  Client,
  OTHER_SERVICE,
  SERVICE_TYPES,
  ServiceExpiry,
  ServiceTypeInfo,
  serviceLabel,
} from '../../../models/client.models';
import { ClientPush, PLATFORM_ICONS } from '../../../models/device.models';
import { ClientApiService } from '../../../services/client-api.service';
import { DeviceApiService } from '../../../services/device-api.service';
import { ConfirmDialogService } from '../../../shared/components/confirm-dialog';
import { PageHeader } from '../../../shared/components/page-header';
import { StatusBadge } from '../../../shared/components/status-badge';
import { DaysLeftPipe, DmyDatePipe, IndianPhonePipe, TimestampPipe } from '../../../shared/pipes/display.pipes';

interface ServiceRow {
  info: ServiceTypeInfo;
  expiry: ServiceExpiry | undefined;
}

/** Client details (/clients/:id) with the status of each service. */
@Component({
  selector: 'app-client-detail',
  imports: [
    RouterLink,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    PageHeader,
    StatusBadge,
    DmyDatePipe,
    DaysLeftPipe,
    IndianPhonePipe,
    TimestampPipe,
    LowerCasePipe,
  ],
  templateUrl: './client-detail.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ClientDetail {
  /** Route parameter. */
  readonly id = input.required<string>();

  private readonly clientApi = inject(ClientApiService);
  private readonly deviceApi = inject(DeviceApiService);
  private readonly confirmDialog = inject(ConfirmDialogService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly client = signal<Client | null>(null);
  protected readonly loading = signal(true);
  protected readonly notFound = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly deleting = signal(false);

  /** The client's push sign-up link and the devices they turned on. */
  protected readonly push = signal<ClientPush | null>(null);
  protected readonly sendingTest = signal(false);
  protected readonly sendingReminder = signal(false);

  /** How the manual reminder reaches the client, e.g. "by email and on 2 phones". */
  protected readonly reminderChannels = computed(() => {
    const client = this.client();
    const phones = this.push()?.devices.length ?? 0;
    const parts: string[] = [];
    if (client?.emailAddress) parts.push(`by email to ${client.emailAddress}`);
    if (phones > 0) parts.push(phones === 1 ? 'on their phone' : `on their ${phones} phones`);
    return parts.join(' and ');
  });

  /** "One email", "One phone notification" or "One email and one phone notification, each". */
  private reminderDetail(): string {
    const email = !!this.client()?.emailAddress;
    const phones = (this.push()?.devices.length ?? 0) > 0;
    if (email && phones) return 'One email and one phone notification, each';
    return phones ? 'One phone notification' : 'One email';
  }

  /** Services the reminder email would mention: expiring soon or expired. */
  protected readonly servicesToRemind = computed(() =>
    (this.client()?.services ?? []).filter((s) => s.status !== 'Active'),
  );
  protected readonly platformIcons = PLATFORM_ICONS;

  /** Opens the admin's mail app with the sign-up link ready to send to the client. */
  protected readonly mailtoLink = computed(() => {
    const client = this.client();
    const push = this.push();
    if (!client || !push) return '';
    const subject = 'Get renewal reminders on your phone';
    const body =
      `Dear ${client.clientName},\n\n` +
      'To get a notification on your phone before your services expire, ' +
      `open this link on your phone and tap "Turn on reminders":\n\n${push.signUpLink}\n\nRegards`;
    return `mailto:${client.emailAddress}?subject=${encodeURIComponent(subject)}&body=${encodeURIComponent(body)}`;
  });

  protected readonly serviceRows = computed<ServiceRow[]>(() => {
    const client = this.client();
    const rows: ServiceRow[] = SERVICE_TYPES.map((info) => ({
      info,
      expiry: client?.services.find((s) => s.serviceType === info.type),
    }));
    // Then each of the client's other services, under its own name.
    for (const other of client?.otherServices ?? []) {
      rows.push({
        info: { ...OTHER_SERVICE, name: other.serviceName },
        expiry: client?.services.find((s) => s.otherServiceId === other.id),
      });
    }
    return rows;
  });

  constructor() {
    // Reload when the route moves straight to another client (the component is reused).
    effect(() => {
      this.id();
      untracked(() => this.load());
    });
  }

  protected load(): void {
    const id = Number(this.id());
    if (!Number.isInteger(id) || id <= 0) {
      this.loading.set(false);
      this.notFound.set(true);
      return;
    }

    this.loading.set(true);
    this.error.set(null);
    this.clientApi
      .getClient(id)
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (client) => {
          this.client.set(client);
          this.loadPush(client.id);
        },
        error: (error: unknown) => {
          const info = toApiError(error);
          if (info.status === 404) this.notFound.set(true);
          else this.error.set(info.message);
        },
      });
  }

  private loadPush(clientId: number): void {
    this.deviceApi
      .getClientPush(clientId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({ next: (push) => this.push.set(push), error: () => this.push.set(null) });
  }

  protected async copyLink(): Promise<void> {
    const link = this.push()?.signUpLink;
    if (!link) return;
    try {
      await navigator.clipboard.writeText(link);
      this.toast.success('Link copied. Send it to the client by WhatsApp, SMS or email.');
    } catch {
      this.toast.error('Could not copy. Select the link and copy it manually.');
    }
  }

  protected sendReminder(): void {
    const client = this.client();
    if (!client) return;
    const services = this.servicesToRemind().map(serviceLabel).join(', ');

    this.confirmDialog
      .confirm({
        title: 'Send reminder?',
        message: `Remind ${client.clientName} ${this.reminderChannels()} now about: ${services}.`,
        detail:
          this.reminderDetail() +
          ' listing every service that is expiring soon or expired. The automatic reminders still go out as scheduled.',
        confirmText: 'Send reminder',
      })
      .pipe(
        filter(Boolean),
        tap(() => this.sendingReminder.set(true)),
        switchMap(() =>
          this.clientApi.sendReminder(client.id).pipe(
            finalize(() => this.sendingReminder.set(false)),
            catchError(() => of(null)), // the error toast is shown by the HTTP interceptor
          ),
        ),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((response) => {
        if (!response) return;
        const logs = response.data ?? [];
        const allSent = logs.length > 0 && logs.every((l) => l.deliveryStatus === 'Sent');
        if (allSent) this.toast.success(response.message ?? 'Reminder sent.');
        else this.toast.error(response.message ?? 'The reminder could not be sent.');
        this.loadPush(client.id); // a phone the push service rejected is no longer listed
      });
  }

  protected sendTest(): void {
    const client = this.client();
    if (!client) return;
    this.sendingTest.set(true);
    this.deviceApi
      .sendClientTestPush(client.id)
      .pipe(
        finalize(() => this.sendingTest.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({ next: (response) => this.toast.success(response.message ?? 'Test notification sent.'), error: () => undefined });
  }

  protected deleteClient(): void {
    const client = this.client();
    if (!client) return;

    this.confirmDialog
      .confirm({
        title: 'Delete client?',
        message: `Delete "${client.clientName}"? They will no longer appear in lists, reports or reminders.`,
        detail: 'Their notification history is kept for your records.',
        confirmText: 'Delete',
        danger: true,
      })
      .pipe(
        filter(Boolean),
        tap(() => this.deleting.set(true)),
        switchMap(() => this.clientApi.deleteClient(client.id).pipe(catchError(() => of(null)))),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((message) => {
        this.deleting.set(false);
        if (message === null) return;
        this.toast.success(message);
        void this.router.navigate(['/clients']);
      });
  }
}
