import { DestroyRef, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { Observable, Subject, map, startWith, switchMap } from 'rxjs';

/**
 * For a page that shows the record named in its address. `follow` runs the request for that record,
 * again when the address changes or after `retry`, and drops an answer that arrives too late: for
 * the previous record, or after the page was left. The request must handle its own errors.
 */
export function recordPage(param: string) {
  const params = inject(ActivatedRoute).paramMap;
  const destroyRef = inject(DestroyRef);
  const again = new Subject<void>();
  return {
    follow(request: (key: string | null) => Observable<unknown>): void {
      params
        .pipe(
          map((values) => values.get(param)),
          switchMap((key) => again.pipe(startWith(undefined), map(() => key))),
          switchMap(request),
          takeUntilDestroyed(destroyRef),
        )
        .subscribe();
    },
    retry: () => again.next(),
  };
}
