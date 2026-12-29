import { Signal, afterNextRender, computed, inject, signal } from '@angular/core';
import { AuthService } from '../services/auth.service';

/**
 * False on the server and for the first draw in the browser, true from then on.
 *
 * What only the browser knows (who is signed in, what this tab stored) must wait for this before it
 * swaps one `@if` block for another. Otherwise Angular keeps the block of the server's page next to the
 * new one until the page has no timers left, which in this shop is never.
 */
export function afterFirstDraw(): Signal<boolean> {
  const drawn = signal(false);
  afterNextRender(() => drawn.set(true));
  return drawn.asReadonly();
}

/** Signed in, for blocks that show guests something else (`@if (signedIn()) … @else …`). */
export function signedInView(): Signal<boolean> {
  const auth = inject(AuthService);
  const drawn = afterFirstDraw();
  return computed(() => drawn() && auth.isAuthenticated());
}
