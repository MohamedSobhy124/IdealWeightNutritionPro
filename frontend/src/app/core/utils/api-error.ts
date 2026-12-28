import { HttpErrorResponse } from '@angular/common/http';

/** The one shape of the API's error answers (ApiError.cs). */
export interface ApiErrorBody {
  statusCode: number;
  /** The first of the sentences below. */
  message: string;
  /** Sentences by request field; "generalErrors" holds those about the whole request. */
  errors: Record<string, string[]>;
  /** Only with an unexpected error: the number of its details in the server log. */
  reference?: string;
  /** Only when the caller has to wait. */
  retryAfterSeconds?: number;
}

/** What the API said about an error; undefined when it did not answer or something else did. */
export function apiErrorBody(error: unknown): Partial<ApiErrorBody> | undefined {
  // Without a connection there is no status, and "error" is the browser's own: "Failed to fetch".
  const body: unknown = error instanceof HttpErrorResponse && error.status ? error.error : undefined;
  return body && typeof body === 'object' ? body : undefined;
}

/** The sentence to show for a failed request. Unexpected errors say nothing useful, so the screen's own words are used. */
export function apiErrorMessage(error: unknown, fallback: string): string {
  const body = apiErrorBody(error);
  if (!body || body.reference) return fallback;
  return Object.values(body.errors ?? {}).flat()[0] || body.message || fallback;
}
