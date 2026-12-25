import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { pictureAtLeast } from '../utils/picture-size';
import { environment } from '../../../environments/environment';
import {
  Brand,
  Category,
  CategoryProductSection,
  PagedResult,
  ProductDetail,
  ProductListItem,
  ProductQuery,
} from '../models/catalogue.models';

@Injectable({ providedIn: 'root' })
export class CatalogueService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.apiBaseUrl;

  listProducts(query: ProductQuery = {}) {
    let params = new HttpParams();
    if (query.search) params = params.set('search', query.search);
    if (query.categoryId) params = params.set('categoryId', query.categoryId);
    if (query.brandId) params = params.set('brandId', query.brandId);
    if (query.availability) params = params.set('availability', query.availability);
    if (query.minPrice && query.minPrice > 0) params = params.set('minPrice', String(query.minPrice));
    if (query.maxPrice && query.maxPrice > 0) params = params.set('maxPrice', String(query.maxPrice));
    if (query.sortBy) params = params.set('sortBy', query.sortBy);
    params = params.set('page', String(query.page ?? 1));
    params = params.set('pageSize', String(query.pageSize ?? 20));

    return this.http.get<PagedResult<ProductListItem>>(`${this.baseUrl}/products`, { params });
  }

  /** `fresh` bypasses the SSR/prerender HTTP transfer cache (live price & stock). */
  getProductBySlug(slug: string, fresh = false) {
    return this.http.get<ProductDetail>(`${this.baseUrl}/products/${encodeURIComponent(slug)}`, {
      transferCache: !fresh,
    });
  }

  listCategories() {
    return this.http.get<Category[]>(`${this.baseUrl}/categories`);
  }

  listBrands() {
    return this.http.get<Brand[]>(`${this.baseUrl}/brands`);
  }

  listDiscountedProducts(limit = 20) {
    return this.http.get<ProductListItem[]>(`${this.baseUrl}/catalogue/discounted-products`, {
      params: new HttpParams().set('limit', String(limit)),
    });
  }

  /** Products most often ordered together with this one (real orders, in stock). */
  listBoughtTogether(productId: number, limit = 3) {
    return this.http.get<ProductListItem[]>(`${this.baseUrl}/catalogue/products/${productId}/bought-together`, {
      params: new HttpParams().set('limit', String(limit)),
    });
  }

  getCategoryProductSections(maxCategories = 6, productsPerCategory = 4) {
    return this.http.get<CategoryProductSection[]>(`${this.baseUrl}/catalogue/category-sections`, {
      params: new HttpParams()
        .set('maxCategories', String(maxCategories))
        .set('productsPerCategory', String(productsPerCategory)),
    });
  }

  /**
   * Full address of a stored picture. With `shownAt` (its width on the page in CSS pixels) a smaller
   * copy that is still sharp on phone screens. Leave it out for zooming, sharing and search engines.
   */
  resolveImageUrl(url: string, shownAt?: number): string {
    if (shownAt) return pictureAtLeast(this.resolveImageUrl(url), shownAt * 2);
    if (!url) return '';
    if (url.startsWith('http://') || url.startsWith('https://')) return url;
    const base = environment.legacyAssetsBaseUrl?.replace(/\/$/, '') ?? '';
    // Legacy rows store Windows-style paths ("\images\categories\x.jpg", "~/Images/...").
    // Normalise to a single leading "/" so we never emit "//images/..." (404 on the API).
    const path = url.replace(/\\/g, '/').replace(/^~?\/*/, '');
    return `${base}/${path}`;
  }
}
