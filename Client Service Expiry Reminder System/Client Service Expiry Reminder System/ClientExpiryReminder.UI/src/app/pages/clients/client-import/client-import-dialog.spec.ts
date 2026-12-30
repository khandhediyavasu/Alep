import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MatDialogRef } from '@angular/material/dialog';
import { of, throwError } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ClientImportResult } from '../../../models/client.models';
import { ClientApiService } from '../../../services/client-api.service';
import { ClientImportDialog } from './client-import-dialog';

const RESULT: ClientImportResult = {
  preview: true,
  newCount: 1,
  duplicateCount: 1,
  invalidCount: 0,
  expiringSoonCount: 0,
  rows: [
    { rowNumber: 5, clientName: 'New Co', area: 'Vatva', outcome: 'New', reason: null },
    { rowNumber: 6, clientName: 'Old Co', area: 'Vatva', outcome: 'Duplicate', reason: 'Same GPCB ID as Old Co.' },
  ],
};

describe('ClientImportDialog', () => {
  const importClients = vi.fn();
  const close = vi.fn();
  let fixture: ComponentFixture<ClientImportDialog>;

  beforeEach(() => {
    importClients.mockReset();
    close.mockReset();
    TestBed.configureTestingModule({
      imports: [ClientImportDialog],
      providers: [
        { provide: ClientApiService, useValue: { importClients } },
        { provide: MatDialogRef, useValue: { close, disableClose: false } },
      ],
    });
    fixture = TestBed.createComponent(ClientImportDialog);
    fixture.detectChanges();
  });

  const element = () => fixture.nativeElement as HTMLElement;
  const importButton = () => element().querySelector<HTMLButtonElement>('mat-dialog-actions button:last-child')!;

  function choose(file: File): void {
    const input = element().querySelector<HTMLInputElement>('input[type=file]')!;
    Object.defineProperty(input, 'files', { value: [file], configurable: true });
    input.dispatchEvent(new Event('change'));
    fixture.detectChanges();
  }

  it('previews the file with skipped rows first, and imports only when confirmed', () => {
    const file = new File(['x'], 'clients.xlsx');
    importClients.mockReturnValue(of(RESULT));
    expect(importButton().disabled).toBe(true);

    choose(file);
    expect(importClients.mock.calls).toEqual([[file, true]]);
    expect(element().querySelector('tbody tr')?.textContent).toContain('Same GPCB ID as Old Co.');
    expect(importButton().textContent).toContain('Import 1 client');

    importButton().click();
    expect(importClients).toHaveBeenLastCalledWith(file, false);
    expect(close).toHaveBeenCalledWith(1);
  });

  it('shows why a file was rejected and keeps import disabled', () => {
    importClients.mockReturnValue(
      throwError(() => new HttpErrorResponse({ status: 400, error: { success: false, message: 'Not a workbook.' } })),
    );

    choose(new File(['x'], 'clients.txt'));

    expect(element().querySelector('[role=alert]')?.textContent).toContain('Not a workbook.');
    expect(importButton().disabled).toBe(true);
  });
});
