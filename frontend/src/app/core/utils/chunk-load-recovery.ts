import { ErrorHandler, Injectable } from '@angular/core';
import { NavigationError } from '@angular/router';

/**
 * After a new publish, a tab opened on the previous version still asks for the old
 * content-hashed chunk files, which no longer exist on the server. The lazy route then
 * fails with "Failed to fetch dynamically imported module". A full page load fetches the
 * new HTML (served with no-cache) and the new chunk names, so reload once.
 */

const RELOAD_KEY = 'iwn-chunk-reload-at';
/** Do not reload again within this window, so a genuinely broken deploy cannot loop. */
const RELOAD_GUARD_MS = 30_000;

const CHUNK_ERROR_PATTERNS = [
  /Failed to fetch dynamically imported module/i, // Chromium
  /error loading dynamically imported module/i, // Firefox
  /Importing a module script failed/i, // Safari
  /Loading chunk [\w-]+ failed/i,
  /ChunkLoadError/i,
];

export function isChunkLoadError(error: unknown): boolean {
  const err = (error as { rejection?: unknown } | null)?.rejection ?? error;
  const text =
    err instanceof Error ? `${err.name}: ${err.message}` : typeof err === 'string' ? err : '';
  return CHUNK_ERROR_PATTERNS.some((pattern) => pattern.test(text));
}

/** Reloads the page (optionally at `url`) once; returns false when the guard blocked it. */
export function reloadForChunkError(url?: string): boolean {
  if (typeof window === 'undefined') return false;

  try {
    const last = Number(sessionStorage.getItem(RELOAD_KEY) ?? 0);
    if (Date.now() - last < RELOAD_GUARD_MS) return false;
    sessionStorage.setItem(RELOAD_KEY, String(Date.now()));
  } catch {
    // Storage blocked (private mode, policy): still reload once.
  }

  if (url) {
    window.location.assign(url);
  } else {
    window.location.reload();
  }
  return true;
}

/** Router hook: reload straight into the page the user was opening. */
export function handleChunkNavigationError(error: NavigationError): void {
  if (isChunkLoadError(error.error)) {
    reloadForChunkError(error.url);
  }
}

/** Fallback for chunk failures outside navigation (e.g. @defer blocks). */
@Injectable()
export class ChunkLoadErrorHandler extends ErrorHandler {
  override handleError(error: unknown): void {
    if (isChunkLoadError(error) && reloadForChunkError()) return;
    super.handleError(error);
  }
}
