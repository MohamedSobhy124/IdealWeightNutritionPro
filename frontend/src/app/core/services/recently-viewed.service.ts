import { isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, inject } from '@angular/core';
import { Observable, forkJoin, of } from 'rxjs';
import { catchError, map } from 'rxjs/operators';
import { ProductDetail, ProductListItem } from '../models/catalogue.models';
import { CatalogueService } from './catalogue.service';

interface RecentEntry {
  id: number;
  slug: string;
}

const STORAGE_KEY = 'iwn-recently-viewed';
const MAX_STORED = 12;
const MAX_SHOWN = 8;

/**
 * Per-browser "recently viewed" list. Only product id + slug are stored
 * (localStorage, failures ignored); prices and stock are always re-fetched so
 * the homepage rail never shows stale data.
 */
@Injectable({ providedIn: 'root' })
export class RecentlyViewedService {
  private readonly catalogue = inject(CatalogueService);
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  record(product: Pick<ProductDetail, 'id' | 'slug'>): void {
    if (!this.isBrowser) return;
    const next = [{ id: product.id, slug: product.slug }, ...this.read().filter((e) => e.id !== product.id)];
    this.write(next.slice(0, MAX_STORED));
  }

  /** Live product cards for the stored entries (excluding `excludeId`), newest first. */
  loadProducts(excludeId?: number): Observable<ProductListItem[]> {
    if (!this.isBrowser) return of([]);
    const entries = this.read().filter((e) => e.id !== excludeId).slice(0, MAX_SHOWN);
    return this.loadBySlugs(entries.map((e) => e.slug));
  }

  /** Live list items for the given product slugs (missing products are skipped). Browser only. */
  loadBySlugs(slugs: string[]): Observable<ProductListItem[]> {
    if (!this.isBrowser || slugs.length === 0) return of([]);
    return forkJoin(
      slugs.map((slug) =>
        this.catalogue.getProductBySlug(slug, true).pipe(
          map((p) => this.toListItem(p)),
          catchError(() => of(null)),
        ),
      ),
    ).pipe(map((items) => items.filter((p): p is ProductListItem => p !== null)));
  }

  private toListItem(p: ProductDetail): ProductListItem {
    return {
      id: p.id,
      slug: p.slug,
      title: p.title,
      titleAr: p.titleAr,
      price: p.price,
      listPrice: p.listPrice,
      inStock: p.inStock,
      imageUrl: p.imageUrls?.[0] ?? '',
      categoryId: p.category?.id,
      categoryName: p.category?.name,
      brandId: p.brand?.id,
      brandName: p.brand?.name,
      brandNameAr: p.brand?.nameAr,
      isNew: p.isNew,
      isTrending: p.isTrending,
      displayVariantId: null,
      productType: p.productType,
    };
  }

  private read(): RecentEntry[] {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      const parsed = raw ? (JSON.parse(raw) as unknown) : [];
      return Array.isArray(parsed)
        ? parsed.filter((e): e is RecentEntry => typeof e?.id === 'number' && typeof e?.slug === 'string')
        : [];
    } catch {
      return [];
    }
  }

  private write(entries: RecentEntry[]): void {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(entries));
    } catch {
      /* storage blocked or full: the rail simply stays hidden */
    }
  }
}
