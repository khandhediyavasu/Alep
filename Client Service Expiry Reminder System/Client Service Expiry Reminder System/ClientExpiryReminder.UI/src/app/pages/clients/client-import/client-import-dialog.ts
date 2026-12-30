import { ChangeDetectionStrategy, Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { toApiError } from '../../../core/utils/api-utils';
import { ClientImportOutcome, ClientImportResult } from '../../../models/client.models';
import { ClientApiService } from '../../../services/client-api.service';

const OUTCOME_LABELS: Record<ClientImportOutcome, string> = {
  New: 'Will be added',
  Duplicate: 'Duplicate',
  Invalid: 'Needs fixing',
};

/** Choose an Excel file, check what will happen to each row, then import. Closes with the number of clients added. */
@Component({
  selector: 'app-client-import-dialog',
  imports: [MatDialogModule, MatButtonModule, MatIconModule, MatProgressSpinnerModule],
  templateUrl: './client-import-dialog.html',
  styleUrl: './client-import-dialog.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ClientImportDialog {
  private readonly clientApi = inject(ClientApiService);
  private readonly dialogRef = inject<MatDialogRef<ClientImportDialog, number>>(MatDialogRef);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly outcomeLabels = OUTCOME_LABELS;
  protected readonly file = signal<File | null>(null);
  protected readonly preview = signal<ClientImportResult | null>(null);
  protected readonly busy = signal<'checking' | 'importing' | null>(null);
  protected readonly error = signal<string | null>(null);

  /** Skipped rows first: those are the ones to look at. */
  protected readonly rows = computed(() => {
    const rows = this.preview()?.rows ?? [];
    return [...rows.filter((r) => r.outcome !== 'New'), ...rows.filter((r) => r.outcome === 'New')];
  });

  protected onFileChosen(input: HTMLInputElement): void {
    const file = input.files?.[0];
    input.value = ''; // so the same file can be chosen again after fixing it
    if (!file) return;

    this.file.set(file);
    this.preview.set(null);
    this.error.set(null);
    this.busy.set('checking');
    this.clientApi
      .importClients(file, true)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.busy.set(null);
          this.preview.set(result);
        },
        error: (error: unknown) => this.fail(error),
      });
  }

  protected importFile(): void {
    const file = this.file();
    if (!file || this.busy()) return;

    this.error.set(null);
    this.busy.set('importing');
    this.dialogRef.disableClose = true;
    this.clientApi
      .importClients(file, false)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => this.dialogRef.close(result.newCount),
        error: (error: unknown) => this.fail(error),
      });
  }

  private fail(error: unknown): void {
    this.busy.set(null);
    this.dialogRef.disableClose = false;
    this.error.set(toApiError(error).message);
  }
}
