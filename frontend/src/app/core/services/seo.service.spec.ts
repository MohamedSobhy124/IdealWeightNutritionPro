import { DOCUMENT } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { Component, PLATFORM_ID } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { environment } from '../../../environments/environment';
import { PAGE_STATUS } from '../seo/page-status';
import { LocaleService } from './locale.service';
import { SeoService } from './seo.service';

@Component({ standalone: true, template: '' })
class BlankComponent {}

describe('SeoService', () => {
  let seo: SeoService;
  let doc: Document;
  let router: Router;
  const site = environment.siteUrl.replace(/\/$/, '');

  const meta = (selector: string) => doc.head.querySelector(selector)?.getAttribute('content');
  const href = (selector: string) => doc.head.querySelector(selector)?.getAttribute('href');

  beforeEach(async () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideRouter([
          { path: 'shop', component: BlankComponent },
          { path: 'product/:slug', component: BlankComponent },
        ]),
      ],
    });
    seo = TestBed.inject(SeoService);
    doc = TestBed.inject(DOCUMENT);
    router = TestBed.inject(Router);
    TestBed.inject(LocaleService).setLocale('ar');
    seo.setRouteIndexable(true);
    await router.navigateByUrl('/shop?sortBy=price&utm_source=x');
  });

  afterEach(() => {
    doc.head.querySelectorAll('[data-seo-id], link[rel="canonical"], link[rel="alternate"]').forEach((n) => n.remove());
  });

  it('derives the canonical from the router path and drops query parameters', () => {
    seo.applyRoute('shop');
    expect(href('link[rel="canonical"]')).toBe(`${site}/shop`);
    expect(meta('meta[property="og:url"]')).toBe(`${site}/shop`);
  });

  it('writes the hreflang trio with Arabic as x-default', () => {
    seo.applyPage({ title: 'Whey', path: '/product/whey' });
    expect(href('link[rel="alternate"][hreflang="ar"]')).toBe(`${site}/product/whey`);
    expect(href('link[rel="alternate"][hreflang="en"]')).toBe(`${site}/product/whey?culture=en`);
    expect(href('link[rel="alternate"][hreflang="x-default"]')).toBe(`${site}/product/whey`);
    expect(meta('meta[property="og:locale"]')).toBe('ar_AE');
  });

  it('uses the English alternate as canonical when rendering English', () => {
    TestBed.inject(LocaleService).setLocale('en');
    seo.applyPage({ title: 'Whey', titleAr: 'واي', path: '/product/whey' });
    expect(href('link[rel="canonical"]')).toBe(`${site}/product/whey?culture=en`);
    expect(doc.title).toContain('Whey');
    expect(meta('meta[property="og:locale"]')).toBe('en_AE');
    TestBed.inject(LocaleService).setLocale('ar');
  });

  it('noindex pages get robots noindex and no canonical/alternates', () => {
    seo.setRouteIndexable(false);
    seo.applyRoute('cart');
    expect(meta('meta[name="robots"]')).toBe('noindex,follow');
    expect(doc.head.querySelector('link[rel="canonical"]')).toBeNull();
    expect(doc.head.querySelector('link[rel="alternate"][hreflang]')).toBeNull();
  });

  it('page-level noindex overrides an indexable route', () => {
    seo.applyPage({ title: 'Search', noindex: true });
    expect(meta('meta[name="robots"]')).toBe('noindex,follow');
  });

  it('normalizes backslash image paths and falls back to the default OG image', () => {
    seo.applyPage({ title: 'X', imageUrl: '\\Images\\Products\\a.jpg' });
    expect(meta('meta[property="og:image"]')).toBe(`${environment.legacyAssetsBaseUrl}/Images/Products/a.jpg`);
    seo.applyPage({ title: 'Y' });
    expect(meta('meta[property="og:image"]')).toBe(`${site}${environment.defaultOgImage}`);
  });

  it('keeps global schema across navigations and clears page schema', () => {
    seo.setStructuredData('organization', { '@type': 'Organization' });
    seo.setStructuredData('product', { '@type': 'Product', name: '</script><b>' });
    const product = doc.head.querySelector('script[data-seo-id="product"]')!;
    expect(product.textContent).not.toContain('</script>');
    expect(JSON.parse(product.textContent!).name).toBe('</script><b>');

    seo.clearPageStructuredData();
    expect(doc.head.querySelector('script[data-seo-id="product"]')).toBeNull();
    expect(doc.head.querySelector('script[data-seo-id="organization"]')).not.toBeNull();
  });
});

describe('SeoService on the server', () => {
  const root = document.documentElement;
  let status: { code: number };
  let seo: SeoService;

  beforeEach(() => {
    status = { code: 200 };
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideRouter([]),
        { provide: PLATFORM_ID, useValue: 'server' },
        { provide: PAGE_STATUS, useValue: status },
      ],
    });
    seo = TestBed.inject(SeoService);
  });

  afterEach(() => root.removeAttribute('data-rendered'));

  it('answers 404 for a page that does not exist, and only for that', () => {
    seo.applyPage({ title: 'Filtered', noindex: true });
    expect(status.code).toBe(200);
    seo.applyPage({ title: 'Product not found', missing: true });
    expect(status.code).toBe(404);
    expect(document.head.querySelector('meta[name="robots"]')?.getAttribute('content')).toBe('noindex,follow');
  });

  it('names the language of public pages only, so account pages are never loaded twice', () => {
    seo.applyPage({ title: 'Whey' });
    expect(root.getAttribute('data-rendered')).toBe('ar');
    seo.setRouteIndexable(false);
    seo.applyPage({ title: 'My orders' });
    expect(root.hasAttribute('data-rendered')).toBeFalse();
  });
});
