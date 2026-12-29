/**
 * Pages that depend on who is signed in. The server cannot know that, so it would draw them for a
 * guest, and parts of that guest page would stay on screen. Every `seoNoIndex` route belongs here.
 */
const BROWSER_ONLY_PAGES: RegExp[] = [
  /^\/(?:auth|account|admin)(?:\/.*)?$/,
  /^\/(?:cart|checkout|wishlist|track|newsletter\/unsubscribe)\/?$/,
  /^\/order\/confirmation\/[^/]+\/?$/,
  /^\/orders\/[^/]+\/return\/?$/,
  /^\/returns\/[^/]+\/?$/,
];

/** True when the server sends the empty start page and leaves the drawing to the browser. */
export function isBrowserOnlyPage(pathname: string): boolean {
  return BROWSER_ONLY_PAGES.some((page) => page.test(pathname));
}
