import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { silentRequest } from '../core/http/http-context';
import { unwrapData } from '../core/utils/api-utils';
import { ApiResponse } from '../models/api.models';
import { Greeting, GreetingPreview, GreetingRecipient, GreetingSaveRequest } from '../models/greeting.models';

/** /api/greetings: festival and New Year emails to clients. */
@Injectable({ providedIn: 'root' })
export class GreetingApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/greetings`;

  getGreetings(): Observable<Greeting[]> {
    return this.http.get<ApiResponse<Greeting[]>>(this.baseUrl).pipe(map(unwrapData));
  }

  getGreeting(id: number): Observable<Greeting> {
    return this.http.get<ApiResponse<Greeting>>(`${this.baseUrl}/${id}`).pipe(map(unwrapData));
  }

  createGreeting(request: GreetingSaveRequest): Observable<ApiResponse<Greeting>> {
    return this.http.post<ApiResponse<Greeting>>(this.baseUrl, request);
  }

  updateGreeting(id: number, request: GreetingSaveRequest): Observable<ApiResponse<Greeting>> {
    return this.http.put<ApiResponse<Greeting>>(`${this.baseUrl}/${id}`, request);
  }

  deleteGreeting(id: number): Observable<string> {
    return this.http
      .delete<ApiResponse<null>>(`${this.baseUrl}/${id}`)
      .pipe(map((response) => response.message ?? 'Greeting deleted.'));
  }

  /** Silent: runs while typing. */
  preview(request: GreetingSaveRequest): Observable<GreetingPreview> {
    return this.http
      .post<ApiResponse<GreetingPreview>>(`${this.baseUrl}/preview`, request, { context: silentRequest() })
      .pipe(map(unwrapData));
  }

  /** Silent: also polled while emails are going out. */
  getRecipients(id: number): Observable<GreetingRecipient[]> {
    return this.http
      .get<ApiResponse<GreetingRecipient[]>>(`${this.baseUrl}/${id}/recipients`, { context: silentRequest() })
      .pipe(map(unwrapData));
  }

  /** Returns as soon as the emails are queued; they go out one by one in the background. */
  send(id: number, clientIds: number[], inquiryIds: number[]): Observable<ApiResponse<{ queued: number; testMode: boolean }>> {
    return this.http.post<ApiResponse<{ queued: number; testMode: boolean }>>(`${this.baseUrl}/${id}/send`, {
      clientIds,
      inquiryIds,
    });
  }

  sendTest(id: number, emailAddress: string): Observable<string> {
    return this.http
      .post<ApiResponse<null>>(`${this.baseUrl}/${id}/test-email`, { emailAddress })
      .pipe(map((response) => response.message ?? 'Test email sent.'));
  }
}
