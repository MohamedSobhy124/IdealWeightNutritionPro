import { HttpInterceptorFn, HttpErrorResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { UiToastService } from '../../shared/ui/ui-toast.service';
import { UI } from '../i18n/ui-text';
import { LocaleService } from '../services/locale.service';

export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  const toast = inject(UiToastService);
  const locale = inject(LocaleService);
  return next(req).pipe(
    catchError((error: HttpErrorResponse) => {
      console.error('[API]', error.status, error.message);
      if (error.status >= 500) {
        // The number is in the server log with the details.
        const reference = (error.error as { reference?: unknown } | null)?.reference;
        const text = locale.pick(UI.serverError.en, UI.serverError.ar);
        toast.error(
          typeof reference === 'string'
            ? `${text} ${locale.pick(UI.errorReference.en, UI.errorReference.ar).replace('{reference}', reference)}`
            : text,
        );
      }
      return throwError(() => error);
    })
  );
};
