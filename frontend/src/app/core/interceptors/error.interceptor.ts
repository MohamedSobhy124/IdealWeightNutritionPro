import { HttpContext, HttpContextToken, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { UiToastService } from '../../shared/ui/ui-toast.service';
import { UI } from '../i18n/ui-text';
import { LocaleService } from '../services/locale.service';
import { apiErrorBody } from '../utils/api-error';

const QUIET = new HttpContextToken(() => false);

/** For requests that repeat by themselves or show their own errors: no general message on top. */
export const quietly = () => new HttpContext().set(QUIET, true);

export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  const toast = inject(UiToastService);
  const locale = inject(LocaleService);
  return next(req).pipe(
    catchError((error: HttpErrorResponse) => {
      console.error('[API]', error.status, error.message);
      if (error.status >= 500 && !req.context.get(QUIET)) {
        // The number is in the server log with the details.
        const reference = apiErrorBody(error)?.reference;
        const text = locale.pick(UI.serverError.en, UI.serverError.ar);
        toast.error(
          reference
            ? `${text} ${locale.pick(UI.errorReference.en, UI.errorReference.ar).replace('{reference}', reference)}`
            : text,
        );
      }
      return throwError(() => error);
    })
  );
};
