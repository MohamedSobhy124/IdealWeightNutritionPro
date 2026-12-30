/**
 * What a page of the shop may load and run. A script that got into a page some other way (a review, a
 * product text, a copied link) is not on this list, so the browser refuses it.
 *
 * The static site sends the same policy from deploy/smarterasp/web.config. scripts/apply-csp.mjs
 * compares the two, and the hashes with the built pages, after every static build.
 */
export const CONTENT_SECURITY_POLICY = [
  "default-src 'self'",
  // The hashes, in this order: the two short scripts in index.html, the onload of Angular's inlined
  // styles, Angular's script that remembers clicks made while a page starts, and EVENT_REPLAY below.
  "script-src 'self' 'unsafe-hashes' 'sha256-9daxqmEIPAoxgF8F5f+CDUcfN0YU/3oNHIVnlbf4R0o=' 'sha256-GF2AhWjIxj9W+j2EdjwY9kl0mFcDjHyGGMEUbHg7COM=' 'sha256-MhtPZXr7+LpJUY5qtMutB+qWfQtMaPccfe7QXtCcEYc=' 'sha256-VM2mZqyEQZoLzoTrp5EigFvzQ0+f1wSeBuoOn95WHCg=' 'sha256-MXsgGicAjbIIWK9GqBkg60lnbJj9X/fpvNchv1PpxlA=' https://*.geidea.ae https://*.geidea.net",
  "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com",
  "font-src 'self' data: https://fonts.gstatic.com",
  "img-src 'self' data: blob: https:",
  "media-src 'self' data: blob: https:",
  "connect-src 'self' https: wss:",
  // Maps, the Geidea payment window and the bank pages it opens.
  "frame-src 'self' https:",
  "form-action 'self' https:",
  "object-src 'none'",
  "base-uri 'self'",
  "frame-ancestors 'self'",
].join('; ');

/**
 * Angular ends every rendered page with a line that names the events of that page. A hash allows one
 * exact text only, so all pages get this one line with all the events the shop uses.
 */
export const EVENT_REPLAY =
  'window.__jsaction_bootstrap(document.body,"ng",["click","pointerdown","pointerup","submit","input","change","keydown","focusin","focusout","compositionstart","compositionend","paste","mousedown","select"],["focus","blur","load","error"]);';

const EVENT_REPLAY_OF_PAGE = /window\.__jsaction_bootstrap\(document\.body,"ng",(\[[a-z",]*\]),(\[[a-z",]*\])\);/;

export function useSharedEventReplay(html: string): string {
  return html.replace(EVENT_REPLAY_OF_PAGE, (line, bubbling: string, capturing: string) => {
    const events = [...JSON.parse(bubbling), ...JSON.parse(capturing)] as string[];
    return events.every((event) => EVENT_REPLAY.includes(`"${event}"`)) ? EVENT_REPLAY : line;
  });
}

export const SECURITY_HEADERS: Readonly<Record<string, string>> = {
  'Content-Security-Policy': CONTENT_SECURITY_POLICY,
  'X-Content-Type-Options': 'nosniff',
  'Referrer-Policy': 'strict-origin-when-cross-origin',
};
