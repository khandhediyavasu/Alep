import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { silentRequest } from '../core/http/http-context';
import { unwrapData } from '../core/utils/api-utils';
import { ApiResponse } from '../models/api.models';
import { ClientPush, Device, PushConfig, RegisterDeviceRequest, SubscribePage } from '../models/device.models';
import { NotificationLog } from '../models/notification.models';

/** /api/devices (push devices and Firebase web config) and the test push. */
@Injectable({ providedIn: 'root' })
export class DeviceApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/devices`;

  /** Silent: the caller explains a failure in context. */
  getPushConfig(): Observable<PushConfig> {
    return this.http
      .get<ApiResponse<PushConfig>>(`${this.baseUrl}/push-config`, { context: silentRequest() })
      .pipe(map(unwrapData));
  }

  getDevices(silent = false): Observable<Device[]> {
    return this.http
      .get<ApiResponse<Device[]>>(this.baseUrl, silent ? { context: silentRequest() } : {})
      .pipe(map(unwrapData));
  }

  register(request: RegisterDeviceRequest, silent = false): Observable<Device> {
    return this.http
      .post<ApiResponse<Device>>(`${this.baseUrl}/register`, request, silent ? { context: silentRequest() } : {})
      .pipe(map(unwrapData));
  }

  unregister(id: number, silent = false): Observable<ApiResponse<unknown>> {
    return this.http.delete<ApiResponse<unknown>>(`${this.baseUrl}/${id}`, silent ? { context: silentRequest() } : {});
  }

  /** The envelope is returned whole: its message says how many devices got it. */
  sendTestPush(deviceId: number | null): Observable<ApiResponse<NotificationLog>> {
    return this.http.post<ApiResponse<NotificationLog>>(`${environment.apiBaseUrl}/notifications/test`, { deviceId });
  }

  /** A client's sign-up link and devices (admin). */
  getClientPush(clientId: number): Observable<ClientPush> {
    return this.http
      .get<ApiResponse<ClientPush>>(`${environment.apiBaseUrl}/clients/${clientId}/push`, { context: silentRequest() })
      .pipe(map(unwrapData));
  }

  /** Test notification to a client's devices (admin). */
  sendClientTestPush(clientId: number): Observable<ApiResponse<NotificationLog>> {
    return this.http.post<ApiResponse<NotificationLog>>(`${environment.apiBaseUrl}/clients/${clientId}/push/test`, {});
  }

  /** The client's own page, from their sign-up link. Silent: the page explains a bad link itself. */
  getSubscribePage(link: string): Observable<SubscribePage> {
    return this.http
      .get<ApiResponse<SubscribePage>>(`${this.subscribeUrl(link)}`, { context: silentRequest() })
      .pipe(map(unwrapData));
  }

  registerClientDevice(link: string, request: RegisterDeviceRequest, silent = false): Observable<Device> {
    return this.http
      .post<ApiResponse<Device>>(`${this.subscribeUrl(link)}/register`, request, silent ? { context: silentRequest() } : {})
      .pipe(map(unwrapData));
  }

  unregisterClientDevice(link: string, token: string): Observable<ApiResponse<unknown>> {
    return this.http.post<ApiResponse<unknown>>(`${this.subscribeUrl(link)}/unregister`, { token });
  }

  private subscribeUrl(link: string): string {
    return `${environment.apiBaseUrl}/subscribe/${encodeURIComponent(link)}`;
  }
}
