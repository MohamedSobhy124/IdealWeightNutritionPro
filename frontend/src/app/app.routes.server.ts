import { PrerenderFallback, RenderMode, ServerRoute } from '@angular/ssr';
import { environment } from '../environments/environment';
import { CONTENT_PAGES } from './core/i18n/content-pages';
import { STATIC_PRERENDER } from './core/seo/render-target';

/**
 * Two server strategies share this file (selected by `core/seo/render-target.ts`):
 *
 * - Runtime SSR (Render / Node, `STATIC_PRERENDER = false`): storefront pages are rendered
 *   per request so content is always fresh.
 * - Static prerender (SmarterASP / IIS, `STATIC_PRERENDER = true`): every public, indexable
 *   URL is rendered to HTML at build time from the live API. Re-publish after catalogue changes.
 *
 * Auth, cart, checkout, account and admin are always client-rendered (and `noindex`).
 */

const PUBLIC_STATIC_PATHS = ['', 'shop', 'offers', 'blog', 'services', 'flash-sales', 'combos'];

const RETRY_DELAYS_MS = [3_000, 8_000, 15_000, 30_000, 65_000];

/** GET with back-off for 429 / 5xx (the API rate limit is per IP per minute). */
async function fetchJson<T>(path: string): Promise<T> {
  const url = `${environment.apiBaseUrl.replace(/\/$/, '')}/${path}`;
  for (let attempt = 0; ; attempt++) {
    let status = 0;
    try {
      const response = await fetch(url, { headers: { Accept: 'application/json' }, signal: AbortSignal.timeout(8_000) });
      if (response.ok) return (await response.json()) as T;
      status = response.status;
    } catch {
      status = 0; // network error
    }
    const transient = status === 0 || status === 429 || status >= 500;
    if (!transient || attempt >= RETRY_DELAYS_MS.length) {
      throw new Error(`Prerender: GET ${url} failed with HTTP ${status}. The live API must be reachable at build time.`);
    }
    await new Promise((resolve) => setTimeout(resolve, RETRY_DELAYS_MS[attempt]));
  }
}

async function productSlugs(): Promise<{ slug: string }[]> {
  const slugs: string[] = [];
  let page = 1;
  let totalPages = 1;
  do {
    const result = await fetchJson<{ items: { slug: string }[]; totalPages: number }>(
      `products?page=${page}&pageSize=100`
    );
    slugs.push(...result.items.map((item) => item.slug).filter(Boolean));
    totalPages = result.totalPages;
    page++;
  } while (page <= totalPages && page <= 100);
  return [...new Set(slugs)].map((slug) => ({ slug }));
}

async function ids(path: string): Promise<{ id: string }[]> {
  const items = await fetchJson<{ id: number }[]>(path);
  return items.map((item) => ({ id: String(item.id) }));
}

const prerenderRoutes: ServerRoute[] = [
  ...PUBLIC_STATIC_PATHS.map((path) => ({ path, renderMode: RenderMode.Prerender }) as ServerRoute),
  {
    path: 'product/:slug',
    renderMode: RenderMode.Prerender,
    fallback: PrerenderFallback.Client,
    getPrerenderParams: productSlugs,
  },
  {
    path: 'blog/:slug',
    renderMode: RenderMode.Prerender,
    fallback: PrerenderFallback.Client,
    getPrerenderParams: async () =>
      (await fetchJson<{ slug: string }[]>('blog')).map((post) => ({ slug: post.slug })),
  },
  {
    path: 'services/:id',
    renderMode: RenderMode.Prerender,
    fallback: PrerenderFallback.Client,
    getPrerenderParams: () => ids('services'),
  },
  {
    path: 'combos/:id',
    renderMode: RenderMode.Prerender,
    fallback: PrerenderFallback.Client,
    getPrerenderParams: () => ids('combo-offers'),
  },
  {
    path: 'flash-sales/:id',
    renderMode: RenderMode.Prerender,
    fallback: PrerenderFallback.Client,
    getPrerenderParams: () => ids('flash-sales'),
  },
  {
    path: 'page/:slug',
    renderMode: RenderMode.Prerender,
    fallback: PrerenderFallback.Client,
    getPrerenderParams: async () => Object.keys(CONTENT_PAGES).map((slug) => ({ slug })),
  },
  { path: '**', renderMode: RenderMode.Client },
];

const ssrRoutes: ServerRoute[] = [
  { path: '', renderMode: RenderMode.Server },
  { path: 'shop', renderMode: RenderMode.Server },
  { path: 'offers', renderMode: RenderMode.Server },
  { path: 'blog', renderMode: RenderMode.Server },
  { path: 'blog/**', renderMode: RenderMode.Server },
  { path: 'services', renderMode: RenderMode.Server },
  { path: 'services/**', renderMode: RenderMode.Server },
  { path: 'flash-sales', renderMode: RenderMode.Server },
  { path: 'flash-sales/**', renderMode: RenderMode.Server },
  { path: 'combos', renderMode: RenderMode.Server },
  { path: 'combos/**', renderMode: RenderMode.Server },
  { path: 'product/**', renderMode: RenderMode.Server },
  { path: 'page/**', renderMode: RenderMode.Server },
  { path: '**', renderMode: RenderMode.Client },
];

export const serverRoutes: ServerRoute[] = STATIC_PRERENDER ? prerenderRoutes : ssrRoutes;
