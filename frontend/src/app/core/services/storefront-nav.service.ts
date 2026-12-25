import { Injectable, inject, signal } from '@angular/core';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { Brand, Category } from '../models/catalogue.models';
import { CatalogueService } from './catalogue.service';

/**
 * Categories and brands for the storefront chrome (mega menu, drawer, search
 * suggestions, footer). Fetched once per app session and shared, so the header
 * and the pages don't each refetch the same lists.
 */
@Injectable({ providedIn: 'root' })
export class StorefrontNavService {
  private readonly catalogue = inject(CatalogueService);
  private requested = false;

  readonly categories = signal<Category[]>([]);
  readonly brands = signal<Brand[]>([]);
  readonly loaded = signal(false);
  /** The categories could not be loaded; `ensureLoaded` tries again. */
  readonly failed = signal(false);

  ensureLoaded(): void {
    if (this.requested) return;
    this.requested = true;
    this.failed.set(false);
    forkJoin({
      categories: this.catalogue.listCategories().pipe(catchError(() => of(null))),
      brands: this.catalogue.listBrands().pipe(catchError(() => of([] as Brand[]))),
    }).subscribe(({ categories, brands }) => {
      this.categories.set(categories ?? []);
      this.brands.set((brands ?? []).map((b) => ({ ...b, name: b.name?.trim() ?? '' })));
      this.loaded.set(true);
      if (categories === null) {
        this.requested = false;
        this.failed.set(true);
      }
    });
  }

  imageUrl(url?: string | null): string {
    return url ? this.catalogue.resolveImageUrl(url, 56) : '';
  }
}
