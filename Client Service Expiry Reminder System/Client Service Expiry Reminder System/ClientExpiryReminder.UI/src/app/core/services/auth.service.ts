import { HttpClient, HttpContext } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { Router } from '@angular/router';
import { map, Observable, tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ApiResponse } from '../../models/api.models';
import { AppUser, Session } from '../../models/auth.models';
import { silentRequest, SKIP_ERROR_TOAST } from '../http/http-context';
import { unwrapData } from '../utils/api-utils';

const SESSION_KEY = 'auth.session';

/** Who is signed in. The session survives a reload and is shared by all tabs. */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly baseUrl = `${environment.apiBaseUrl}/auth`;

  private readonly session = signal<Session | null>(readSession());

  readonly user = computed(() => this.session()?.user ?? null);
  readonly isSuperAdmin = computed(() => this.user()?.role === 'SuperAdmin');

  constructor() {
    // Signed in, out or as someone else in another tab.
    globalThis.addEventListener?.('storage', (event) => {
      if (event.key === SESSION_KEY || event.key === null) this.session.set(readSession());
    });
  }

  isSignedIn(): boolean {
    return this.token() !== null;
  }

  /** The token for the Authorization header; null when signed out or expired. */
  token(): string | null {
    const session = this.session();
    return session && isCurrent(session) ? session.token : null;
  }

  /** The caller shows errors itself. */
  login(email: string, password: string): Observable<AppUser> {
    return this.http
      .post<ApiResponse<Session>>(
        `${this.baseUrl}/login`,
        { email, password },
        { context: new HttpContext().set(SKIP_ERROR_TOAST, true) },
      )
      .pipe(
        map(unwrapData),
        tap((session) => this.store(session)),
        map((session) => session.user),
      );
  }

  /** Signs out the user's other devices; this one continues with the new session. */
  changePassword(currentPassword: string, newPassword: string): Observable<string> {
    return this.http
      .post<ApiResponse<Session>>(
        `${this.baseUrl}/change-password`,
        { currentPassword, newPassword },
        { context: new HttpContext().set(SKIP_ERROR_TOAST, true) },
      )
      .pipe(
        tap((response) => this.store(unwrapData(response))),
        map((response) => response.message ?? 'Password changed.'),
      );
  }

  /** Picks up a name or role changed since signing in. */
  refreshUser(): void {
    this.http.get<ApiResponse<AppUser>>(`${this.baseUrl}/me`, { context: silentRequest() }).subscribe({
      next: (response) => {
        const session = this.session();
        const user = unwrapData(response);
        if (session?.user.id === user.id) this.store({ ...session, user });
      },
      // A rejected session is handled by the auth interceptor; offline, keep what we know.
      error: () => undefined,
    });
  }

  /** Leaves the page first, so a half-filled form can still ask before it is lost. */
  async signOut(): Promise<void> {
    if (await this.router.navigate(['/login'], { state: { signOut: true } })) this.store(null);
  }

  /** The API no longer accepts the session: sign in again, then come back to the same page. */
  sessionRejected(): void {
    this.store(null);
    if (this.router.url.startsWith('/login')) return;
    void this.router.navigate(['/login'], { queryParams: { returnUrl: this.router.url } });
  }

  private store(session: Session | null): void {
    this.session.set(session);
    if (session) localStorage.setItem(SESSION_KEY, JSON.stringify(session));
    else localStorage.removeItem(SESSION_KEY);
  }
}

function isCurrent(session: Session): boolean {
  return Date.parse(session.expiresAt) > Date.now();
}

function readSession(): Session | null {
  try {
    const session = JSON.parse(globalThis.localStorage?.getItem(SESSION_KEY) ?? 'null') as Session | null;
    return session?.token && session.user && isCurrent(session) ? session : null;
  } catch {
    return null;
  }
}
