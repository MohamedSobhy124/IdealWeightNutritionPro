import { HttpErrorResponse } from '@angular/common/http';

/** The server answered that this does not exist. Anything else is a failure that can be tried again. */
export function isNotFound(error: unknown): boolean {
  return error instanceof HttpErrorResponse && (error.status === 404 || error.status === 400);
}
