import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { authGuard, loginPageGuard, superAdminGuard } from '../../guards/auth.guard';
import { Session, UserRole } from '../../models/auth.models';
import { authInterceptor } from '../http/interceptors';
import { AuthService } from './auth.service';

@Component({ template: '' })
class Blank {}

function session(role: UserRole = 'User', expiresInMs = 60_000): Session {
  return {
    token: 'the-token',
    expiresAt: new Date(Date.now() + expiresInMs).toISOString(),
    user: { id: 1, fullName: 'Asha', email: 'asha@example.com', role, isActive: true, lastLoginAt: null, createdAt: '' },
  };
}

describe('Sign-in', () => {
  let http: HttpTestingController;

  function setup(stored?: Session): { auth: AuthService; router: Router } {
    localStorage.clear();
    if (stored) localStorage.setItem('auth.session', JSON.stringify(stored));
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'login', component: Blank, canActivate: [loginPageGuard] },
          { path: 'dashboard', component: Blank, canActivate: [authGuard] },
          { path: 'clients', component: Blank, canActivate: [authGuard] },
          { path: 'users', component: Blank, canActivate: [authGuard, superAdminGuard] },
        ]),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    return { auth: TestBed.inject(AuthService), router: TestBed.inject(Router) };
  }

  afterEach(() => {
    http.verify();
    localStorage.clear();
  });

  it('stores the session and sends its token to the API only', () => {
    const { auth } = setup();
    auth.login('asha@example.com', 'secret-pass').subscribe();
    const login = http.expectOne('/api/auth/login');
    expect(login.request.headers.has('Authorization')).toBe(false);
    login.flush({ success: true, data: session() });
    expect(auth.user()?.fullName).toBe('Asha');

    const client = TestBed.inject(HttpClient);
    client.get('/api/clients').subscribe();
    client.get('https://example.com/x').subscribe();
    expect(http.expectOne('/api/clients').request.headers.get('Authorization')).toBe('Bearer the-token');
    expect(http.expectOne('https://example.com/x').request.headers.has('Authorization')).toBe(false);
  });

  it('sends signed-out users to the login page and remembers where they were going', async () => {
    const { router } = setup();
    await router.navigateByUrl('/clients?page=2');
    expect(router.url).toBe('/login?returnUrl=%2Fclients%3Fpage%3D2');
  });

  it('ignores an expired stored session', () => {
    expect(setup(session('User', -1000)).auth.isSignedIn()).toBe(false);
  });

  it('keeps ordinary users out of the Users page', async () => {
    const { router } = setup(session('User'));
    await router.navigateByUrl('/users');
    expect(router.url).toBe('/dashboard');
  });

  it('lets super admins open the Users page', async () => {
    const { router } = setup(session('SuperAdmin'));
    await router.navigateByUrl('/users');
    expect(router.url).toBe('/users');
  });

  it('signs out when the API rejects the session', async () => {
    const { auth, router } = setup(session());
    await router.navigateByUrl('/clients');
    TestBed.inject(HttpClient).get('/api/clients').subscribe({ error: () => undefined });
    http.expectOne('/api/clients').flush({ success: false }, { status: 401, statusText: 'Unauthorized' });
    await vi.waitFor(() => expect(router.url).toBe('/login?returnUrl=%2Fclients'));
    expect(auth.isSignedIn()).toBe(false);
    expect(localStorage.getItem('auth.session')).toBeNull();
  });

  it('signs out from the menu, and skips the login page while signed in', async () => {
    const { auth, router } = setup(session());
    await router.navigateByUrl('/login');
    expect(router.url).toBe('/dashboard');
    await auth.signOut();
    expect(router.url).toBe('/login');
    expect(auth.isSignedIn()).toBe(false);
  });
});
