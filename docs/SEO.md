# SEO — Ideal Weight Nutrition storefront

Status as of 2026-12-01. Covers the Angular 19 storefront (`frontend/`), the .NET API SEO endpoints
(`backend/`) and the SmarterASP / IIS deployment (`frontend/deploy/smarterasp/web.config`,
`scripts/publish-smarterasp.mjs`). No ranking is promised: positions depend on competition, content
quality, authority and relevance. This work removes the technical blockers and gives every public page
a clear search purpose.

---

## 1. Audit findings (before this work)

| # | Priority | Finding |
|---|----------|---------|
| 1 | P0 | Production (SmarterASP IIS) served the Angular app as a **client-only SPA** (`ssr: false`). Crawlers received the same empty Arabic shell, title and description for every URL. |
| 2 | P0 | Public pages skipped data loading on the server (`if (!isPlatformBrowser) return`), so even the Render SSR build rendered empty product, blog, service and offer pages. |
| 3 | P0 | The Render SSR server (`server.ts`) had no `allowedHosts`, so Angular **fell back to client rendering for every request**. SSR never produced HTML. |
| 4 | P0 | Canonical URLs: during server rendering, `/shop`, `/offers` etc. got the **home page** as canonical (`window` fallback). The production `siteUrl` was the temporary `*.ftempurl.com` host. |
| 5 | P0 | `sitemap.xml` / `robots.txt` were **302-redirected to another host** (the API). The sitemap had fabricated `lastmod` dates, pointed at the temp host, listed expired flash sales and combos, and used `?culture=ar` as the Arabic alternate (not the canonical URL). |
| 6 | P1 | No `noindex` on private pages (cart, checkout, auth, account, admin, wishlist, confirmations). The 404 page was indexable (soft 404). |
| 7 | P1 | English was **not indexable at all**: the language lived only in `localStorage`. No hreflang, no `og:locale`. |
| 8 | P1 | Service, combo and flash-sale pages set no title or meta. The shop, offers, services and combos lists shared the generic description. |
| 9 | P1 | Structured data existed only on home. The Organization logo pointed to a missing `/assets/logo.svg`. No Product, Offer, BreadcrumbList, BlogPosting or Service schema. |
| 10 | P1 | Legacy MVC URLs (`/Customer/Home/Details/<slug>` …) are what Google has indexed for `idealweightnutrition.ae`. On IIS they were only redirected **client-side** (HTTP 200). |
| 11 | P2 | Chart.js (~236 kB) and the SignalR client (~57 kB) were in the **initial** storefront bundle. |
| 12 | P2 | Product LCP image had no priority hint. The Material Icons font had no `font-display`. No web manifest or theme-color. |
| 13 | P2 | No response compression on the API. No caching rules on the storefront. |
| 14 | P3 | No analytics hook, no SEO documentation. |

## 2. What was implemented

### Rendering and crawlability
- **Build-time prerendering for IIS** (`outputMode: "static"`). Every public, indexable URL is rendered to
  HTML from the live API:
  - home, shop, offers, blog, services, flash-sales, combos
  - all products, blog posts, services, active combos and flash sales
  - the 6 content pages
  - 71 routes per language today.
- **English alternates**: a second build (`smarterasp-en`) emits English HTML. The publish script places it in
  `/_en/`, and `web.config` serves it for `?culture=en`. Direct `/_en/` requests return 404.
- Client-only routes (cart, checkout, account, admin) get `index.csr.html`, never the prerendered home page.
- **Render SSR fixed**: `allowedHosts` now includes the canonical domains, `*.onrender.com` and `localhost`, plus an
  optional `ALLOWED_HOSTS` env var. The server also renders English for `?culture=en`.
- **Data on the server**: public pages now load their data during prerender/SSR. A build-only HTTP interceptor
  dedupes identical API calls and backs off on HTTP 429, so the API rate limit can never bake an error page into
  the output.
- **Live price and stock**: product, combo and flash-sale pages re-fetch once in the browser after hydrating a
  prerendered page, so shoppers never act on build-time prices.
- **Post-build SEO gate** (`npm run verify:prerender`). The publish fails if any prerendered page:
  - lacks a title, description or canonical, or has a canonical on the wrong host
  - lacks the hreflang trio
  - is `noindex`
  - does not have exactly one `<h1>`
  - has invalid JSON-LD or a title duplicated on another page

### Technical SEO
- `SeoService` owns the document head and works on the server and in the browser:
  - unique title and meta description
  - `robots` (`index,follow,max-image-preview:large` or `noindex,follow`)
  - self-referencing canonical per language
  - hreflang `ar` / `en` / `x-default`
  - Open Graph (title, description, url, type, image, image:alt, locale, locale:alternate)
  - Twitter card
- Route data `seoNoIndex` covers cart, checkout, auth/\*, account/\*, admin/\*, wishlist, track, order
  confirmation, returns, service checkout/confirmation, newsletter unsubscribe and the 404 page. Noindex pages emit
  no canonical or alternates.
- Shop listing rules:
  - a single category or brand is an indexable landing page, with its own title, description, H1, canonical
    `/shop?categoryId=N` and breadcrumbs
  - search, sort and multi-filter combinations are `noindex,follow`
  - pagination keeps a self canonical with `page`
- Unique titles and descriptions (en + ar) for home, offers, flash sales, combos, services and blog. Product titles
  are brand-qualified when the brand isn't already in the name.
- Canonical domain `https://idealweightnutrition.ae` (`environment.prod.ts`, `appsettings.Production.json`).
- `web.config`:
  - HTTPS 301
  - `www` → apex 301
  - **301s for every legacy MVC URL**, mirroring `src/legacy-redirects.ts`
  - trailing-slash policy: `/x/` → `/x`
  - prerender routing without IIS courtesy redirects
  - `X-Robots-Tag: noindex, nofollow` on `*.ftempurl.com` temporary hosts
- `sitemap.xml` (API):
  - only public pages, with active-window rules matching the public API
  - one `<url>` per language, each carrying the full hreflang set
  - `lastmod` only from real dates (blog modified/published, service updated/created, promotion start)
  - no `changefreq` or `priority` (Google ignores them)
  - the publish script copies it to the storefront root, so it's served from the canonical host
- `robots.txt`:
  - disallows private areas, `/api/`, and search/sort permutations
  - absolute `Sitemap:` line
  - the existing crawl-delay for Ahrefs/Semrush is kept
  - robots.txt is not a security control: private pages are also behind auth and carry `noindex`
- API host: `X-Robots-Tag: noindex, nofollow` on `/api`, `/swagger` and `/hubs`.

### Structured data (JSON-LD, `core/seo/structured-data.ts`)

| Page | Schema |
|------|--------|
| All pages | `Organization` (name, alternateName, logo, phone, email, city/region/country — copied from `SiteSettings:Business`, nothing invented), `WebSite` with `SearchAction` → `/shop?search=` |
| Product | `Product` + `Offer`, or `AggregateOffer` for variants (AED, InStock/OutOfStock from live stock), brand, category, SKU, images. `AggregateRating` **only when the product has real reviews** (matches the on-page rating), plus `BreadcrumbList` |
| Combo | `Product` + `Offer` (a combo is sold as one bundle at one price), `BreadcrumbList` |
| Flash sale | `ItemList` of the products on sale, `BreadcrumbList` |
| Blog post | `BlogPosting` (headline, image, datePublished, author name from the CMS, else the organization), `BreadcrumbList` |
| Service | `Service` + `Offer` (when priced), provider = organization, `BreadcrumbList` |
| Lists (home best sellers, shop, blog, services, combos, flash sales) | `ItemList` |

These types are intentionally **not** used:
- `FAQPage`: no FAQ content exists. Google limits FAQ rich results to authoritative government and health sites.
- `LocalBusiness`: no verified street address or opening hours in config. Add it once those are confirmed.
- `ProductGroup`: variants have no per-variant URLs.
- `Review`: individual reviews aren't on the server-rendered page yet.
- `sameAs`: no social profile URLs are configured.

### Performance (Core Web Vitals)
- Chart.js moved out of the storefront: `provideCharts` is now admin-route scoped and the chart component is no
  longer re-exported from the shared UI barrel. The SignalR client is lazy-loaded for signed-in users only.
  **Initial storefront JS went from 960 kB to 681 kB raw (−29%)**, measured on the build output's static import graph.
- Product gallery: first image `loading="eager"` + `fetchpriority="high"`, other slides and thumbnails lazy,
  `decoding="async"`.
- Prerendered HTML includes inlined critical CSS (Angular "beasties"), so first paint no longer waits for JS.
- Material Icons font: `display=block` (no ligature text flash). Added `theme-color`, `manifest.webmanifest` and
  `apple-touch-icon`.
- IIS: static and dynamic compression on. Hashed bundles get `Cache-Control: public, max-age=31536000, immutable`.
  HTML gets `no-cache`.
- API: Brotli/Gzip response compression, applied only to anonymous GETs (no secrets in compressed responses,
  which avoids BREACH-style attacks).

### Social and analytics
- Every indexable page has OG and Twitter title, description, URL, image and image alt. The fallback image is
  `/images/logo.png` (1024×1024).
- `AnalyticsService` loads Google Tag Manager **only** when `environment.gtmId` is set (it's empty now) and
  pushes a `page_view` event on each SPA navigation. Configure GA4 inside the GTM container. No IDs were invented.

### Accessibility and semantics
- Exactly one `<h1>` on every prerendered page in both languages (enforced by the build gate).
- `<html lang>` and `dir` are correct server-side (ar/rtl, en/ltr). The early inline script honours `?culture=`.
- Product gallery alt text is meaningful and numbered for extra slides. Decorative duplicates inside
  `aria-hidden` card links keep `alt=""`, which is correct.

## 3. Files

**New:**
- `frontend/src/app/core/seo/structured-data.ts` (+ `.spec.ts`)
- `frontend/src/app/core/seo/render-target.ts`, `render-target.static.ts`
- `frontend/src/app/core/seo/fresh-data.ts`
- `frontend/src/app/core/i18n/default-locale.ts`, `default-locale.en.ts`
- `frontend/src/app/core/interceptors/prerender-http.interceptor.ts`
- `frontend/src/app/core/services/analytics.service.ts`
- `frontend/src/app/core/services/seo.service.spec.ts`
- `frontend/scripts/verify-prerender.mjs`, `frontend/scripts/preview-static.mjs`
- `frontend/public/manifest.webmanifest`
- `backend/tests/IdealWeightNutrition.Application.Tests/Seo/SeoServiceTests.cs`
- `docs/SEO.md`

**Modified (main):**
- SEO core: `core/services/seo.service.ts`, `core/services/locale.service.ts`, `app.component.ts`,
  `app.routes.ts`, `app.routes.server.ts`, `app.config.ts`, `src/server.ts`, `src/index.html`, environments
- Page SEO and data: `angular.json`, `package.json`, `core/i18n/ui-text.ts`, and the public pages (product detail,
  shop, blog list/detail, service list/detail, combo list/detail, flash-sale list/detail, offers, static page,
  home), plus the feature route files
- Bundle and loading: catalogue, combo and flash-sale services (`fresh` fetch), `notification-hub.service.ts`
  (lazy SignalR), `admin.routes.ts`, the admin dashboard, `shared/ui/index.ts`
- Tests: the stale `app.component.spec.ts` scaffold was replaced with a real smoke test
- Deployment and backend: `frontend/deploy/smarterasp/web.config`, `scripts/publish-smarterasp.mjs`,
  `backend/.../Services/SeoService.cs`, `backend/.../Api/Program.cs`, `appsettings.Production.json`
- Docs and tooling: `docs/DEPLOY-SMARTERASP.md`, `docs/DEPLOY-RENDER.md`, `.claude/launch.json`

## 4. Verification performed

| Check | Result |
|-------|--------|
| `ng build --configuration smarterasp` (ar) | PASS: 71 routes prerendered |
| `ng build --configuration smarterasp-en` | PASS: 71 routes prerendered |
| `verify:prerender` ar + en (title, description, robots, canonical host, hreflang, single H1, JSON-LD parse, duplicate titles) | PASS: 71/71 each |
| `ng build` (Render SSR) + live render of product (ar), product `?culture=en`, `/shop?categoryId=2` | PASS: correct lang, title, canonical, H1, Product + BreadcrumbList; legacy URL → 301 |
| Frontend unit tests (Karma, ChromeHeadless) | PASS: 23/23 (new SeoService and structured-data specs) |
| Backend tests (`dotnet test`, incl. LocalDB DB tests) | PASS: 97/97 (7 new SEO tests) |
| Browser check of the static build via `preview-static.mjs` (mirrors `web.config`) | PASS: hydration with no NG0 errors; `?culture=en` serves English; `/cart` and unknown URLs are `noindex` with no canonical; mobile 375 px layout OK |
| AggregateRating matches the visible rating (product page: 4.8 / 10 reviews) | PASS |
| `web.config` XML well-formed | PASS. IIS rule execution **cannot be tested locally** (see §6) |
| Lighthouse / PageSpeed | NOT RUN: Lighthouse is not installed locally; run it after deploy (§8) |
| `publish-smarterasp.mjs` end-to-end | Run on 31 December 2026 against a local API with a copy of the live data (page of the test product "ewwe" left out) |

## 5. SEO checklist

| Area | Item | Status |
|------|------|--------|
| Rendering | Crawlable HTML for every public page (static prerender) | PASS |
| Rendering | Render SSR actually renders (allowedHosts) | PASS |
| Rendering | Hydration without mismatches | PASS (spot-checked) |
| Meta | Unique title + description per indexable page | PASS (gate checks duplicate titles) |
| Meta | Canonical on `idealweightnutrition.ae`, self-referencing per language | PASS |
| Meta | hreflang ar / en / x-default (HTML + sitemap) | PASS |
| Meta | robots meta; noindex on private, filtered, error and 404 pages | PASS |
| Meta | Open Graph + Twitter cards | PASS |
| Meta | Dedicated 1200×630 social images | NEEDS ATTENTION (logo fallback) |
| Crawl | robots.txt served from the canonical host | PASS after publish (downloaded into web root) |
| Crawl | sitemap.xml: public URLs only, real lastmod, alternates | PASS |
| Crawl | Sitemap freshness between publishes | NEEDS ATTENTION (static copy; re-publish on changes) |
| Status codes | Legacy MVC URLs → 301 (IIS + Node) | PASS (rules written; IIS behaviour to verify after upload) |
| Status codes | HTTPS + www → apex single-hop 301 | PASS (to verify after DNS) |
| Status codes | True HTTP 404 for unknown URLs on IIS | NEEDS ATTENTION (soft 404 + `noindex`; static hosting limit) |
| Status codes | Unknown or deleted product slug after publish | NEEDS ATTENTION (client renders "not found" + `noindex`) |
| URLs | Trailing-slash policy (no slash) | PASS |
| URLs | Query parameters: search/sort noindex + robots disallow; culture handled | PASS |
| URLs | Category / brand slug URLs (`/category/protein`) | NOT IMPLEMENTED (roadmap) |
| URLs | Arabic slugs | NOT IMPLEMENTED (roadmap) |
| Structured data | Organization, WebSite, BreadcrumbList, Product/Offer, AggregateRating (genuine only), BlogPosting, Service, ItemList | PASS |
| Structured data | Google Rich Results Test on live URLs | BLOCKED BY EXTERNAL ACCESS (needs public deployment) |
| Structured data | LocalBusiness (address, hours, geo) | NOT IMPLEMENTED (needs confirmed business data) |
| On-page | One H1 per page | PASS |
| On-page | Breadcrumb navigation + schema | PASS (product, category, blog, services, offers, static) |
| On-page | Category landing copy (unique intro text per category) | NOT IMPLEMENTED (needs content; categories have descriptions in the DB but the API doesn't return them) |
| Images | Alt text; LCP priority on product image | PASS |
| Images | WebP/AVIF + responsive `srcset` for catalogue images | NOT IMPLEMENTED (images are served as-is from the legacy host; needs an image CDN/resizer) |
| Performance | Chart.js / SignalR out of initial bundle | PASS |
| Performance | Compression + immutable caching | PASS (API verified by build; IIS to verify after upload) |
| Performance | Lighthouse / CrUX measurements | NOT RUN (post-deploy) |
| Performance | Initial bundle still > 500 kB budget (681 kB raw) | NEEDS ATTENTION |
| Security | Temp hosts noindexed; API/Swagger noindexed; no secrets in meta | PASS |
| Analytics | GTM slot (disabled until an ID is set) | PASS |
| Analytics | GA4 / GTM container IDs | BLOCKED BY EXTERNAL ACCESS |
| Search Console | Property verification, sitemap submission | BLOCKED BY EXTERNAL ACCESS |

## 6. Remaining issues and risks

1. **Domain cutover and product images.** `idealweightnutrition.ae` still serves the legacy MVC site, and product
   images load from it (`legacyAssetsBaseUrl`, e.g. `/Images/Products/...`). The API host returns 404 for those
   paths today. **Before pointing DNS at the new storefront**, make the legacy media available at
   `https://idealweightnutrition.ae/Images/...` on the new site (upload `wwwroot/Images` and `wwwroot/images` into the
   storefront root) or move `legacyAssetsBaseUrl` to a host that serves them. Otherwise every product image and
   og:image breaks.
2. **IIS rules are untested on the server.** After the first upload, check on SmarterASP:
   - prerendered routing
   - `?culture=en`
   - legacy 301s
   - trailing slash
   - outbound headers (`X-Robots-Tag`, `Cache-Control`)
   - compression

   If IIS returns 500.19 (a locked section such as `urlCompression`) or 500.52, remove that block and tell the team.
3. **Content freshness.** Prerendered pages, and the sitemap copy, reflect the catalogue at publish time. New
   products work client-side immediately but aren't prerendered until the next publish. Prices and stock refresh in
   the browser after hydration. **Re-publish after catalogue changes, at least daily during promotions.**
   Moving to the Render Node SSR deployment removes this limitation.
4. **Soft 404s on static hosting.** Unknown URLs return HTTP 200 with `noindex`. Real 404 status needs SSR (Render)
   or a server-side lookup.
5. **API rate limit at build time.** The prerender stays under 300 req/min/IP thanks to dedupe and back-off, but
   builds slow down when throttled. A catalogue far larger than the current 39 products may need a build-only
   allow-list on the API.
6. `appsettings.Production.local.json` (gitignored, not visible here) may override `SiteSettings:BaseUrl`. Make sure
   the server's value is `https://idealweightnutrition.ae`. The publish script warns if robots.txt points elsewhere.
7. Pre-existing: component CSS budget warnings (home 21 kB, checkout 15 kB) and the initial bundle budget
   (500 kB warning).

## 7. External configuration still required

- DNS: apex `idealweightnutrition.ae` (and `www`) → SmarterASP storefront site, with SSL bound to both.
- Server: legacy product media available on the new storefront host (see §6.1).
- API `appsettings.Production.json` on the server: `SiteSettings:BaseUrl = https://idealweightnutrition.ae`.
  Add the storefront origin to `Cors:AllowedOrigins`.
- GTM: create a container, set `gtmId` in `frontend/src/environments/environment.prod.ts`, and add the GA4
  Configuration tag plus a `page_view` custom-event trigger inside GTM.
- Social profiles (Instagram, TikTok, Facebook …): send the URLs so `Organization.sameAs` can be added.
- Business data for `LocalBusiness`: verified street address, geo coordinates and opening hours for the two branches.
- Social share images: 1200×630 brand image(s) to replace the logo fallback (`environment.defaultOgImage`).

## 8. Google Search Console setup

1. Go to https://search.google.com/search-console → **Add property** → **Domain** → `idealweightnutrition.ae`.
2. Add the TXT record Google shows at your DNS provider. Verify. This covers http/https, www and apex.
3. **Sitemaps** → submit `https://idealweightnutrition.ae/sitemap.xml`.
4. **URL Inspection** → test the home page, one product, one blog post and one `?culture=en` URL → *Test live URL*.
   Confirm the rendered HTML contains the content and the canonical you expect. Then *Request indexing*.
5. **Settings → Crawl stats** and **Pages** report after 1–2 weeks: check "Duplicate without user-selected
   canonical", "Soft 404" and "Excluded by noindex". Noindex pages should all be private or filtered URLs.
6. **Enhancements**: Products / Merchant listings, Breadcrumbs, Review snippets. Fix any warnings reported.
7. **Removals / Change of address** isn't needed (same domain), but keep the legacy 301s in `web.config` for at
   least a year.
8. Also run https://search.google.com/test/rich-results, https://pagespeed.web.dev and Lighthouse (mobile) on the
   home page, a product and a category URL after deploy, and record the numbers here.
9. Optional: Bing Webmaster Tools → *Import from Google Search Console*.

## 9. Keyword and content strategy (research required)

No search volumes or rankings are stated here. Validate every target with Google Keyword Planner, Search Console
queries, or a third-party tool (Ahrefs or Semrush) for **UAE, Arabic and English** before writing content.

**Business focus (from the site):** original supplements, sports nutrition and healthy food, plus wellness services
(e.g. vitamin and mineral testing). Two branches in Abu Dhabi (Alshamkha), UAE-wide delivery, bilingual audience.

| Intent | Example query patterns to research (ar + en) | Target page |
|--------|----------------------------------------------|-------------|
| Commercial, broad | "مكملات غذائية أبوظبي", "supplements store Abu Dhabi / UAE", "protein powder UAE" | Home, `/shop` |
| Commercial, category | "بروتين واي", "creatine UAE", "healthy snacks UAE", "sports nutrition Abu Dhabi" | Category landings `/shop?categoryId=…` (→ slug URLs, see roadmap) |
| Transactional, product | "<brand> <product> price UAE", "Applied Nutrition creatine 250g" | Product pages (brand-qualified titles) |
| Deal-seeking | "عروض مكملات", "supplement offers UAE", "protein bundle deal" | `/offers`, `/combos`, `/flash-sales` |
| Local | "supplement shop near me Al Shamkha", "محل مكملات الشامخة" | Home / About + Google Business Profile |
| Service | "vitamin deficiency test Abu Dhabi", "فحص الفيتامينات أبوظبي" | `/services/:id` |
| Informational | "how much protein per day", "creatine benefits", "intermittent fasting guide" | Blog posts (pillar + cluster) |

**Topic clusters (pillar → clusters, linked both ways and to products):**
- Weight management: meal planning, calorie deficit, intermittent fasting, healthy snacks, fat burners (with care
  on health claims).
- Muscle and performance: protein types (whey, isolate, beef, plant), creatine, EAAs and BCAAs, pre-workout,
  recovery.
- Vitamins and wellness: deficiency signs, testing services, magnesium, collagen, gut health and probiotics.
- Buying guides: how to spot original supplements in the UAE, reading labels (an existing post), supplement storage
  in hot climates.

**Content gaps observed:**
- No unique copy on category pages.
- Product descriptions are often manufacturer text: duplicate content across retailers. Rewrite the top sellers with
  original Arabic and English copy (usage, who it's for, FAQs answered in visible text).
- No brand pages.
- The blog's 16 posts aren't linked to products.

**Internal linking:**
- From each blog post, link to 2–4 relevant products and the category.
- From product pages, keep related products (already present) and add "guides" links.
- Footer and nav already link all top-level listings.

## 10. Prioritized roadmap

1. **Cutover readiness (blocking):** legacy media on the new host, DNS and SSL, server `BaseUrl`, first publish,
   verify the IIS rules (§6.2), submit the sitemap.
2. **Category and brand landing pages:**
   - slug URLs (`/category/<slug>`, `/brand/<slug>`) with 301s from `?categoryId=`
   - unique intro copy and FAQs per category
   - expose category/brand `Description` from the API
   - prerender them
3. **Image pipeline:** serve product images as WebP/AVIF at responsive sizes (image CDN or resize endpoint), then use
   `NgOptimizedImage` with `ngSrcset` on the product, shop and home cards.
4. **Original product content** for the top 20 products (ar + en). Review collection to grow genuine ratings.
5. **Freshness:**
   - schedule a daily publish, or move the storefront to Node SSR (Render path already works) to get real-time HTML
     and HTTP 404s
   - add `lastmod` support with a `Product.UpdatedDate` column
6. **Arabic slugs** for products (keep the English slug as a 301 source), if research shows Arabic-script URLs help
   CTR.
7. Google Business Profile for both branches, plus `LocalBusiness` schema once address and hours are confirmed.
8. Bundle diet: lazy-load Material/CDK overlay pieces used only in dialogs, and reduce the home and checkout CSS
   (budget warnings).
9. Measure: Search Console performance by page type, CrUX (LCP, INP, CLS) monthly, Lighthouse in CI.

## 11. How to work with it

- Add a public page: give its route `data` an `seoTitle` + `seoDescription` (static) or `seoDynamic: true`, and call
  `SeoService.applyPage()` once data arrives. Add `seoNoIndex: true` for anything private. If it should be
  prerendered, add it to `app.routes.server.ts`.
- Add structured data: use the builders in `core/seo/structured-data.ts` with **on-page data only**, then call
  `seo.setStructuredData('<id>', schema)`. Page-scoped ids are cleared on navigation automatically.
- Before uploading, run `npm run build:smarterasp && npm run verify:prerender` (and the `:en` variants). Use
  `npm run preview:static` to click through the exact static output locally.
