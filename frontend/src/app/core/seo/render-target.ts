/**
 * `false` for runtime SSR (Render / Node) — HTML is generated per request, so data is fresh.
 * The SmarterASP builds replace this file with `render-target.static.ts` (`true`): pages are
 * prerendered at build time and served as static files by IIS.
 */
export const STATIC_PRERENDER = false;
