import { HttpErrorResponse, HttpInterceptorFn, HttpResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { Observable, catchError, from, map, of, switchMap, throwError } from 'rxjs';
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
    switchMap((event) => {
      if (!(event instanceof HttpResponse) || !locale.isArabic()) return of(event);
      return inArabic(event.body).pipe(map((body) => (body === event.body ? event : event.clone({ body }))));
    }),
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || !locale.isArabic()) return throwError(() => error);
      return inArabic(error.error).pipe(
        switchMap((body) =>
          throwError(() =>
            body === error.error
              ? error
              : new HttpErrorResponse({
                  error: body,
                  headers: error.headers,
                  status: error.status,
                  statusText: error.statusText,
                  url: error.url ?? undefined,
                })
          )
        )
      );
    })
  );
};

type Translate = (message: string) => string | null;

/**
 * The Arabic sentences are a large file that most visits never need, so it is fetched with the first
 * reply that has a message. If that fails, the message stays in English: better than no message.
 */
function inArabic(body: unknown): Observable<unknown> {
  if (!hasMessage(body)) return of(body);
  return from(
    import('../i18n/api-messages').then(
      (file) => translateMessages(body, file.translateApiMessageToArabic),
      () => body
    )
  );
}

function hasMessage(body: unknown): body is Record<string, unknown> {
  if (!body || typeof body !== 'object' || Array.isArray(body)) return false;
  const source = body as Record<string, unknown>;
  return !!source['errors'] || MESSAGE_FIELDS.some((field) => !!source[field] && typeof source[field] === 'string');
}

/** Copy of `body` with its message fields in Arabic; the same object when nothing changed. */
function translateMessages(source: Record<string, unknown>, translate: Translate): Record<string, unknown> {
  let changed = false;
  const copy: Record<string, unknown> = { ...source };

  const tr = (value: unknown): unknown => {
    if (typeof value !== 'string') return value;
    const ar = translate(value);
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

  return changed ? copy : source;
}
