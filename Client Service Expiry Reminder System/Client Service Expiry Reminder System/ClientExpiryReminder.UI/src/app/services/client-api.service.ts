import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { silentRequest } from '../core/http/http-context';
import { toHttpParams, unwrapData } from '../core/utils/api-utils';
import { ApiResponse, PagedResult } from '../models/api.models';
import { Client, ClientQuery, ClientSaveRequest } from '../models/client.models';
import { NotificationLog } from '../models/notification.models';

/** /api/clients */
@Injectable({ providedIn: 'root' })
export class ClientApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/clients`;

  getClients(query: ClientQuery): Observable<PagedResult<Client>> {
    return this.http
      .get<ApiResponse<PagedResult<Client>>>(this.baseUrl, { params: toHttpParams(query) })
      .pipe(map(unwrapData));
  }

  getClient(id: number): Observable<Client> {
    return this.http.get<ApiResponse<Client>>(`${this.baseUrl}/${id}`).pipe(map(unwrapData));
  }

  /** Distinct areas for filter / form suggestions. Silent: a failure just means no suggestions. */
  getAreas(): Observable<string[]> {
    return this.http
      .get<ApiResponse<string[]>>(`${this.baseUrl}/areas`, { context: silentRequest() })
      .pipe(map((response) => response.data ?? []));
  }

  /** Returns the created client and the API's confirmation message. */
  createClient(request: ClientSaveRequest): Observable<ApiResponse<Client>> {
    return this.http.post<ApiResponse<Client>>(this.baseUrl, request);
  }

  updateClient(id: number, request: ClientSaveRequest): Observable<ApiResponse<Client>> {
    return this.http.put<ApiResponse<Client>>(`${this.baseUrl}/${id}`, request);
  }

  /**
   * Reminds the client now about every service that is expiring soon or expired: by email and on the phones
   * where they turned reminders on. One log per channel used; the message says what was sent.
   */
  sendReminder(id: number): Observable<ApiResponse<NotificationLog[]>> {
    return this.http.post<ApiResponse<NotificationLog[]>>(`${this.baseUrl}/${id}/reminder`, {});
  }

  /** Soft delete; returns the API's confirmation message. */
  deleteClient(id: number): Observable<string> {
    return this.http
      .delete<ApiResponse<null>>(`${this.baseUrl}/${id}`)
      .pipe(map((response) => response.message ?? 'Client deleted.'));
  }
}
