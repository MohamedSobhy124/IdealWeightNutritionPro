import { inject } from '@angular/core';
import { CanActivateFn, CanMatchFn, GuardResult, RedirectCommand, Router } from '@angular/router';
import { Observable, catchError, map, of } from 'rxjs';
import { AuthService } from '../services/auth.service';
import { UserProfile } from '../models/auth.models';
import { safeReturnUrl } from '../utils/return-url';

function staffRoles(profile: UserProfile | null): boolean {
  return !!profile && (profile.roles.includes('Admin') || profile.roles.includes('Employee'));
}

function isAdmin(profile: UserProfile | null): boolean {
  return !!profile?.roles.includes('Admin');
}

function isEmployee(profile: UserProfile | null): boolean {
  return !!profile?.roles.includes('Employee');
}

/** Asks the server who is signed in. When it does not answer, nobody is sent away: the page offers another try. */
function withProfile(
  auth: AuthService,
  router: Router,
  url: string,
  decide: (profile: UserProfile) => GuardResult,
): Observable<GuardResult> {
  return auth.loadProfile().pipe(
    map(decide),
    catchError(() =>
      of(
        auth.isAuthenticated()
          ? new RedirectCommand(router.createUrlTree(['/admin/unavailable'], { queryParams: { returnUrl: url } }), { browserUrl: url })
          : signInFirst(router, url),
      ),
    ),
  );
}

/** The sign-in page, which leads back to the page that was asked for. */
function signInFirst(router: Router, returnUrl: string) {
  return router.createUrlTree(['/auth/login'], { queryParams: { returnUrl } });
}

/** Keeps signed-out visits off the admin bundle so the outlet does not flash blank. */
export const staffEntryMatch: CanMatchFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  if (auth.isAuthenticated()) return true;
  return signInFirst(router, router.getCurrentNavigation()?.extractedUrl.toString() ?? '/admin');
};

export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  if (auth.isAuthenticated()) return true;
  return signInFirst(router, state.url);
};

export const anonymousGuard: CanActivateFn = (route) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  if (!auth.isAuthenticated()) return true;
  return router.parseUrl(safeReturnUrl(route.queryParamMap.get('returnUrl')) ?? '/account');
};

export const staffGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  if (!auth.isAuthenticated()) {
    return signInFirst(router, state.url);
  }

  const profile = auth.profile();
  if (staffRoles(profile)) return true;
  if (profile) {
    return router.createUrlTree(['/account']);
  }

  return withProfile(auth, router, state.url, (loaded) =>
    staffRoles(loaded) ? true : router.createUrlTree(['/account']),
  );
};

export const adminOnlyGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  if (!auth.isAuthenticated()) {
    return signInFirst(router, state.url);
  }

  const profile = auth.profile();
  if (isAdmin(profile)) return true;
  if (isEmployee(profile)) {
    return router.createUrlTree(['/admin/orders']);
  }
  if (profile) {
    return router.createUrlTree(['/account']);
  }

  return withProfile(auth, router, state.url, (loaded) => {
    if (isAdmin(loaded)) return true;
    if (isEmployee(loaded)) return router.createUrlTree(['/admin/orders']);
    return router.createUrlTree(['/account']);
  });
};
