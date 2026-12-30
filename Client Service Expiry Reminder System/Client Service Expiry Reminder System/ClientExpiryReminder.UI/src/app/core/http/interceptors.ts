import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, finalize, throwError } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService } from '../services/auth.service';
import { LoadingService } from '../services/loading.service';
import { ToastService } from '../services/toast.service';
import { toApiError } from '../utils/api-utils';
import { SKIP_ERROR_TOAST, SKIP_LOADING } from './http-context';

/** Shows the global progress bar while any request is in flight. */
export const loadingInterceptor: HttpInterceptorFn = (req, next) => {
  if (req.context.get(SKIP_LOADING)) return next(req);

  const loading = inject(LoadingService);
  loading.start();
  return next(req).pipe(finalize(() => loading.stop()));
};

/** Sends the sign-in token to our API, and goes to the login page when the API rejects it. */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const isSignIn = req.url === `${environment.apiBaseUrl}/auth/login`;
  if (!req.url.startsWith(`${environment.apiBaseUrl}/`) || isSignIn) return next(req);

  const auth = inject(AuthService);
  const token = auth.token();
  return next(token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req).pipe(
    catchError((error: unknown) => {
      if (toApiError(error).status === 401) auth.sessionRejected();
      return throwError(() => error);
    }),
  );
};

/**
 * Turns every failed request into an error toast with the API's message
 * (e.g. "Client 42 was not found."), then rethrows so the caller can react.
 * Field-level validation errors are additionally shown on the form by the caller.
 */
export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  const toast = inject(ToastService);

  return next(req).pipe(
    catchError((error: unknown) => {
      if (!req.context.get(SKIP_ERROR_TOAST)) toast.error(toApiError(error).message);
      return throwError(() => error);
    }),
  );
};
