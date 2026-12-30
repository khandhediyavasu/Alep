import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  OnInit,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatMenuModule } from '@angular/material/menu';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { MatSortModule, Sort } from '@angular/material/sort';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ActivatedRoute, ParamMap, Router, RouterLink } from '@angular/router';
import { catchError, debounceTime, map, Observable, of, Subject, switchMap, tap } from 'rxjs';
import { ViewportService } from '../../core/services/viewport.service';
import { toApiError } from '../../core/utils/api-utils';
import { MAX_EXPIRY_DATE, MIN_EXPIRY_DATE, toApiDate } from '../../core/utils/date-utils';
import { compactParams, paramsKey, readDate, readInt, readOption, readText } from '../../core/utils/url-state';
import { PAGE_SIZE_OPTIONS, PagedResult, SortDirection } from '../../models/api.models';
import {
  ACCOUNT_STATUSES,
  ALL_SERVICE_TYPES,
  Client,
  ClientAccountStatus,
  ClientQuery,
  SERVICE_STATUSES,
  ServiceStatus,
  ServiceType,
  serviceLabel,
} from '../../models/client.models';
import { ExpiryQuery, ExpirySortBy, ServiceExpiryRow } from '../../models/expiry.models';
import { ClientApiService } from '../../services/client-api.service';
import { ToastService } from '../../core/services/toast.service';
import { ExportFormat, readExportError, ReportApiService } from '../../services/report-api.service';
import { ExpiryCell } from '../../shared/components/expiry-cell';
import { StatusBadge } from '../../shared/components/status-badge';
import { DmyDatePipe, IndianPhonePipe } from '../../shared/pipes/display.pipes';

/** 'Enquiry' lists enquiry clients (one row per client, with or without services) instead of services. */
type StatusFilter = ServiceStatus | 'All' | 'Enquiry';
/** One load of the table: services, or (Enquiry tab) clients. */
interface TableData {
  services: PagedResult<ServiceExpiryRow> | null;
  enquiries: PagedResult<Client> | null;
}

const STATUS_FILTERS: readonly StatusFilter[] = ['All', 'ExpiringSoon', 'Expired', 'Active', 'Enquiry'];

const SORT_COLUMNS: Record<string, ExpirySortBy> = {
  clientName: 'ClientName',
  area: 'Area',
  serviceType: 'ServiceType',
  expiryDate: 'ExpiryDate',
};
const SORT_BY_VALUES: readonly ExpirySortBy[] = ['ExpiryDate', 'ClientName', 'Area', 'ServiceType'];
const DEFAULT_PAGE_SIZE = 10;

/**
 * Service-level expiry overview (one row per client service) with filters, sorting and paging.
 * Used on the Dashboard and on the Expiry Reports page (where the filters are kept in the URL).
 */
@Component({
  selector: 'app-expiry-table',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatTableModule,
    MatSortModule,
    MatPaginatorModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatDatepickerModule,
    MatAutocompleteModule,
    MatButtonModule,
    MatButtonToggleModule,
    MatMenuModule,
    MatIconModule,
    MatTooltipModule,
    MatProgressSpinnerModule,
    StatusBadge,
    ExpiryCell,
    IndianPhonePipe,
    DmyDatePipe,
  ],
  templateUrl: './expiry-table.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ExpiryTable implements OnInit {
  /** Keep filters, page and sort in the URL query string. */
  readonly syncWithUrl = input(false);
  /** Status filter used when none is given (and by Reset). */
  readonly defaultStatus = input<StatusFilter>('All');
  /** Show the Export (Excel / PDF) button. */
  readonly showExport = input(false);

  private readonly reportApi = inject(ReportApiService);
  private readonly clientApi = inject(ClientApiService);
  private readonly toast = inject(ToastService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly viewport = inject(ViewportService);

  protected readonly serviceTypes = ALL_SERVICE_TYPES;
  protected readonly accountStatuses = ACCOUNT_STATUSES;
  protected readonly serviceLabel = serviceLabel;
  protected readonly statuses = SERVICE_STATUSES;
  protected readonly pageSizeOptions = PAGE_SIZE_OPTIONS;
  protected readonly minDate = MIN_EXPIRY_DATE;
  protected readonly maxDate = MAX_EXPIRY_DATE;

  protected readonly filters = new FormGroup({
    clientName: new FormControl('', { nonNullable: true }),
    area: new FormControl('', { nonNullable: true }),
    phone: new FormControl('', { nonNullable: true }),
    serviceType: new FormControl<ServiceType | null>(null),
    accountStatus: new FormControl<ClientAccountStatus | null>(null),
    status: new FormControl<StatusFilter>('All', { nonNullable: true }),
    fromDate: new FormControl<Date | null>(null),
    toDate: new FormControl<Date | null>(null),
  });

  protected readonly rows = signal<ServiceExpiryRow[]>([]);
  /** Rows of the Enquiry tab. */
  protected readonly enquiries = signal<Client[]>([]);
  /** The Enquiry tab is showing (set when its data is requested). */
  protected readonly enquiryMode = signal(false);
  protected readonly total = signal(0);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly pageIndex = signal(0);
  protected readonly pageSize = signal(DEFAULT_PAGE_SIZE);
  protected readonly sortBy = signal<ExpirySortBy>('ExpiryDate');
  protected readonly sortDir = signal<SortDirection>('Asc');
  protected readonly filtersOpen = signal(true);
  /** The format being exported, while a download is being prepared. */
  protected readonly exporting = signal<ExportFormat | null>(null);
  protected readonly activeFilterCount = signal(0);

  private readonly areas = signal<string[]>([]);
  private readonly areaText = signal('');
  protected readonly areaOptions = computed(() => {
    const text = this.areaText().trim().toLowerCase();
    return this.areas().filter((area) => area.toLowerCase().includes(text)).slice(0, 50);
  });

  protected readonly sortActive = computed(
    () => Object.entries(SORT_COLUMNS).find(([, by]) => by === this.sortBy())?.[0] ?? 'expiryDate',
  );
  protected readonly sortDirection = computed(() => (this.sortDir() === 'Asc' ? 'asc' : 'desc'));

  protected readonly enquiryColumns = computed(() => {
    if (this.viewport.isPhone()) return ['clientName', 'services'];
    if (this.viewport.isCompact()) return ['clientName', 'area', 'services', 'createdAt'];
    return ['clientName', 'area', 'phoneNumber', 'services', 'createdAt'];
  });

  protected readonly columns = computed(() => {
    // The coloured caption under the date already tells the status.
    if (this.viewport.isPhone()) return ['clientName', 'serviceType', 'expiryDate'];
    if (this.viewport.isCompact()) return ['clientName', 'area', 'serviceType', 'expiryDate', 'status'];
    return ['clientName', 'area', 'phoneNumber', 'serviceType', 'expiryDate', 'status'];
  });

  private readonly load$ = new Subject<void>();
  private lastUrlKey: string | null = null;

  ngOnInit(): void {
    if (this.viewport.isPhone()) this.filtersOpen.set(false);

    this.clientApi
      .getAreas()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((areas) => this.areas.set(areas));

    this.load$
      .pipe(
        map(() => this.buildQuery()),
        tap((query) => {
          this.enquiryMode.set(this.filters.controls.status.value === 'Enquiry');
          this.loading.set(true);
          this.error.set(null);
          this.activeFilterCount.set(this.countActiveFilters());
          if (this.syncWithUrl()) this.writeUrl(query);
        }),
        switchMap((query) => {
          const request: Observable<TableData> = this.enquiryMode()
            ? this.clientApi.getClients(this.toEnquiryQuery(query)).pipe(map((r) => ({ enquiries: r, services: null })))
            : this.reportApi.getExpiryReport(query).pipe(map((r) => ({ enquiries: null, services: r })));
          return request.pipe(
            catchError((error: unknown) => {
              this.error.set(toApiError(error).message);
              return of(null);
            }),
          );
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((result) => {
        this.loading.set(false);
        this.rows.set(result?.services?.items ?? []);
        this.enquiries.set(result?.enquiries?.items ?? []);
        this.total.set((result?.services ?? result?.enquiries)?.totalCount ?? 0);
      });

    this.filters.controls.area.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((text) => this.areaText.set(text));

    this.filters.valueChanges.pipe(debounceTime(350), takeUntilDestroyed(this.destroyRef)).subscribe(() => {
      if (this.filters.invalid) return; // e.g. half-typed date
      this.pageIndex.set(0);
      this.load$.next();
    });

    if (this.syncWithUrl()) {
      // Also reacts to links that change the query string while this page is open (e.g. the menu).
      this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
        if (paramsKey(params) === this.lastUrlKey) return;
        this.restore(params);
        this.load$.next();
      });
    } else {
      this.restore(null);
      this.load$.next();
    }
  }

  /** Reloads the current page (e.g. after the parent page's Refresh button). */
  refresh(): void {
    this.load$.next();
  }

  protected onSort(sort: Sort): void {
    const by = SORT_COLUMNS[sort.active] ?? 'ExpiryDate';
    this.sortBy.set(sort.direction ? by : 'ExpiryDate');
    this.sortDir.set(sort.direction === 'desc' ? 'Desc' : 'Asc');
    this.pageIndex.set(0);
    this.load$.next();
  }

  protected onPage(event: PageEvent): void {
    this.pageIndex.set(event.pageIndex);
    this.pageSize.set(event.pageSize);
    this.load$.next();
  }

  protected resetFilters(): void {
    this.filters.reset({ status: this.defaultStatus() }, { emitEvent: false });
    this.pageIndex.set(0);
    this.sortBy.set('ExpiryDate');
    this.sortDir.set('Asc');
    this.load$.next();
  }

  /** Downloads everything matching the current filters and sort (all pages) as Excel or PDF. */
  protected export(format: ExportFormat): void {
    if (this.exporting()) return;
    this.exporting.set(format);
    this.reportApi
      .exportExpiryReport(this.buildQuery(), format, this.filters.controls.status.value === 'Enquiry')
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ blob, fileName }) => {
          this.exporting.set(null);
          const url = URL.createObjectURL(blob);
          const link = document.createElement('a');
          link.href = url;
          link.download = fileName;
          document.body.appendChild(link);
          link.click();
          link.remove();
          setTimeout(() => URL.revokeObjectURL(url), 10_000);
        },
        error: (error: unknown) => {
          this.exporting.set(null);
          void readExportError(error).then((message) => this.toast.error(message));
        },
      });
  }

  protected toggleFilters(): void {
    this.filtersOpen.update((open) => !open);
  }

  protected serviceName(type: ServiceType): string {
    return ALL_SERVICE_TYPES.find((s) => s.type === type)?.name ?? type;
  }

  /** Enquiry tab: same filters on GET /api/clients; newest enquiry first unless sorted by name or area. */
  private toEnquiryQuery(q: ExpiryQuery): ClientQuery {
    const byColumn = q.sortBy === 'ClientName' ? 'Name' : q.sortBy === 'Area' ? 'Area' : null;
    return {
      search: q.clientName,
      area: q.area,
      phone: q.phone,
      serviceType: q.serviceType,
      accountStatus: 'Enquiry',
      expiryFrom: q.fromDate,
      expiryTo: q.toDate,
      page: q.page,
      pageSize: q.pageSize,
      sortBy: byColumn ?? 'CreatedAt',
      sortDir: byColumn ? q.sortDir : 'Desc',
    };
  }

  private buildQuery(): ExpiryQuery {
    const f = this.filters.getRawValue();
    if (f.status === 'Enquiry') {
      // The tab already picks the client status; service statuses don't apply.
      return { ...this.serviceQuery(), status: null, accountStatus: null };
    }
    return this.serviceQuery();
  }

  private serviceQuery(): ExpiryQuery {
    const f = this.filters.getRawValue();
    return {
      clientName: f.clientName.trim() || null,
      area: f.area.trim() || null,
      phone: f.phone.trim() || null,
      serviceType: f.serviceType,
      accountStatus: f.accountStatus,
      status: f.status === 'All' || f.status === 'Enquiry' ? null : f.status,
      fromDate: toApiDate(f.fromDate),
      toDate: toApiDate(f.toDate),
      page: this.pageIndex() + 1,
      pageSize: this.pageSize(),
      sortBy: this.sortBy(),
      sortDir: this.sortDir(),
    };
  }

  private countActiveFilters(): number {
    const f = this.filters.getRawValue();
    return [f.clientName.trim(), f.area.trim(), f.phone.trim(), f.serviceType, f.status === 'Enquiry' ? null : f.accountStatus, f.fromDate ?? f.toDate].filter(Boolean)
      .length;
  }

  /** Restores state from the URL (or the defaults when `params` is null). */
  private restore(params: ParamMap | null): void {
    const status = params ? readOption(params, 'status', STATUS_FILTERS) : null;
    this.filters.reset(
      {
        clientName: params ? readText(params, 'clientName') : '',
        area: params ? readText(params, 'area') : '',
        phone: params ? readText(params, 'phone') : '',
        serviceType: params ? readOption(params, 'serviceType', ALL_SERVICE_TYPES.map((s) => s.type)) : null,
        accountStatus: params ? readOption(params, 'accountStatus', ACCOUNT_STATUSES.map((s) => s.status)) : null,
        status: status ?? (params?.has('status') ? 'All' : this.defaultStatus()),
        fromDate: params ? readDate(params, 'fromDate') : null,
        toDate: params ? readDate(params, 'toDate') : null,
      },
      { emitEvent: false },
    );
    this.areaText.set(this.filters.controls.area.value);
    this.pageIndex.set((params ? readInt(params, 'page', 1, 1, 100_000) : 1) - 1);
    this.pageSize.set(params ? readInt(params, 'pageSize', DEFAULT_PAGE_SIZE, 1, 100) : DEFAULT_PAGE_SIZE);
    this.sortBy.set((params && readOption(params, 'sortBy', SORT_BY_VALUES)) || 'ExpiryDate');
    this.sortDir.set((params && readOption(params, 'sortDir', ['Asc', 'Desc'] as const)) || 'Asc');
  }

  private writeUrl(query: ExpiryQuery): void {
    const queryParams = compactParams(
      {
        clientName: query.clientName,
        area: query.area,
        phone: query.phone,
        serviceType: query.serviceType,
        accountStatus: query.accountStatus,
        // "All" is written explicitly only when it differs from this table's default.
        status:
          this.filters.controls.status.value === 'Enquiry'
            ? 'Enquiry'
            : (query.status ?? (this.defaultStatus() === 'All' ? null : 'All')),
        fromDate: query.fromDate,
        toDate: query.toDate,
        page: query.page,
        pageSize: query.pageSize,
        sortBy: query.sortBy,
        sortDir: query.sortDir,
      },
      { page: 1, pageSize: DEFAULT_PAGE_SIZE, sortBy: 'ExpiryDate', sortDir: 'Asc', status: this.defaultStatus() },
    );
    this.lastUrlKey = paramsKey(queryParams);
    void this.router.navigate([], { relativeTo: this.route, queryParams, replaceUrl: true });
  }
}
