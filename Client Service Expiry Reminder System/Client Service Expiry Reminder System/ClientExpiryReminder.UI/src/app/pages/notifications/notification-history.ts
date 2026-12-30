import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ActivatedRoute, ParamMap, Router, RouterLink } from '@angular/router';
import { catchError, debounceTime, filter, finalize, map, of, Subject, switchMap, tap } from 'rxjs';
import { ToastService } from '../../core/services/toast.service';
import { ViewportService } from '../../core/services/viewport.service';
import { toApiError } from '../../core/utils/api-utils';
import { MAX_EXPIRY_DATE, MIN_EXPIRY_DATE, toApiDate } from '../../core/utils/date-utils';
import { compactParams, paramsKey, readDate, readInt, readOption, readText } from '../../core/utils/url-state';
import { PAGE_SIZE_OPTIONS } from '../../models/api.models';
import { ALL_SERVICE_TYPES, ServiceType } from '../../models/client.models';
import {
  CHANNELS,
  channelIcon,
  channelLabel,
  DELIVERY_STATUSES,
  DeliveryStatus,
  describeInterval,
  NotificationChannel,
  NotificationHistoryQuery,
  NotificationLog,
} from '../../models/notification.models';
import { NotificationApiService } from '../../services/notification-api.service';
import { ConfirmDialogService } from '../../shared/components/confirm-dialog';
import { PageHeader } from '../../shared/components/page-header';
import { DmyDatePipe, TimestampPipe } from '../../shared/pipes/display.pipes';

type StatusFilter = DeliveryStatus | 'All';
const DEFAULT_PAGE_SIZE = 25;

/** /notifications: every reminder and test notification, newest first, with retry for failures. */
@Component({
  selector: 'app-notification-history',
  imports: [
    NgTemplateOutlet,
    ReactiveFormsModule,
    RouterLink,
    MatTableModule,
    MatPaginatorModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatDatepickerModule,
    MatButtonModule,
    MatButtonToggleModule,
    MatIconModule,
    MatTooltipModule,
    MatProgressSpinnerModule,
    PageHeader,
    DmyDatePipe,
    TimestampPipe,
  ],
  templateUrl: './notification-history.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NotificationHistory implements OnInit {
  private readonly api = inject(NotificationApiService);
  private readonly toast = inject(ToastService);
  private readonly confirm = inject(ConfirmDialogService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly viewport = inject(ViewportService);

  protected readonly serviceTypes = ALL_SERVICE_TYPES;
  protected readonly channels = CHANNELS;
  protected readonly statuses = DELIVERY_STATUSES;
  protected readonly pageSizeOptions = PAGE_SIZE_OPTIONS;
  protected readonly minDate = MIN_EXPIRY_DATE;
  protected readonly maxDate = MAX_EXPIRY_DATE;
  protected readonly describeInterval = describeInterval;
  protected readonly channelLabel = channelLabel;
  protected readonly channelIcon = channelIcon;

  protected readonly filters = new FormGroup({
    status: new FormControl<StatusFilter>('All', { nonNullable: true }),
    clientName: new FormControl('', { nonNullable: true }),
    serviceType: new FormControl<ServiceType | null>(null),
    channel: new FormControl<NotificationChannel | null>(null),
    fromDate: new FormControl<Date | null>(null),
    toDate: new FormControl<Date | null>(null),
  });

  /** Set by a link from a client's page (?clientId=…); cleared by Reset. */
  protected readonly clientId = signal<number | null>(null);
  protected readonly rows = signal<NotificationLog[]>([]);
  protected readonly total = signal(0);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly pageIndex = signal(0);
  protected readonly pageSize = signal(DEFAULT_PAGE_SIZE);
  protected readonly filtersOpen = signal(true);
  protected readonly retrying = signal<number | null>(null);
  protected readonly running = signal(false);

  protected readonly columns = computed(() =>
    this.viewport.isPhone()
      ? ['client', 'deliveryStatus']
      : ['createdAt', 'client', 'reminder', 'deliveryStatus', 'actions'],
  );

  private readonly load$ = new Subject<void>();
  private lastUrlKey: string | null = null;

  ngOnInit(): void {
    if (this.viewport.isPhone()) this.filtersOpen.set(false);

    this.load$
      .pipe(
        map(() => this.buildQuery()),
        tap((query) => {
          this.loading.set(true);
          this.error.set(null);
          this.writeUrl(query);
        }),
        switchMap((query) =>
          this.api.getHistory(query).pipe(
            catchError((error: unknown) => {
              this.error.set(toApiError(error).message);
              return of(null);
            }),
          ),
        ),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((result) => {
        this.loading.set(false);
        this.rows.set(result?.items ?? []);
        this.total.set(result?.totalCount ?? 0);
      });

    this.filters.valueChanges.pipe(debounceTime(350), takeUntilDestroyed(this.destroyRef)).subscribe(() => {
      if (this.filters.invalid) return;
      this.pageIndex.set(0);
      this.load$.next();
    });

    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      if (paramsKey(params) === this.lastUrlKey) return;
      this.restore(params);
      this.load$.next();
    });
  }

  protected refresh(): void {
    this.load$.next();
  }

  protected onPage(event: PageEvent): void {
    this.pageIndex.set(event.pageIndex);
    this.pageSize.set(event.pageSize);
    this.load$.next();
  }

  protected resetFilters(): void {
    this.clientId.set(null);
    this.filters.reset({ status: 'All' }, { emitEvent: false });
    this.pageIndex.set(0);
    this.load$.next();
  }

  protected toggleFilters(): void {
    this.filtersOpen.update((open) => !open);
  }

  protected retry(row: NotificationLog): void {
    this.retrying.set(row.id);
    this.api
      .retry(row.id)
      .pipe(
        finalize(() => this.retrying.set(null)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (response) => {
          if (response.data?.deliveryStatus === 'Sent') this.toast.success(response.message ?? 'Reminder sent.');
          else this.toast.error(response.message ?? 'Retry failed.');
          this.load$.next();
        },
        error: () => this.load$.next(), // the error toast is shown by the interceptor
      });
  }

  protected runNow(): void {
    this.confirm
      .confirm({
        title: 'Send due reminders now?',
        message: 'This checks every client service now and sends any reminder that is due today.',
        detail:
          'Reminders already sent are never sent again, so this is safe to repeat. The daily run at the scheduled time still happens.',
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
          const result = response.data;
          const skipped = result?.channelsSkipped.length ? ` Not used: ${result.channelsSkipped.join('; ')}.` : '';
          const message = (response.message ?? 'Done.') + skipped;
          if (result && result.failed > 0) this.toast.error(message);
          else this.toast.success(message);
          this.pageIndex.set(0);
          this.load$.next();
        },
      });
  }

  protected serviceName(type: ServiceType | null): string {
    return ALL_SERVICE_TYPES.find((s) => s.type === type)?.name ?? '';
  }

  private buildQuery(): NotificationHistoryQuery {
    const f = this.filters.getRawValue();
    return {
      status: f.status === 'All' ? null : f.status,
      clientId: this.clientId(),
      clientName: f.clientName.trim() || null,
      serviceType: f.serviceType,
      channel: f.channel,
      fromDate: toApiDate(f.fromDate),
      toDate: toApiDate(f.toDate),
      page: this.pageIndex() + 1,
      pageSize: this.pageSize(),
    };
  }

  private restore(params: ParamMap): void {
    const clientId = readInt(params, 'clientId', 0, 0, 2_147_483_647);
    this.clientId.set(clientId > 0 ? clientId : null);
    this.filters.reset(
      {
        status: readOption(params, 'status', DELIVERY_STATUSES.map((s) => s.status)) ?? 'All',
        clientName: readText(params, 'clientName'),
        serviceType: readOption(params, 'serviceType', ALL_SERVICE_TYPES.map((s) => s.type)),
        channel: readOption(params, 'channel', CHANNELS.map((c) => c.channel)),
        fromDate: readDate(params, 'fromDate'),
        toDate: readDate(params, 'toDate'),
      },
      { emitEvent: false },
    );
    this.pageIndex.set(readInt(params, 'page', 1, 1, 100_000) - 1);
    this.pageSize.set(readInt(params, 'pageSize', DEFAULT_PAGE_SIZE, 1, 100));
  }

  private writeUrl(query: NotificationHistoryQuery): void {
    const queryParams = compactParams(
      {
        status: query.status,
        clientId: query.clientId,
        clientName: query.clientName,
        serviceType: query.serviceType,
        channel: query.channel,
        fromDate: query.fromDate,
        toDate: query.toDate,
        page: query.page,
        pageSize: query.pageSize,
      },
      { page: 1, pageSize: DEFAULT_PAGE_SIZE },
    );
    this.lastUrlKey = paramsKey(queryParams);
    void this.router.navigate([], { relativeTo: this.route, queryParams, replaceUrl: true });
  }
}
