import { HttpClient, HttpContext } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { SKIP_ERROR_TOAST } from '../core/http/http-context';
import { toHttpParams, unwrapData } from '../core/utils/api-utils';
import { ApiResponse, PagedResult } from '../models/api.models';
import { ExpiryQuery, ServiceExpiryRow } from '../models/expiry.models';

export type ExportFormat = 'Excel' | 'Pdf';

/** A downloaded file. */
export interface DownloadedFile {
  blob: Blob;
  fileName: string;
}

/** /api/reports */
@Injectable({ providedIn: 'root' })
export class ReportApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/reports`;

  /** Service-level expiry overview: one row per client service. */
  getExpiryReport(query: ExpiryQuery): Observable<PagedResult<ServiceExpiryRow>> {
    return this.http
      .get<ApiResponse<PagedResult<ServiceExpiryRow>>>(`${this.baseUrl}/expiry`, { params: toHttpParams(query) })
      .pipe(map(unwrapData));
  }

  /**
   * The report with the same filters and sort, all pages, as an Excel or PDF file.
   * With `enquiries` it lists the enquiry clients instead (the Enquiry tab).
   * Errors are not toasted here: the response body is a Blob, see {@link readExportError}.
   */
  exportExpiryReport(query: ExpiryQuery, format: ExportFormat, enquiries: boolean): Observable<DownloadedFile> {
    const { page: _page, pageSize: _pageSize, ...filters } = query;
    const params = toHttpParams({ ...filters, format, enquiries: enquiries || null });
    return this.http
      .get(`${this.baseUrl}/expiry/export`, {
        params,
        responseType: 'blob',
        observe: 'response',
        context: new HttpContext().set(SKIP_ERROR_TOAST, true),
      })
      .pipe(
        map((response) => ({
          blob: response.body ?? new Blob(),
          fileName:
            fileNameFrom(response.headers.get('Content-Disposition')) ??
            `${enquiries ? 'enquiries' : 'expiry-report'}.${format === 'Pdf' ? 'pdf' : 'xlsx'}`,
        })),
      );
  }
}

/** The file name from a Content-Disposition header (plain or RFC 5987 `filename*`). */
export function fileNameFrom(header: string | null): string | null {
  if (!header) return null;
  const encoded = /filename\*=UTF-8''([^;]+)/i.exec(header);
  if (encoded) return decodeURIComponent(encoded[1]);
  const plain = /filename="?([^";]+)"?/i.exec(header);
  return plain ? plain[1].trim() : null;
}

/** The API's message from a failed export (its JSON error body arrives as a Blob). */
export async function readExportError(error: unknown): Promise<string> {
  const body = (error as { error?: unknown } | null)?.error;
  if (body && typeof body === 'object' && 'size' in body && 'type' in body) {
    try {
      const json = JSON.parse(await readBlobText(body as Blob)) as { message?: string };
      if (json.message) return json.message;
    } catch {
      // not JSON
    }
  }
  return 'The export could not be created. Check that the API is running, then try again.';
}

function readBlobText(blob: Blob): Promise<string> {
  if (typeof blob.text === 'function') return blob.text();
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result ?? ''));
    reader.onerror = () => reject(reader.error);
    reader.readAsText(blob);
  });
}
