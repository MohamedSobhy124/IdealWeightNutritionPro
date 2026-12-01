import { HttpInterceptorFn, HttpErrorResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from '../services/auth.service';

const AUTH_ROUTES = ['/auth/login', '/auth/register', '/auth/refresh', '/auth/logout', '/auth/external/exchange'];

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const token = auth.accessToken();

  const isAuthRoute = AUTH_ROUTES.some((route) => req.url.includes(route));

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
          auth.expireSession();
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
};
