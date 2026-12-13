import { ChangeDetectionStrategy, Component, DestroyRef, inject, OnInit, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import { ExpiryTable } from '../../components/expiry-table/expiry-table';
import { SummaryCard } from '../../components/summary-card/summary-card';
import { DashboardSummary } from '../../models/expiry.models';
import { DashboardApiService } from '../../services/dashboard-api.service';
import { DmyDatePipe } from '../../shared/pipes/display.pipes';

/** Summary cards + expiry overview (defaults to services expiring soon). */
@Component({
  selector: 'app-dashboard',
  imports: [RouterLink, MatButtonModule, MatIconModule, SummaryCard, ExpiryTable, DmyDatePipe],
  templateUrl: './dashboard.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Dashboard implements OnInit {
  private readonly dashboardApi = inject(DashboardApiService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly table = viewChild.required(ExpiryTable);

  protected readonly summary = signal<DashboardSummary | null>(null);

  ngOnInit(): void {
    this.loadSummary();
  }

  protected refresh(): void {
    this.loadSummary();
    this.table().refresh();
  }

  private loadSummary(): void {
    this.dashboardApi
      .getSummary()
      .pipe(
        catchError(() => of(null)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((summary) => this.summary.set(summary));
  }
}
