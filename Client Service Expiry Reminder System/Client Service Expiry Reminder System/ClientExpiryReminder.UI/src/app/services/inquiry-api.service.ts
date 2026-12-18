import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { silentRequest } from '../core/http/http-context';
import { toHttpParams, unwrapData } from '../core/utils/api-utils';
import { ApiResponse, PagedResult } from '../models/api.models';
import { Client, ClientSaveRequest } from '../models/client.models';
import {
  Inquiry,
  InquiryQuery,
  InquiryRemarkRequest,
  InquirySaveRequest,
  InquirySummary,
} from '../models/inquiry.models';

/** /api/inquiries */
@Injectable({ providedIn: 'root' })
export class InquiryApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/inquiries`;

  getInquiries(query: InquiryQuery): Observable<PagedResult<Inquiry>> {
    return this.http
      .get<ApiResponse<PagedResult<Inquiry>>>(this.baseUrl, { params: toHttpParams(query) })
      .pipe(map(unwrapData));
  }

  /** Silent: the list still works without the counts. */
  getSummary(): Observable<InquirySummary> {
    return this.http
      .get<ApiResponse<InquirySummary>>(`${this.baseUrl}/summary`, { context: silentRequest() })
      .pipe(map(unwrapData));
  }

  getInquiry(id: number): Observable<Inquiry> {
    return this.http.get<ApiResponse<Inquiry>>(`${this.baseUrl}/${id}`).pipe(map(unwrapData));
  }

  createInquiry(request: InquirySaveRequest): Observable<ApiResponse<Inquiry>> {
    return this.http.post<ApiResponse<Inquiry>>(this.baseUrl, request);
  }

  updateInquiry(id: number, request: InquirySaveRequest): Observable<ApiResponse<Inquiry>> {
    return this.http.put<ApiResponse<Inquiry>>(`${this.baseUrl}/${id}`, request);
  }

  deleteInquiry(id: number): Observable<string> {
    return this.http
      .delete<ApiResponse<null>>(`${this.baseUrl}/${id}`)
      .pipe(map((response) => response.message ?? 'Inquiry deleted.'));
  }

  addRemark(id: number, request: InquiryRemarkRequest): Observable<Inquiry> {
    return this.http.post<ApiResponse<Inquiry>>(`${this.baseUrl}/${id}/remarks`, request).pipe(map(unwrapData));
  }

  deleteRemark(id: number, remarkId: number): Observable<Inquiry> {
    return this.http.delete<ApiResponse<Inquiry>>(`${this.baseUrl}/${id}/remarks/${remarkId}`).pipe(map(unwrapData));
  }

  /** Emails the thank-you letter (documents required) to the inquiry's email address. */
  sendThankYouEmail(id: number): Observable<ApiResponse<Inquiry>> {
    return this.http.post<ApiResponse<Inquiry>>(`${this.baseUrl}/${id}/thank-you-email`, {});
  }

  /** Creates the client and marks the inquiry converted, in one step. */
  convertToClient(id: number, request: ClientSaveRequest): Observable<ApiResponse<Client>> {
    return this.http.post<ApiResponse<Client>>(`${this.baseUrl}/${id}/convert`, request);
  }
}
