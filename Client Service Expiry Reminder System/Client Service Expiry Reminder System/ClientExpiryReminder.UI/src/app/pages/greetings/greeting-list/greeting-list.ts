import { ChangeDetectionStrategy, Component, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { toApiError } from '../../../core/utils/api-utils';
import { Greeting } from '../../../models/greeting.models';
import { GreetingApiService } from '../../../services/greeting-api.service';
import { PageHeader } from '../../../shared/components/page-header';
import { DmyDatePipe, TimestampPipe } from '../../../shared/pipes/display.pipes';

/** /greetings: every festival email, the next one due first. */
@Component({
  selector: 'app-greeting-list',
  imports: [RouterLink, MatButtonModule, MatIconModule, MatProgressSpinnerModule, PageHeader, DmyDatePipe, TimestampPipe],
  templateUrl: './greeting-list.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GreetingList implements OnInit {
  private readonly api = inject(GreetingApiService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly greetings = signal<Greeting[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api
      .getGreetings()
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (greetings) => this.greetings.set(greetings),
        error: (error: unknown) => this.error.set(toApiError(error).message),
      });
  }
}
