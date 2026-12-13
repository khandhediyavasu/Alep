import { describe, expect, it } from 'vitest';
import { fileNameFrom, readExportError } from './report-api.service';

describe('report export helpers', () => {
  it('reads the file name from Content-Disposition', () => {
    expect(fileNameFrom('attachment; filename=expiry-report-2026-12-13.xlsx; filename*=UTF-8\'\'expiry-report-2026-12-13.xlsx')).toBe(
      'expiry-report-2026-12-13.xlsx',
    );
    expect(fileNameFrom('attachment; filename="enquiries.pdf"')).toBe('enquiries.pdf');
    expect(fileNameFrom(null)).toBeNull();
  });

  it("shows the API's message from a Blob error body", async () => {
    const error = { error: new Blob([JSON.stringify({ message: 'Page size must be between 1 and 100.' })]) };
    expect(await readExportError(error)).toBe('Page size must be between 1 and 100.');
    expect(await readExportError(new Error('offline'))).toContain('could not be created');
  });
});
