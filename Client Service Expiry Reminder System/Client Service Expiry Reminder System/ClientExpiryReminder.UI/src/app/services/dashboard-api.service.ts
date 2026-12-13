import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { toHttpParams, unwrapData } from '../core/utils/api-utils';
import { ApiResponse } from '../models/api.models';
import { DashboardSummary, ServiceExpiryRow } from '../models/expiry.models';

/** /api/dashboard */
@Injectable({ providedIn: 'root' })
export class DashboardApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/dashboard`;

  getSummary(): Observable<DashboardSummary> {
    return this.http.get<ApiResponse<DashboardSummary>>(`${this.baseUrl}/summary`).pipe(map(unwrapData));
  }

  /** Services expiring from today up to `days` ahead (default: the Expiring Soon threshold). */
  getExpiringServices(days?: number): Observable<ServiceExpiryRow[]> {
    return this.http
      .get<ApiResponse<ServiceExpiryRow[]>>(`${this.baseUrl}/expiring-services`, { params: toHttpParams({ days }) })
      .pipe(map(unwrapData));
  }

  getExpiredServices(): Observable<ServiceExpiryRow[]> {
    return this.http.get<ApiResponse<ServiceExpiryRow[]>>(`${this.baseUrl}/expired-services`).pipe(map(unwrapData));
  }
}
