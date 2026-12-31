import { isPlatformBrowser } from '@angular/common';
import { HttpErrorResponse, HttpEvent, HttpInterceptorFn, HttpResponse } from '@angular/common/http';
import { inject, PLATFORM_ID } from '@angular/core';
import { Observable, throwError, timer } from 'rxjs';
import { filter, retry, shareReplay, tap, timeout } from 'rxjs/operators';
import { STATIC_PRERENDER } from '../seo/render-target';

/**
 * Build-time only (static prerender). Every prerendered page asks the API for the same shared
 * data (categories, settings, flash prices ...), which quickly exceeds the API's per-IP rate limit.
 *
 * - Identical GETs are fetched once per prerender worker and replayed to later pages.
 * - 429 / 5xx responses are retried with back-off (the API rate-limit window is one minute),
 *   so a throttled request never bakes an error state into a shipped page.
 * - An answer that does not come is asked for again: Angular gives a whole page only 30 seconds.
 *
 * No-op in the browser and for runtime SSR.
 */
const responses = new Map<string, Observable<HttpEvent<unknown>>>();
const RETRY_DELAYS_MS = [3_000, 8_000, 15_000, 30_000, 65_000];
const ANSWER_TIMEOUT_MS = 8_000;

export const prerenderHttpInterceptor: HttpInterceptorFn = (req, next) => {
  if (!STATIC_PRERENDER || isPlatformBrowser(inject(PLATFORM_ID))) {
    return next(req);
  }

  const withRetry = next(req).pipe(
    filter((event) => event instanceof HttpResponse),
    timeout({ first: ANSWER_TIMEOUT_MS }),
    retry({
      count: RETRY_DELAYS_MS.length,
      delay: (error: unknown, attempt: number) => {
        const status = error instanceof HttpErrorResponse ? error.status : 0;
        const transient = status === 0 || status === 429 || status >= 500;
        if (!transient) return throwError(() => error);
        const retryAfter = error instanceof HttpErrorResponse ? Number(error.headers.get('Retry-After')) : NaN;
        const wait = Number.isFinite(retryAfter) && retryAfter > 0 ? retryAfter * 1000 : RETRY_DELAYS_MS[attempt - 1];
        console.warn(`[prerender] ${status || 'no answer'}: ${req.urlWithParams}, again in ${wait / 1000} s`);
        return timer(wait);
      },
    })
  );

  if (req.method !== 'GET') {
    return withRetry;
  }

  const key = `${req.urlWithParams}|${req.headers.get('Accept-Language') ?? ''}`;
  const cached = responses.get(key);
  if (cached) {
    return cached;
  }

  const shared = withRetry.pipe(
    tap({ error: () => responses.delete(key) }),
    shareReplay({ bufferSize: 1, refCount: false })
  );
  responses.set(key, shared);
  return shared;
};
