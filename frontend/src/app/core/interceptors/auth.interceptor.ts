import { HttpErrorResponse, HttpEvent, HttpHandlerFn, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Observable, catchError, of, switchMap, throwError } from 'rxjs';
import { AuthService } from '../services/auth.service';

const AUTH_ROUTES = ['/auth/login', '/auth/register', '/auth/refresh', '/auth/logout', '/auth/external/exchange'];

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const isAuthRoute = AUTH_ROUTES.some((route) => req.url.includes(route));

  // Public endpoints treat an out-of-date token as "guest" (an empty cart), so renew it first.
  if (!isAuthRoute && auth.needsRenewal()) {
    return auth.refresh().pipe(
      catchError((error) => {
        auth.handleRefreshError(error);
        return of(undefined);
      }),
      switchMap(() => send(req, next, auth, isAuthRoute)),
    );
  }
  return send(req, next, auth, isAuthRoute);
};

function send(
  req: HttpRequest<unknown>,
  next: HttpHandlerFn,
  auth: AuthService,
  isAuthRoute: boolean,
): Observable<HttpEvent<unknown>> {
  const token = auth.accessToken();
  const authedReq =
    token && !isAuthRoute
      ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } })
      : req;

  return next(authedReq).pipe(
    catchError((error: HttpErrorResponse) => {
      // Only a rejected bearer token means the session is dead; anonymous 401s are the caller's business.
      if (error.status !== 401 || isAuthRoute || !token) {
        return throwError(() => error);
      }

      if (!auth.refreshToken()) {
        auth.expireSession();
        return throwError(() => error);
      }

      return auth.refresh().pipe(
        catchError((refreshError) => {
          auth.handleRefreshError(refreshError);
          return throwError(() => refreshError);
        }),
        switchMap(() => {
          const retry = req.clone({
            setHeaders: { Authorization: `Bearer ${auth.accessToken()}` },
          });
          return next(retry).pipe(
            catchError((retryError: HttpErrorResponse) => {
              if (retryError.status === 401) auth.expireSession();
              return throwError(() => retryError);
            }),
          );
        }),
      );
    })
  );
}
