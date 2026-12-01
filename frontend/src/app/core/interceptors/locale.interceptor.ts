import { HttpErrorResponse, HttpInterceptorFn, HttpResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, map, throwError } from 'rxjs';
import { translateApiMessageToArabic } from '../i18n/api-messages';
import { LocaleService } from '../services/locale.service';

/** Response fields that carry human-readable text from the API. */
const MESSAGE_FIELDS = ['message', 'error', 'promoMessage'] as const;

/**
 * Sends the reader's language to the API and, because the API answers in English, translates the
 * known message sentences in its replies (success notes and errors) when the site is in Arabic.
 */
export const localeInterceptor: HttpInterceptorFn = (req, next) => {
  const locale = inject(LocaleService);
  return next(
    req.clone({
      setHeaders: {
        'Accept-Language': locale.locale(),
      },
    })
  ).pipe(
    map((event) => {
      if (!(event instanceof HttpResponse) || !locale.isArabic()) return event;
      const body = translateMessages(event.body);
      return body === event.body ? event : event.clone({ body });
    }),
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || !locale.isArabic()) return throwError(() => error);
      const body = translateMessages(error.error);
      if (body === error.error) return throwError(() => error);
      return throwError(
        () =>
          new HttpErrorResponse({
            error: body,
            headers: error.headers,
            status: error.status,
            statusText: error.statusText,
            url: error.url ?? undefined,
          })
      );
    })
  );
};

/** Copy of `body` with its message fields in Arabic; the same object when nothing changed. */
function translateMessages(body: unknown): unknown {
  if (!body || typeof body !== 'object' || Array.isArray(body)) return body;
  const source = body as Record<string, unknown>;
  let changed = false;
  const copy: Record<string, unknown> = { ...source };

  const tr = (value: unknown): unknown => {
    if (typeof value !== 'string') return value;
    const ar = translateApiMessageToArabic(value);
    if (ar === null) return value;
    changed = true;
    return ar;
  };

  for (const field of MESSAGE_FIELDS) {
    if (field in copy) copy[field] = tr(copy[field]);
  }

  // FastEndpoints / ASP.NET: errors is a string[] or { field: string[] }.
  const errors = copy['errors'];
  if (Array.isArray(errors)) {
    copy['errors'] = errors.map(tr);
  } else if (errors && typeof errors === 'object') {
    copy['errors'] = Object.fromEntries(
      Object.entries(errors as Record<string, unknown>).map(([key, value]) => [
        key,
        Array.isArray(value) ? value.map(tr) : tr(value),
      ])
    );
  }

  return changed ? copy : body;
}
