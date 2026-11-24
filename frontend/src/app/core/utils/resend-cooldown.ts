import { DestroyRef, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';

/** Server-side minimum gap between verification-code emails (OtpService.SendCooldown). */
export const OTP_RESEND_SECONDS = 60;

/**
 * Countdown for "Send code" buttons. Call from a component field initializer (needs DestroyRef).
 * `remaining()` is the number of seconds left; 0 means the button can be used.
 */
export function createResendCooldown() {
  const remaining = signal(0);
  let timer: ReturnType<typeof setInterval> | undefined;

  const stop = () => {
    if (timer !== undefined) {
      clearInterval(timer);
      timer = undefined;
    }
  };

  const start = (seconds: number) => {
    stop();
    remaining.set(Math.max(0, Math.ceil(seconds)));
    if (remaining() === 0) return;
    timer = setInterval(() => {
      const next = remaining() - 1;
      remaining.set(Math.max(0, next));
      if (next <= 0) stop();
    }, 1000);
  };

  inject(DestroyRef).onDestroy(stop);

  return { remaining: remaining.asReadonly(), start };
}

/** Seconds to wait from a 429 response (body `retryAfterSeconds` or the Retry-After header), else 0. */
export function apiRetryAfterSeconds(error: unknown): number {
  if (!(error instanceof HttpErrorResponse) || error.status !== 429) return 0;

  const fromBody = (error.error as { retryAfterSeconds?: unknown } | null)?.retryAfterSeconds;
  if (typeof fromBody === 'number' && fromBody > 0) return fromBody;

  const fromHeader = Number(error.headers?.get('Retry-After'));
  return Number.isFinite(fromHeader) && fromHeader > 0 ? fromHeader : 0;
}
