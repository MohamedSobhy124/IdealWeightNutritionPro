import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { inject, Injectable, PLATFORM_ID } from '@angular/core';
import { Router } from '@angular/router';
import { UI, UiKey } from '../i18n/ui-text';
import { CatalogueService } from './catalogue.service';
import { LocaleService } from './locale.service';
import { environment } from '../../../environments/environment';
import { PAGE_STATUS } from '../seo/page-status';
import { breadcrumbSchema, Crumb, JsonLd } from '../seo/structured-data';

export interface SeoPage {
  title: string;
  titleAr?: string | null;
  description?: string | null;
  descriptionAr?: string | null;
  imageUrl?: string | null;
  imageAlt?: string | null;
  /** Canonical path (no host). Defaults to the current route path without query string. */
  path?: string;
  type?: 'website' | 'product' | 'article';
  /** Force `noindex,follow` (e.g. filtered / searched listings). */
  noindex?: boolean;
  /** This address has nothing: a 404 where the server can send one, and never in search results. */
  missing?: boolean;
}

/** Structured-data ids that survive navigation (site-wide entities). */
const GLOBAL_SCHEMA_IDS = new Set(['organization', 'website']);
const LOCALE_TAGS = { ar: 'ar_AE', en: 'en_AE' } as const;

/**
 * Single owner of document head SEO tags: title, description, robots, canonical,
 * hreflang alternates, Open Graph / Twitter cards and JSON-LD. Works on the server
 * (prerender / SSR) and in the browser — it never touches `window`.
 */
@Injectable({ providedIn: 'root' })
export class SeoService {
  private readonly document = inject(DOCUMENT);
  private readonly locale = inject(LocaleService);
  private readonly catalogue = inject(CatalogueService);
  private readonly router = inject(Router);
  private readonly status = inject(PAGE_STATUS, { optional: true });
  private readonly onServer = !isPlatformBrowser(inject(PLATFORM_ID));

  private lastRouteKeys: { title: UiKey; description?: UiKey } | null = null;
  private lastDynamic: SeoPage | null = null;
  /** Route-level indexability (from route data `seoNoIndex`). */
  private routeIndexable = true;

  /** Absolute site origin used for canonical/alternate/og URLs. */
  readonly siteUrl = (environment.siteUrl || 'https://idealweightnutrition.ae').replace(/\/$/, '');

  setRouteIndexable(indexable: boolean): void {
    this.routeIndexable = indexable;
  }

  applyRoute(titleKey: UiKey, descriptionKey?: UiKey): void {
    this.lastRouteKeys = { title: titleKey, description: descriptionKey };
    this.lastDynamic = null;
    this.render({
      title: this.locale.pick(UI[titleKey].en, UI[titleKey].ar),
      description: descriptionKey
        ? this.locale.pick(UI[descriptionKey].en, UI[descriptionKey].ar)
        : this.defaultDescription(),
    });
  }

  applyPage(page: SeoPage): void {
    if (page.missing && this.status) this.status.code = 404;
    this.lastDynamic = page;
    this.lastRouteKeys = null;
    this.render({
      title: this.locale.pick(page.title, page.titleAr),
      description:
        page.description || page.descriptionAr
          ? this.locale.pick(page.description ?? '', page.descriptionAr)
          : this.defaultDescription(),
      imageUrl: page.imageUrl,
      imageAlt: page.imageAlt,
      path: page.path,
      type: page.type,
      noindex: page.noindex || page.missing,
    });
  }

  refresh(): void {
    if (this.lastDynamic) {
      this.applyPage(this.lastDynamic);
      return;
    }
    if (this.lastRouteKeys) {
      this.applyRoute(this.lastRouteKeys.title, this.lastRouteKeys.description);
      return;
    }
    this.reset();
  }

  reset(): void {
    this.lastDynamic = null;
    this.lastRouteKeys = null;
    this.render({
      title: this.siteName(),
      description: this.defaultDescription(),
    });
  }

  /** Absolute URL on the canonical host for a site path (`/product/x`). */
  absoluteUrl(path = '/'): string {
    if (/^https?:\/\//i.test(path)) return path;
    const clean = path.startsWith('/') ? path : `/${path}`;
    return clean === '/' ? this.siteUrl : `${this.siteUrl}${clean}`;
  }

  /** Absolute, forward-slashed URL for a catalogue/media image path. */
  absoluteImageUrl(imageUrl?: string | null): string | undefined {
    if (!imageUrl) return undefined;
    const normalized = imageUrl.trim().replace(/\\/g, '/');
    if (!normalized) return undefined;
    if (normalized === environment.defaultOgImage) {
      // Storefront-bundled asset (public/images), served from the canonical host.
      return this.absoluteUrl(normalized);
    }
    const resolved = this.catalogue.resolveImageUrl(normalized);
    if (/^https?:\/\//i.test(resolved)) return resolved.replace(/([^:]\/)\/+/g, '$1');
    return this.absoluteUrl(resolved);
  }

  setStructuredData(id: string, data: JsonLd | null | undefined): void {
    if (!data) {
      this.clearStructuredData(id);
      return;
    }
    let script = this.document.querySelector(`script[data-seo-id="${id}"]`) as HTMLScriptElement | null;
    if (!script) {
      script = this.document.createElement('script');
      script.type = 'application/ld+json';
      script.setAttribute('data-seo-id', id);
      this.document.head.appendChild(script);
    }
    // Escape `<` so content can never close the script element.
    script.textContent = JSON.stringify(data).replace(/</g, '\\u003c');
  }

  clearStructuredData(id: string): void {
    this.document.querySelector(`script[data-seo-id="${id}"]`)?.remove();
  }

  /** Removes page-scoped JSON-LD; called at the start of every navigation. */
  clearPageStructuredData(): void {
    this.document.querySelectorAll('script[data-seo-id]').forEach((node) => {
      const id = node.getAttribute('data-seo-id') ?? '';
      if (!GLOBAL_SCHEMA_IDS.has(id)) node.remove();
    });
  }

  /** BreadcrumbList from visible crumbs; Home is prepended automatically. */
  setBreadcrumbs(crumbs: { label: string; path?: string }[]): void {
    const items: Crumb[] = [
      { name: this.locale.pick('Home', 'الرئيسية'), url: this.localizedUrl('/') },
      ...crumbs.map((crumb) => ({
        name: crumb.label,
        url: crumb.path ? this.localizedUrl(crumb.path) : undefined,
      })),
    ];
    this.setStructuredData('breadcrumbs', breadcrumbSchema(items));
  }

  /** Canonical URL for a path in the current language (`?culture=en` for English). */
  localizedUrl(path: string): string {
    const base = this.absoluteUrl(path);
    return this.locale.locale() === 'en' ? this.withCulture(base, 'en') : base;
  }

  private render(options: {
    title: string;
    description?: string;
    imageUrl?: string | null;
    imageAlt?: string | null;
    path?: string;
    type?: 'website' | 'product' | 'article';
    noindex?: boolean;
  }): void {
    const siteName = this.siteName();
    const pageTitle = options.title.trim();
    const fullTitle =
      pageTitle.toLowerCase() === siteName.toLowerCase() ? siteName : `${pageTitle} | ${siteName}`;
    const description = (options.description ?? this.defaultDescription()).trim();
    const indexable = this.routeIndexable && !options.noindex;
    const locale = this.locale.locale();

    this.document.title = fullTitle;
    this.setMeta('description', description);
    this.setMeta('robots', indexable ? 'index,follow,max-image-preview:large' : 'noindex,follow');

    if (this.onServer) {
      // index.html sends returning English visitors from a public Arabic page to the English one.
      const root = this.document.documentElement;
      if (indexable) root.setAttribute('data-rendered', locale);
      else root.removeAttribute('data-rendered');
    }

    // Canonical + hreflang (self-referencing per language; Arabic is x-default).
    const arUrl = this.absoluteUrl(options.path ?? this.currentPath());
    const enUrl = this.withCulture(arUrl, 'en');
    const canonical = locale === 'en' ? enUrl : arUrl;
    if (indexable) {
      this.setLink('canonical', canonical);
      this.setAlternate('ar', arUrl);
      this.setAlternate('en', enUrl);
      this.setAlternate('x-default', arUrl);
    } else {
      this.removeLink('canonical');
      ['ar', 'en', 'x-default'].forEach((lang) => this.removeAlternate(lang));
    }

    // Open Graph / Twitter.
    this.setMeta('og:title', fullTitle, 'property');
    this.setMeta('og:description', description, 'property');
    this.setMeta('og:site_name', siteName, 'property');
    this.setMeta('og:type', options.type ?? 'website', 'property');
    this.setMeta('og:url', canonical, 'property');
    this.setMeta('og:locale', LOCALE_TAGS[locale], 'property');
    this.setMeta('og:locale:alternate', LOCALE_TAGS[locale === 'ar' ? 'en' : 'ar'], 'property');
    this.setMeta('twitter:card', 'summary_large_image');
    this.setMeta('twitter:title', fullTitle);
    this.setMeta('twitter:description', description);

    const image =
      this.absoluteImageUrl(options.imageUrl) ?? this.absoluteImageUrl(environment.defaultOgImage);
    if (image) {
      const alt = (options.imageAlt || pageTitle).trim();
      this.setMeta('og:image', image, 'property');
      this.setMeta('og:image:alt', alt, 'property');
      this.setMeta('twitter:image', image);
      this.setMeta('twitter:image:alt', alt);
    } else {
      ['og:image', 'og:image:alt'].forEach((name) => this.removeMeta(name, 'property'));
      ['twitter:image', 'twitter:image:alt'].forEach((name) => this.removeMeta(name));
    }
  }

  private siteName(): string {
    return this.locale.pick(environment.siteName, environment.siteNameAr ?? environment.siteName);
  }

  private defaultDescription(): string {
    return this.locale.pick(
      environment.siteDescription,
      environment.siteDescriptionAr ?? environment.siteDescription
    );
  }

  /** Current route path without query/fragment (works on server and browser). */
  private currentPath(): string {
    const url = this.router.url || '/';
    const path = url.split(/[?#]/)[0] || '/';
    return path.length > 1 ? path.replace(/\/+$/, '') : path;
  }

  private withCulture(url: string, culture: 'en' | 'ar'): string {
    const [base, query = ''] = url.split('?');
    const params = new URLSearchParams(query);
    params.delete('culture');
    params.set('culture', culture);
    return `${base}?${params.toString()}`;
  }

  private setMeta(name: string, content: string, attr: 'name' | 'property' = 'name'): void {
    const selector = attr === 'name' ? `meta[name="${name}"]` : `meta[property="${name}"]`;
    let element = this.document.querySelector(selector) as HTMLMetaElement | null;
    if (!element) {
      element = this.document.createElement('meta');
      element.setAttribute(attr, name);
      this.document.head.appendChild(element);
    }
    element.setAttribute('content', content);
  }

  private removeMeta(name: string, attr: 'name' | 'property' = 'name'): void {
    const selector = attr === 'name' ? `meta[name="${name}"]` : `meta[property="${name}"]`;
    this.document.querySelector(selector)?.remove();
  }

  private setLink(rel: string, href: string): void {
    let element = this.document.querySelector(`link[rel="${rel}"]`) as HTMLLinkElement | null;
    if (!element) {
      element = this.document.createElement('link');
      element.setAttribute('rel', rel);
      this.document.head.appendChild(element);
    }
    element.setAttribute('href', href);
  }

  private removeLink(rel: string): void {
    this.document.querySelector(`link[rel="${rel}"]`)?.remove();
  }

  private setAlternate(hreflang: string, href: string): void {
    let element = this.document.querySelector(
      `link[rel="alternate"][hreflang="${hreflang}"]`
    ) as HTMLLinkElement | null;
    if (!element) {
      element = this.document.createElement('link');
      element.setAttribute('rel', 'alternate');
      element.setAttribute('hreflang', hreflang);
      this.document.head.appendChild(element);
    }
    element.setAttribute('href', href);
  }

  private removeAlternate(hreflang: string): void {
    this.document.querySelector(`link[rel="alternate"][hreflang="${hreflang}"]`)?.remove();
  }
}
