import { HttpClient, HttpContext } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { SKIP_ERROR_TOAST } from '../core/http/http-context';
import { unwrapData } from '../core/utils/api-utils';
import { ApiResponse } from '../models/api.models';
import { AppUser, UserCreateRequest, UserUpdateRequest } from '../models/auth.models';

/** /api/users (super admins only). Saving errors are shown in the dialogs, not as toasts. */
@Injectable({ providedIn: 'root' })
export class UserApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/users`;

  getUsers(): Observable<AppUser[]> {
    return this.http.get<ApiResponse<AppUser[]>>(this.baseUrl).pipe(map(unwrapData));
  }

  createUser(request: UserCreateRequest): Observable<string> {
    return this.http
      .post<ApiResponse<AppUser>>(this.baseUrl, request, { context: ownErrors() })
      .pipe(map((response) => response.message ?? 'User added.'));
  }

  updateUser(id: number, request: UserUpdateRequest): Observable<string> {
    return this.http
      .put<ApiResponse<AppUser>>(`${this.baseUrl}/${id}`, request, { context: ownErrors() })
      .pipe(map((response) => response.message ?? 'User updated.'));
  }

  resetPassword(id: number, newPassword: string): Observable<string> {
    return this.http
      .post<ApiResponse<null>>(`${this.baseUrl}/${id}/reset-password`, { newPassword }, { context: ownErrors() })
      .pipe(map((response) => response.message ?? 'Password reset.'));
  }
}

function ownErrors(): HttpContext {
  return new HttpContext().set(SKIP_ERROR_TOAST, true);
}
