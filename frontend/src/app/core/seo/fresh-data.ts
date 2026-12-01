import { isPlatformBrowser } from '@angular/common';
import { Router } from '@angular/router';
import { STATIC_PRERENDER } from './render-target';

/**
 * Prerendered pages hydrate from data captured at build time (HTTP transfer cache). For
 * price/stock-sensitive pages, re-fetch once in the browser — only for the page the visitor
 * landed on (the first navigation), since later client navigations already hit the API.
 * Callers must fetch with the transfer cache disabled.
 */
export function shouldRefreshAfterHydration(platformId: object, router: Router): boolean {
  return STATIC_PRERENDER && isPlatformBrowser(platformId) && !router.navigated;
}
