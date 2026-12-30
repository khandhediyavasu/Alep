import { ChangeDetectionStrategy, Component, computed, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatDialog } from '@angular/material/dialog';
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
  Client,
  ClientQuery,
  ClientSortBy,
  SERVICE_STATUSES,
  ALL_SERVICE_TYPES,
  ServiceExpiry,
  ServiceStatus,
  ACCOUNT_STATUSES,
  ClientAccountStatus,
  ServiceType,
} from '../../../models/client.models';
import { ClientApiService } from '../../../services/client-api.service';
import { ConfirmDialogService } from '../../../shared/components/confirm-dialog';
import { ExpiryCell } from '../../../shared/components/expiry-cell';
import { PageHeader } from '../../../shared/components/page-header';
import { StatusBadge } from '../../../shared/components/status-badge';
import { DmyDatePipe, IndianPhonePipe } from '../../../shared/pipes/display.pipes';
import { ClientImportDialog } from '../client-import/client-import-dialog';

const SORT_COLUMNS: Record<string, ClientSortBy> = {
  clientName: 'Name',
  area: 'Area',
  cte: 'CteExpiry',
  cca: 'CcaExpiry',
  cgwa: 'CgwaExpiry',
  nearest: 'Expiry',
};
const SORT_BY_VALUES: readonly ClientSortBy[] = ['Name', 'Area', 'Expiry', 'CteExpiry', 'CcaExpiry', 'CgwaExpiry', 'CreatedAt'];
const DEFAULT_PAGE_SIZE = 10;

/** Client Management: search, filter, sort and page clients; add, edit, delete. */
@Component({
  selector: 'app-client-list',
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
    MatIconModule,
    MatTooltipModule,
    MatProgressSpinnerModule,
    PageHeader,
    StatusBadge,
    ExpiryCell,
    IndianPhonePipe,
    DmyDatePipe,
  ],
  templateUrl: './client-list.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ClientList implements OnInit {
  private readonly clientApi = inject(ClientApiService);
  private readonly confirmDialog = inject(ConfirmDialogService);
  private readonly dialog = inject(MatDialog);
  private readonly toast = inject(ToastService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly viewport = inject(ViewportService);

  protected readonly serviceTypes = ALL_SERVICE_TYPES;
  protected readonly statuses = SERVICE_STATUSES;
  protected readonly accountStatuses = ACCOUNT_STATUSES;
  protected readonly pageSizeOptions = PAGE_SIZE_OPTIONS;
  protected readonly minDate = MIN_EXPIRY_DATE;
  protected readonly maxDate = MAX_EXPIRY_DATE;

  protected readonly filters = new FormGroup({
    search: new FormControl('', { nonNullable: true }),
    area: new FormControl('', { nonNullable: true }),
    serviceType: new FormControl<ServiceType | null>(null),
    status: new FormControl<ServiceStatus | null>(null),
    accountStatus: new FormControl<ClientAccountStatus | null>(null),
    expiryFrom: new FormControl<Date | null>(null),
    expiryTo: new FormControl<Date | null>(null),
  });

  protected readonly clients = signal<Client[]>([]);
  protected readonly total = signal(0);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly pageIndex = signal(0);
  protected readonly pageSize = signal(DEFAULT_PAGE_SIZE);
  protected readonly sortBy = signal<ClientSortBy>('Name');
  protected readonly sortDir = signal<SortDirection>('Asc');
  protected readonly filtersOpen = signal(true);
  protected readonly hasFilters = signal(false);
  protected readonly deletingId = signal<number | null>(null);

  private readonly areas = signal<string[]>([]);
  private readonly areaText = signal('');
  protected readonly areaOptions = computed(() => {
    const text = this.areaText().trim().toLowerCase();
    return this.areas().filter((area) => area.toLowerCase().includes(text)).slice(0, 50);
  });

  protected readonly sortActive = computed(
    () => Object.entries(SORT_COLUMNS).find(([, by]) => by === this.sortBy())?.[0] ?? 'clientName',
  );
  protected readonly sortDirection = computed(() => (this.sortDir() === 'Asc' ? 'asc' : 'desc'));

  protected readonly columns = computed(() => {
    if (this.viewport.isPhone()) return ['clientName', 'nearest', 'actions'];
    if (this.viewport.isCompact()) return ['clientName', 'area', 'cte', 'cca', 'cgwa', 'other', 'actions'];
    return ['clientName', 'area', 'phoneNumber', 'cte', 'cca', 'cgwa', 'other', 'nearest', 'actions'];
  });

  private readonly load$ = new Subject<void>();
  private lastUrlKey: string | null = null;

  ngOnInit(): void {
    if (this.viewport.isPhone()) this.filtersOpen.set(false);

    this.loadAreas();

    this.load$
      .pipe(
        map(() => this.buildQuery()),
        tap((query) => {
          this.loading.set(true);
          this.error.set(null);
          this.hasFilters.set(this.filtersApplied(query));
          this.writeUrl(query);
        }),
        switchMap((query) =>
          this.clientApi.getClients(query).pipe(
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
        // Deleting the last client on the last page: step back a page.
        if (result && result.items.length === 0 && result.totalCount > 0 && this.pageIndex() > 0) {
          this.pageIndex.set(Math.max(0, result.totalPages - 1));
          this.load$.next();
          return;
        }
        this.clients.set(result?.items ?? []);
        this.total.set(result?.totalCount ?? 0);
      });

    this.filters.controls.area.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((text) => this.areaText.set(text));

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

  /** Opens the Excel import; it closes with the number of clients added. */
  protected importClients(): void {
    this.dialog
      .open<ClientImportDialog, void, number>(ClientImportDialog, { width: '760px', maxWidth: '94vw', autoFocus: 'dialog' })
      .afterClosed()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((count) => {
        if (!count) return;
        this.toast.success(`${count} ${count === 1 ? 'client' : 'clients'} imported.`);
        this.loadAreas();
        this.load$.next();
      });
  }

  protected onSort(sort: Sort): void {
    this.sortBy.set(sort.direction ? (SORT_COLUMNS[sort.active] ?? 'Name') : 'Name');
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
    this.filters.reset({}, { emitEvent: false });
    this.areaText.set('');
    this.pageIndex.set(0);
    this.load$.next();
  }

  protected toggleFilters(): void {
    this.filtersOpen.update((open) => !open);
  }

  protected retry(): void {
    this.load$.next();
  }

  protected service(client: Client, type: ServiceType): ServiceExpiry | undefined {
    return client.services.find((s) => s.serviceType === type);
  }

  /** How many other services a row shows before "+N more". */
  protected readonly maxOtherShown = 2;

  /** The client's other services, soonest expiry first (the API already orders them). */
  protected otherServices(client: Client): ServiceExpiry[] {
    return client.services.filter((s) => s.serviceType === 'Other');
  }

  protected openClient(client: Client): void {
    void this.router.navigate(['/clients', client.id]);
  }

  protected deleteClient(client: Client, event?: Event): void {
    event?.stopPropagation();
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
        tap(() => this.deletingId.set(client.id)),
        switchMap(() => this.clientApi.deleteClient(client.id).pipe(catchError(() => of(null)))),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((message) => {
        this.deletingId.set(null);
        if (message === null) return; // error toast already shown
        this.toast.success(message);
        this.load$.next();
      });
  }

  private loadAreas(): void {
    this.clientApi
      .getAreas()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((areas) => this.areas.set(areas));
  }

  private buildQuery(): ClientQuery {
    const f = this.filters.getRawValue();
    return {
      search: f.search.trim() || null,
      area: f.area.trim() || null,
      serviceType: f.serviceType,
      status: f.status,
      accountStatus: f.accountStatus,
      expiryFrom: toApiDate(f.expiryFrom),
      expiryTo: toApiDate(f.expiryTo),
      page: this.pageIndex() + 1,
      pageSize: this.pageSize(),
      sortBy: this.sortBy(),
      sortDir: this.sortDir(),
    };
  }

  private filtersApplied(query: ClientQuery): boolean {
    return !!(
      query.search ||
      query.area ||
      query.serviceType ||
      query.status ||
      query.accountStatus ||
      query.expiryFrom ||
      query.expiryTo
    );
  }

  private restore(params: ParamMap): void {
    this.filters.reset(
      {
        search: readText(params, 'search'),
        area: readText(params, 'area'),
        serviceType: readOption(params, 'serviceType', ALL_SERVICE_TYPES.map((s) => s.type)),
        status: readOption(params, 'status', SERVICE_STATUSES.map((s) => s.status)),
        accountStatus: readOption(params, 'accountStatus', ACCOUNT_STATUSES.map((s) => s.status)),
        expiryFrom: readDate(params, 'expiryFrom'),
        expiryTo: readDate(params, 'expiryTo'),
      },
      { emitEvent: false },
    );
    this.areaText.set(this.filters.controls.area.value);
    this.pageIndex.set(readInt(params, 'page', 1, 1, 100_000) - 1);
    this.pageSize.set(readInt(params, 'pageSize', DEFAULT_PAGE_SIZE, 1, 100));
    this.sortBy.set(readOption(params, 'sortBy', SORT_BY_VALUES) ?? 'Name');
    this.sortDir.set(readOption(params, 'sortDir', ['Asc', 'Desc'] as const) ?? 'Asc');
  }

  private writeUrl(query: ClientQuery): void {
    const queryParams = compactParams(
      { ...query },
      { page: 1, pageSize: DEFAULT_PAGE_SIZE, sortBy: 'Name', sortDir: 'Asc' },
    );
    this.lastUrlKey = paramsKey(queryParams);
    void this.router.navigate([], { relativeTo: this.route, queryParams, replaceUrl: true });
  }
}
