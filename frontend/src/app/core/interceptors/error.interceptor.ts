import { HttpInterceptorFn, HttpErrorResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { UiToastService } from '../../shared/ui/ui-toast.service';
import { LocaleService } from '../services/locale.service';

export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  const toast = inject(UiToastService);
  const locale = inject(LocaleService);
  return next(req).pipe(
    catchError((error: HttpErrorResponse) => {
      console.error('[API]', error.status, error.message);
      if (error.status >= 500) {
        toast.error(
          locale.pick('Something went wrong on our side. Please try again.', 'حدث خطأ ما من جهتنا، يرجى المحاولة لاحقًا.')
        );
      }
      return throwError(() => error);
    })
  );
};
