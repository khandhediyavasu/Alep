import { ChangeDetectionStrategy, Component, computed, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { MatSortModule, Sort } from '@angular/material/sort';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ActivatedRoute, ParamMap, Router, RouterLink } from '@angular/router';
import { catchError, debounceTime, filter, map, of, Subject, switchMap, tap } from 'rxjs';
import { ToastService } from '../../../core/services/toast.service';
import { ViewportService } from '../../../core/services/viewport.service';
import { toApiError } from '../../../core/utils/api-utils';
import { MAX_EXPIRY_DATE, MIN_EXPIRY_DATE, toApiDate } from '../../../core/utils/date-utils';
import { compactParams, paramsKey, readDate, readInt, readOption, readText } from '../../../core/utils/url-state';
import { PAGE_SIZE_OPTIONS, SortDirection } from '../../../models/api.models';
import {
  Inquiry,
  INQUIRY_SERVICES,
  INQUIRY_SOURCES,
  INQUIRY_STATUSES,
  InquiryQuery,
  inquiryServiceLabel,
  InquiryServiceType,
  InquirySortBy,
  InquirySource,
  InquiryStatus,
  InquirySummary,
  isOpenInquiry,
} from '../../../models/inquiry.models';
import { InquiryApiService } from '../../../services/inquiry-api.service';
import { ConfirmDialogService } from '../../../shared/components/confirm-dialog';
import { PageHeader } from '../../../shared/components/page-header';
import { DmyDatePipe, IndianPhonePipe, InrPipe } from '../../../shared/pipes/display.pipes';

/** 'Open' = every status still to be won or lost. */
type StatusFilter = InquiryStatus | 'Open';

const SORT_COLUMNS: Record<string, InquirySortBy> = {
  inquiry: 'InquiryDate',
  clientName: 'Name',
  followUp: 'NextFollowUp',
};
const SORT_BY_VALUES: readonly InquirySortBy[] = ['InquiryDate', 'Name', 'NextFollowUp', 'CreatedAt'];
const STATUS_FILTERS: readonly StatusFilter[] = ['Open', ...INQUIRY_STATUSES.map((s) => s.status)];
const DEFAULT_PAGE_SIZE = 10;

/** Inquiries: prospective clients, their follow-ups, and conversion into clients. */
@Component({
  selector: 'app-inquiry-list',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    InrPipe,
    MatTableModule,
    MatSortModule,
    MatPaginatorModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatDatepickerModule,
    MatButtonModule,
    MatIconModule,
    MatTooltipModule,
    MatProgressSpinnerModule,
    PageHeader,
    IndianPhonePipe,
    DmyDatePipe,
  ],
  templateUrl: './inquiry-list.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InquiryList implements OnInit {
  private readonly inquiryApi = inject(InquiryApiService);
  private readonly confirmDialog = inject(ConfirmDialogService);
  private readonly toast = inject(ToastService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly viewport = inject(ViewportService);

  protected readonly services = INQUIRY_SERVICES;
  protected readonly sources = INQUIRY_SOURCES;
  protected readonly statuses = INQUIRY_STATUSES;
  protected readonly pageSizeOptions = PAGE_SIZE_OPTIONS;
  protected readonly minDate = MIN_EXPIRY_DATE;
  protected readonly maxDate = MAX_EXPIRY_DATE;
  protected readonly serviceLabel = inquiryServiceLabel;
  protected readonly isOpen = isOpenInquiry;

  protected readonly filters = new FormGroup({
    search: new FormControl('', { nonNullable: true }),
    status: new FormControl<StatusFilter | null>(null),
    serviceType: new FormControl<InquiryServiceType | null>(null),
    source: new FormControl<InquirySource | null>(null),
    followUpDue: new FormControl(false, { nonNullable: true }),
    fromDate: new FormControl<Date | null>(null),
    toDate: new FormControl<Date | null>(null),
  });

  protected readonly inquiries = signal<Inquiry[]>([]);
  protected readonly summary = signal<InquirySummary | null>(null);
  protected readonly total = signal(0);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly pageIndex = signal(0);
  protected readonly pageSize = signal(DEFAULT_PAGE_SIZE);
  protected readonly sortBy = signal<InquirySortBy>('InquiryDate');
  protected readonly sortDir = signal<SortDirection>('Desc');
  protected readonly filtersOpen = signal(true);
  protected readonly hasFilters = signal(false);
  protected readonly deletingId = signal<number | null>(null);

  /** Which quick-filter tile is lit. */
  protected readonly activeTile = signal<string>('all');

  protected readonly sortActive = computed(
    () => Object.entries(SORT_COLUMNS).find(([, by]) => by === this.sortBy())?.[0] ?? 'inquiry',
  );
  protected readonly sortDirection = computed(() => (this.sortDir() === 'Asc' ? 'asc' : 'desc'));

  protected readonly columns = computed(() => {
    if (this.viewport.isPhone()) return ['clientName', 'status', 'actions'];
    if (this.viewport.isCompact()) return ['inquiry', 'clientName', 'services', 'status', 'followUp', 'actions'];
    return ['inquiry', 'clientName', 'phoneNumber', 'services', 'status', 'followUp', 'lastRemark', 'actions'];
  });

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
          this.hasFilters.set(this.filtersApplied(query));
          this.activeTile.set(this.tileFor(query));
          this.writeUrl();
        }),
        switchMap((query) =>
          this.inquiryApi.getInquiries(query).pipe(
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
        if (result && result.items.length === 0 && result.totalCount > 0 && this.pageIndex() > 0) {
          this.pageIndex.set(Math.max(0, result.totalPages - 1));
          this.load$.next();
          return;
        }
        this.inquiries.set(result?.items ?? []);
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

    this.loadSummary();
  }

  /** Quick filters above the table. */
  protected showTile(tile: 'all' | 'open' | 'due' | InquiryStatus): void {
    this.filters.patchValue(
      {
        status: tile === 'all' || tile === 'due' ? null : tile === 'open' ? 'Open' : tile,
        followUpDue: tile === 'due',
      },
      { emitEvent: false },
    );
    this.pageIndex.set(0);
    this.load$.next();
  }

  protected onSort(sort: Sort): void {
    this.sortBy.set(sort.direction ? (SORT_COLUMNS[sort.active] ?? 'InquiryDate') : 'InquiryDate');
    this.sortDir.set(sort.direction === 'asc' ? 'Asc' : 'Desc');
    this.pageIndex.set(0);
    this.load$.next();
  }

  protected onPage(event: PageEvent): void {
    this.pageIndex.set(event.pageIndex);
    this.pageSize.set(event.pageSize);
    this.load$.next();
  }

  protected resetFilters(): void {
    this.filters.reset({}, { emitEvent: false });
    this.pageIndex.set(0);
    this.load$.next();
  }

  protected toggleFilters(): void {
    this.filtersOpen.update((open) => !open);
  }

  protected retry(): void {
    this.load$.next();
  }

  protected openInquiry(inquiry: Inquiry): void {
    void this.router.navigate(['/inquiries', inquiry.id]);
  }

  protected deleteInquiry(inquiry: Inquiry, event?: Event): void {
    event?.stopPropagation();
    this.confirmDialog
      .confirm({
        title: 'Delete inquiry?',
        message: `Delete ${inquiry.inquiryNumber} from "${inquiry.clientName}"?`,
        detail:
          inquiry.status === 'Converted' ? 'The client created from it is kept.' : 'Its remarks are deleted with it.',
        confirmText: 'Delete',
        danger: true,
      })
      .pipe(
        filter(Boolean),
        tap(() => this.deletingId.set(inquiry.id)),
        switchMap(() => this.inquiryApi.deleteInquiry(inquiry.id).pipe(catchError(() => of(null)))),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((message) => {
        this.deletingId.set(null);
        if (message === null) return;
        this.toast.success(message);
        this.load$.next();
        this.loadSummary();
      });
  }

  private loadSummary(): void {
    this.inquiryApi
      .getSummary()
      .pipe(
        catchError(() => of(null)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((summary) => this.summary.set(summary));
  }

  private buildQuery(): InquiryQuery {
    const f = this.filters.getRawValue();
    return {
      search: f.search.trim() || null,
      status: f.status && f.status !== 'Open' ? f.status : null,
      openOnly: f.status === 'Open' ? true : null,
      serviceType: f.serviceType,
      source: f.source,
      followUpDue: f.followUpDue ? true : null,
      fromDate: toApiDate(f.fromDate),
      toDate: toApiDate(f.toDate),
      page: this.pageIndex() + 1,
      pageSize: this.pageSize(),
      sortBy: this.sortBy(),
      sortDir: this.sortDir(),
    };
  }

  private tileFor(query: InquiryQuery): string {
    if (query.followUpDue && !query.status && !query.openOnly) return 'due';
    if (query.followUpDue) return '';
    if (query.openOnly) return 'open';
    return query.status ?? 'all';
  }

  private filtersApplied(query: InquiryQuery): boolean {
    return !!(
      query.search ||
      query.status ||
      query.openOnly ||
      query.serviceType ||
      query.source ||
      query.followUpDue ||
      query.fromDate ||
      query.toDate
    );
  }

  private restore(params: ParamMap): void {
    this.filters.reset(
      {
        search: readText(params, 'search'),
        status: readOption(params, 'status', STATUS_FILTERS),
        serviceType: readOption(params, 'service', INQUIRY_SERVICES.map((s) => s.type)),
        source: readOption(params, 'source', INQUIRY_SOURCES.map((s) => s.source)),
        followUpDue: params.get('followUpDue') === 'true',
        fromDate: readDate(params, 'fromDate'),
        toDate: readDate(params, 'toDate'),
      },
      { emitEvent: false },
    );
    this.pageIndex.set(readInt(params, 'page', 1, 1, 100_000) - 1);
    this.pageSize.set(readInt(params, 'pageSize', DEFAULT_PAGE_SIZE, 1, 100));
    this.sortBy.set(readOption(params, 'sortBy', SORT_BY_VALUES) ?? 'InquiryDate');
    this.sortDir.set(readOption(params, 'sortDir', ['Asc', 'Desc'] as const) ?? 'Desc');
  }

  private writeUrl(): void {
    const f = this.filters.getRawValue();
    const queryParams = compactParams(
      {
        search: f.search.trim() || null,
        status: f.status,
        service: f.serviceType,
        source: f.source,
        followUpDue: f.followUpDue ? 'true' : null,
        fromDate: toApiDate(f.fromDate),
        toDate: toApiDate(f.toDate),
        page: this.pageIndex() + 1,
        pageSize: this.pageSize(),
        sortBy: this.sortBy(),
        sortDir: this.sortDir(),
      },
      { page: 1, pageSize: DEFAULT_PAGE_SIZE, sortBy: 'InquiryDate', sortDir: 'Desc' },
    );
    this.lastUrlKey = paramsKey(queryParams);
    void this.router.navigate([], { relativeTo: this.route, queryParams, replaceUrl: true });
  }
}
