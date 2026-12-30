import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '../core/services/auth.service';

/** Signed-in users only; others sign in first and then continue to the page they wanted. */
export const authGuard: CanActivateFn = (_route, state) => {
  if (inject(AuthService).isSignedIn()) return true;
  return inject(Router).createUrlTree(['/login'], {
    queryParams: state.url === '/' ? {} : { returnUrl: state.url },
  });
};

/** Super admins only. The API checks this too. */
export const superAdminGuard: CanActivateFn = () =>
  inject(AuthService).isSuperAdmin() || inject(Router).createUrlTree(['/dashboard']);

/** The login page is for signed-out users, or for signing out (see AuthService.signOut). */
export const loginPageGuard: CanActivateFn = () => {
  const router = inject(Router);
  if (router.currentNavigation()?.extras.state?.['signOut']) return true;
  return inject(AuthService).isSignedIn() ? router.createUrlTree(['/dashboard']) : true;
};
