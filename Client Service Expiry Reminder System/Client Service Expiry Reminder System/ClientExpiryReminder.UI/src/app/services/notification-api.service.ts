import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { silentRequest } from '../core/http/http-context';
import { toHttpParams, unwrapData } from '../core/utils/api-utils';
import { ApiResponse, PagedResult } from '../models/api.models';
import {
  InquirySummaryResult,
  NotificationHistoryQuery,
  NotificationLog,
  ReminderRunResult,
  ReminderSettings,
  ReminderStatus,
} from '../models/notification.models';

/** /api/notifications: history, retry, run now, test email, settings and scheduler status. */
@Injectable({ providedIn: 'root' })
export class NotificationApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/notifications`;

  getHistory(query: NotificationHistoryQuery): Observable<PagedResult<NotificationLog>> {
    return this.http
      .get<ApiResponse<PagedResult<NotificationLog>>>(`${this.baseUrl}/history`, { params: toHttpParams(query) })
      .pipe(map(unwrapData));
  }

  /** The envelope is returned whole: its message says whether the retry worked. */
  retry(id: number): Observable<ApiResponse<NotificationLog>> {
    return this.http.post<ApiResponse<NotificationLog>>(`${this.baseUrl}/${id}/retry`, null);
  }

  runNow(): Observable<ApiResponse<ReminderRunResult>> {
    return this.http.post<ApiResponse<ReminderRunResult>>(`${this.baseUrl}/run-now`, null);
  }

  /** Sends the inquiry summary to admins now, on the inquiry channels turned on in Settings. */
  sendInquirySummary(): Observable<ApiResponse<InquirySummaryResult>> {
    return this.http.post<ApiResponse<InquirySummaryResult>>(`${this.baseUrl}/inquiry-summary`, null);
  }

  sendTestEmail(): Observable<ApiResponse<NotificationLog>> {
    return this.http.post<ApiResponse<NotificationLog>>(`${this.baseUrl}/test-email`, null);
  }

  getSettings(): Observable<ReminderSettings> {
    return this.http.get<ApiResponse<ReminderSettings>>(`${this.baseUrl}/settings`).pipe(map(unwrapData));
  }

  updateSettings(settings: ReminderSettings): Observable<ApiResponse<ReminderSettings>> {
    return this.http.put<ApiResponse<ReminderSettings>>(`${this.baseUrl}/settings`, settings);
  }

  /** Background refresh: no progress bar and no error toast. */
  getStatus(): Observable<ReminderStatus> {
    return this.http
      .get<ApiResponse<ReminderStatus>>(`${this.baseUrl}/status`, { context: silentRequest() })
      .pipe(map(unwrapData));
  }
}
