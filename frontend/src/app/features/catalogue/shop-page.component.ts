import { FinderLauncherComponent } from '../finder/finder-launcher.component';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, OnInit, signal, untracked } from '@angular/core';
import { productOptionChips, ProductOptionChips } from '../../core/utils/product-option-chips';
import { PRICE_BANDS, priceBandLabel } from '../../core/utils/price-bands';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { EMPTY, Observable, Subject, catchError, of, switchMap, tap } from 'rxjs';
import { CatalogueService } from '../../core/services/catalogue.service';
import { FlashSaleService } from '../../core/services/flash-sale.service';
import { LocaleService } from '../../core/services/locale.service';
import { AuthService } from '../../core/services/auth.service';
import { CartService } from '../../core/services/cart.service';
import { WishlistService } from '../../core/services/wishlist.service';
import { SeoService } from '../../core/services/seo.service';
import { itemListSchema } from '../../core/seo/structured-data';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { Category, Brand, ProductListItem } from '../../core/models/catalogue.models';
import { FlashSaleProductPrice } from '../../core/models/flash-sale.models';
import {
  ProductCardPricing,
  resolveProductCardPricing,
} from '../../core/utils/product-card-pricing';
import {
  productQuickAddButtonLabel,
  quickAddProduct,
  shouldNavigateToProductForQuickAdd,
} from '../../core/utils/product-quick-add';
import {
  UiEmptyStateComponent,
  UiFilterDrawerComponent,
  UiProductCardComponent,
  UiQuickViewComponent,
  UiSkeletonComponent,
  UiSheetSelectComponent,
} from '../../shared/ui';

/** Page-local copy (view only). */
const COPY = {
  eyebrow: { en: '100% original supplements', ar: 'مكملات أصلية 100%' },
  lead: {
    en: 'Proteins, vitamins and performance essentials from trusted brands, delivered across the UAE.',
    ar: 'بروتينات وفيتامينات ومستلزمات الأداء من علامات موثوقة، مع توصيل لجميع أنحاء الإمارات.',
  },
  category: { en: 'Category', ar: 'التصنيف' },
  brand: { en: 'Brand', ar: 'العلامة التجارية' },
  sortBy: { en: 'Sort by', ar: 'ترتيب حسب' },
  search: { en: 'Search', ar: 'بحث' },
  results: { en: 'Results for', ar: 'نتائج البحث عن' },
  closestFor: { en: 'Closest products to', ar: 'أقرب المنتجات إلى' },
  closestNote: {
    en: 'No product matches every word of your search, so these are the closest ones.',
    ar: 'لا يوجد منتج يطابق كل كلمات بحثك، لذلك نعرض لك أقرب المنتجات.',
  },
  clearAll: { en: 'Clear all', ar: 'مسح الكل' },
  emptyHint: {
    en: 'Try a different category or brand, or clear your filters to see everything.',
    ar: 'جرّب تصنيفاً أو علامة أخرى، أو امسح الفلاتر لعرض جميع المنتجات.',
  },
  pagination: { en: 'Pagination', ar: 'ترقيم الصفحات' },
  page: { en: 'Page', ar: 'صفحة' },
  availability: { en: 'Availability', ar: 'التوفر' },
  inStockOnly: { en: 'In stock only', ar: 'المتوفر فقط' },
  price: { en: 'Price', ar: 'السعر' },
  min: { en: 'Min', ar: 'من' },
  max: { en: 'Max', ar: 'إلى' },
  applyPrice: { en: 'Apply price', ar: 'تطبيق السعر' },
  seoTitle: { en: 'Shop Supplements & Nutrition Products in the UAE', ar: 'تسوق المكملات الغذائية ومنتجات التغذية في الإمارات' },
  seoCategoryDescription: {
    en: 'Shop {name} from trusted brands at Ideal Weight Nutrition. Original products, secure checkout and delivery across the UAE.',
    ar: 'تسوق {name} من علامات تجارية موثوقة لدى ايديال ويت للتغذية. منتجات أصلية ودفع آمن وتوصيل لجميع أنحاء الإمارات.',
  },
} as const;
type CopyKey = keyof typeof COPY;
type FilterKey = 'search' | 'categoryId' | 'brandId' | 'sortBy' | 'availability' | 'price';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    ReactiveFormsModule,
    FinderLauncherComponent,
    UiProductCardComponent,
    RouterLink,
    UiFilterDrawerComponent,
    UiQuickViewComponent,
    UiSkeletonComponent,
    UiEmptyStateComponent,
    UiSheetSelectComponent,
  ],
  templateUrl: './shop-page.component.html',
  styleUrl: './shop-page.component.css',
})
export class ShopPageComponent implements OnInit {
  private readonly seo = inject(SeoService);
  readonly catalogue = inject(CatalogueService);
  readonly locale = inject(LocaleService);
  readonly auth = inject(AuthService);
  readonly cart = inject(CartService);
  readonly wishlist = inject(WishlistService);
  private readonly flashSalesApi = inject(FlashSaleService);
  private readonly fb = inject(FormBuilder);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  private readonly destroyRef = inject(DestroyRef);
  private readonly loads = new Subject<void>();
  readonly pageSize = 24;

  readonly products = signal<ProductListItem[]>([]);
  readonly categories = signal<Category[]>([]);
  readonly brands = signal<Brand[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly totalCount = signal(0);
  /** The API found no product with every searched word. */
  private readonly closestAnswer = signal(false);
  readonly showsClosest = computed(() => this.closestAnswer() && !this.loading() && !this.error() && this.products().length > 0);
  readonly page = signal(1);
  readonly wishlistBusyId = signal<number | null>(null);
  readonly quickAddBusyId = signal<number | null>(null);
  readonly flashPrices = signal<FlashSaleProductPrice[]>([]);
  readonly mobileFiltersOpen = signal(false);
  readonly quickViewProduct = signal<ProductListItem | null>(null);
  readonly appliedFilters = signal({ search: '', categoryId: '', brandId: '', sortBy: '', availability: '', minPrice: '', maxPrice: '' });

  readonly filters = this.fb.nonNullable.group({
    search: [''],
    categoryId: [''],
    brandId: [''],
    sortBy: [''],
    availability: [''],
    minPrice: [''],
    maxPrice: [''],
  });

  /** Quick price bands (AED) offered next to the min/max inputs. */
  readonly priceBands = PRICE_BANDS;

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  c(key: CopyKey): string {
    return this.locale.pick(COPY[key].en, COPY[key].ar);
  }

  productTitle(p: ProductListItem): string {
    return this.locale.pick(p.title, p.titleAr);
  }

  categoryName(c: Category): string {
    return this.locale.pick(c.name, c.nameAr);
  }

  brandName(b: Brand): string {
    return this.locale.pick(b.name, b.nameAr);
  }

  isInWishlist(productId: number): boolean {
    return this.wishlist.isInWishlist(productId);
  }

  cardOptions(product: ProductListItem): ProductOptionChips {
    return productOptionChips(product, this.locale);
  }

  cardPricing(product: ProductListItem): ProductCardPricing {
    return resolveProductCardPricing(product, this.flashPrices());
  }

  ngOnInit(): void {
    // Only the latest choice of filters counts: an earlier answer that arrives late is dropped.
    this.loads.pipe(switchMap(() => this.request()), takeUntilDestroyed(this.destroyRef)).subscribe();

    this.flashSalesApi
      .listProductPrices()
      .pipe(catchError(() => of([] as FlashSaleProductPrice[])))
      .subscribe((prices) => this.flashPrices.set(prices));

    if (this.auth.isAuthenticated()) {
      this.wishlist.loadProductIds().subscribe();
    }

    this.catalogue.listCategories().subscribe({
      next: (cats) => this.categories.set(cats),
      error: () => this.categories.set([]),
    });

    this.catalogue.listBrands().subscribe({
      next: (brands) => this.brands.set(brands),
      error: () => this.brands.set([]),
    });

    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      const pageParam = Number(params.get('page') ?? '1');
      this.page.set(Number.isFinite(pageParam) && pageParam > 0 ? pageParam : 1);
      const next = {
        search: params.get('search') ?? '',
        categoryId: params.get('categoryId') ?? '',
        brandId: params.get('brandId') ?? '',
        sortBy: params.get('sortBy') ?? '',
        availability: params.get('availability') === 'instock' ? 'instock' : '',
        minPrice: ShopPageComponent.priceParam(params.get('minPrice')),
        maxPrice: ShopPageComponent.priceParam(params.get('maxPrice')),
      };
      this.filters.patchValue(next);
      this.appliedFilters.set(next);
      this.load();
    });
  }

  toggleWishlist(event: Event, productId: number): void {
    event.preventDefault();
    event.stopPropagation();
    if (!this.wishlist.requireSignIn()) return;
    this.wishlistBusyId.set(productId);
    this.wishlist.toggle(productId).subscribe({
      next: () => this.wishlistBusyId.set(null),
      error: () => this.wishlistBusyId.set(null),
    });
  }

  quickAddLabel(product: ProductListItem): string {
    return productQuickAddButtonLabel(product, {
      addToCart: this.t('addToCart'),
      chooseVariant: this.t('chooseVariant'),
    });
  }

  quickAdd(product: ProductListItem): void {
    if (!shouldNavigateToProductForQuickAdd(product)) {
      this.quickAddBusyId.set(product.id);
    }

    quickAddProduct(this.router, this.cart, product, {
      onAdded: () => this.quickAddBusyId.set(null),
      onFailed: () => this.quickAddBusyId.set(null),
    });
  }

  openQuickView(product: ProductListItem): void {
    this.quickViewProduct.set(product);
  }

  closeQuickView(): void {
    this.quickViewProduct.set(null);
  }

  quickViewAdd(): void {
    const product = this.quickViewProduct();
    if (!product) return;
    this.quickAdd(product);
    this.closeQuickView();
  }

  readonly categoryOptions = computed(() => {
    this.locale.locale();
    return [
      { value: '', label: this.t('allCategories') },
      ...this.categories().map((category) => ({ value: String(category.id), label: this.categoryName(category) })),
    ];
  });

  readonly brandOptions = computed(() => {
    this.locale.locale();
    return [
      { value: '', label: this.t('allBrands') },
      ...this.brands().map((brand) => ({ value: String(brand.id), label: this.brandName(brand) })),
    ];
  });

  readonly sortOptions = computed(() => {
    this.locale.locale();
    return [
      { value: '', label: this.t('sortFeatured') },
      { value: 'trending', label: this.t('bestSellers') },
      { value: 'new', label: this.t('newArrivals') },
      { value: 'price_low', label: this.t('sortPriceLow') },
      { value: 'price_high', label: this.t('sortPriceHigh') },
      { value: 'newest', label: this.t('sortNewest') },
      { value: 'name', label: this.t('sortName') },
    ];
  });

  readonly activeFilterChips = computed(() => {
    this.locale.locale();
    const applied = this.appliedFilters();
    const chips: { key: FilterKey; label: string }[] = [];
    if (applied.search) {
      chips.push({ key: 'search', label: applied.search });
    }
    if (applied.categoryId) {
      const category = this.categories().find((c) => String(c.id) === applied.categoryId);
      chips.push({
        key: 'categoryId',
        label: category ? this.categoryName(category) : applied.categoryId,
      });
    }
    if (applied.brandId) {
      const brand = this.brands().find((b) => String(b.id) === applied.brandId);
      chips.push({
        key: 'brandId',
        label: brand ? this.brandName(brand) : applied.brandId,
      });
    }
    if (applied.availability) {
      chips.push({ key: 'availability', label: this.c('inStockOnly') });
    }
    if (applied.minPrice || applied.maxPrice) {
      chips.push({ key: 'price', label: this.priceBandLabel(applied.minPrice, applied.maxPrice) });
    }
    if (applied.sortBy) {
      const sort = this.sortOptions().find((option) => option.value === applied.sortBy);
      chips.push({
        key: 'sortBy',
        label: sort?.label ?? applied.sortBy,
      });
    }
    return chips;
  });

  /* ---- View-only helpers (no data/query logic) ---- */
  readonly skeletons = [1, 2, 3, 4, 5, 6, 7, 8];

  readonly activeCategory = computed(() => {
    const id = this.appliedFilters().categoryId;
    return id ? (this.categories().find((c) => String(c.id) === id) ?? null) : null;
  });

  readonly activeBrand = computed(() => {
    const id = this.appliedFilters().brandId;
    return id ? (this.brands().find((b) => String(b.id) === id) ?? null) : null;
  });

  readonly heroTitle = computed(() => {
    this.locale.locale();
    const category = this.activeCategory();
    const brand = this.activeBrand();
    if (category) return this.categoryName(category);
    if (brand) return this.brandName(brand);
    return this.t('shop');
  });

  readonly totalPages = computed(() => Math.max(1, Math.ceil(this.totalCount() / this.pageSize)));

  /**
   * Search-engine view of the listing: clean category/brand landing pages are indexable with a
   * self-referencing canonical; search, sort and multi-filter combinations are `noindex,follow`
   * so crawl budget goes to the canonical listings.
   */
  private readonly applySeo = effect(() => {
    const filters = this.appliedFilters();
    const category = this.activeCategory();
    const brand = this.activeBrand();
    const page = this.page();
    const products = this.products();
    this.locale.locale();
    untracked(() => {
      const filterCount = [filters.categoryId, filters.brandId].filter(Boolean).length;
      const narrowed = !!filters.availability || !!filters.minPrice || !!filters.maxPrice;
      const noindex = !!filters.search || !!filters.sortBy || filterCount > 1 || narrowed;
      const params = new URLSearchParams();
      if (filters.categoryId) params.set('categoryId', filters.categoryId);
      else if (filters.brandId) params.set('brandId', filters.brandId);
      if (page > 1) params.set('page', String(page));
      const query = params.toString();
      const path = `/shop${query ? `?${query}` : ''}`;
      const pageSuffix = page > 1 ? ` – ${this.c('page')} ${page}` : '';

      const landing = category ?? brand;
      if (landing) {
        const nameEn = landing.name;
        const nameAr = landing.nameAr || landing.name;
        this.seo.applyPage({
          title: `${nameEn}${pageSuffix}`,
          titleAr: `${nameAr}${pageSuffix}`,
          description: COPY.seoCategoryDescription.en.replace('{name}', nameEn),
          descriptionAr: COPY.seoCategoryDescription.ar.replace('{name}', nameAr),
          imageUrl: landing.imageUrl,
          path,
          noindex,
        });
        this.seo.setBreadcrumbs([
          { label: this.t('shop'), path: '/shop' },
          { label: this.locale.pick(nameEn, nameAr) },
        ]);
      } else {
        this.seo.applyPage({
          title: `${COPY.seoTitle.en}${pageSuffix}`,
          titleAr: `${COPY.seoTitle.ar}${pageSuffix}`,
          description: COPY.lead.en,
          descriptionAr: COPY.lead.ar,
          path,
          noindex: noindex || (!!(filters.categoryId || filters.brandId) && !landing),
        });
        this.seo.setBreadcrumbs([{ label: this.t('shop') }]);
      }

      this.seo.setStructuredData(
        'shop-products',
        noindex
          ? null
          : itemListSchema(
              this.heroTitle(),
              products.slice(0, 24).map((item) => ({
                name: this.productTitle(item),
                url: this.seo.localizedUrl(`/product/${item.slug}`),
                image: this.seo.absoluteImageUrl(item.imageUrl),
              }))
            )
      );
    });
  });

  /** Page numbers with `0` standing in for an ellipsis gap. */
  readonly pageItems = computed(() => {
    const total = this.totalPages();
    const current = this.page();
    const set = new Set([1, total, current - 1, current, current + 1]);
    const pages = [...set].filter((n) => n >= 1 && n <= total).sort((a, b) => a - b);
    const items: number[] = [];
    pages.forEach((n, i) => {
      if (i > 0 && n - pages[i - 1] > 1) items.push(0);
      items.push(n);
    });
    return items;
  });

  selectCategory(categoryId: string): void {
    this.filters.patchValue({ categoryId });
    this.applyFilters();
  }

  setSort(value: string): void {
    this.filters.patchValue({ sortBy: value });
    this.syncUrl(1);
  }

  applyFilters(): void {
    this.syncUrl(1);
  }

  clearFilters(): void {
    this.filters.reset({ search: '', categoryId: '', brandId: '', sortBy: '', availability: '', minPrice: '', maxPrice: '' });
    this.syncUrl(1);
  }

  removeFilterChip(key: FilterKey): void {
    if (key === 'price') this.filters.patchValue({ minPrice: '', maxPrice: '' });
    else this.filters.patchValue({ [key]: '' });
    this.syncUrl(1);
  }

  /** Instant-apply controls on the desktop rail (the mobile drawer applies on its button). */
  setAvailability(inStockOnly: boolean, apply = true): void {
    this.filters.patchValue({ availability: inStockOnly ? 'instock' : '' });
    if (apply) this.syncUrl(1);
  }

  setPriceBand(min: string, max: string, apply = true): void {
    const current = this.filters.getRawValue();
    const same = current.minPrice === min && current.maxPrice === max;
    this.filters.patchValue(same ? { minPrice: '', maxPrice: '' } : { minPrice: min, maxPrice: max });
    if (apply) this.syncUrl(1);
  }

  isPriceBand(min: string, max: string): boolean {
    const f = this.filters.getRawValue();
    return f.minPrice === min && f.maxPrice === max;
  }

  priceBandLabel(min: string, max: string): string {
    return priceBandLabel(min, max, (en, ar) => this.locale.pick(en, ar));
  }

  /** Accepts only positive whole/decimal numbers from the URL; anything else is ignored. */
  private static priceParam(value: string | null): string {
    if (!value) return '';
    const n = Number(value);
    return Number.isFinite(n) && n > 0 ? String(Math.round(n * 100) / 100) : '';
  }

  applyMobileFilters(): void {
    this.mobileFiltersOpen.set(false);
    this.syncUrl(1);
  }

  clearMobileFilters(): void {
    this.mobileFiltersOpen.set(false);
    this.clearFilters();
  }

  goToPage(nextPage: number): void {
    this.syncUrl(nextPage);
    if (typeof window !== 'undefined') {
      window.scrollTo({ top: 0, behavior: 'smooth' });
    }
  }

  private syncUrl(page: number): void {
    const { search, categoryId, brandId, sortBy, availability, minPrice, maxPrice } = this.filters.getRawValue();
    const queryParams: Record<string, string> = {};
    if (availability) queryParams['availability'] = availability;
    const min = ShopPageComponent.priceParam(minPrice);
    const max = ShopPageComponent.priceParam(maxPrice);
    // Swap a reversed range rather than returning nothing.
    const [lo, hi] = min && max && Number(min) > Number(max) ? [max, min] : [min, max];
    if (lo) queryParams['minPrice'] = lo;
    if (hi) queryParams['maxPrice'] = hi;
    if (search) queryParams['search'] = search;
    if (categoryId) queryParams['categoryId'] = categoryId;
    if (brandId) queryParams['brandId'] = brandId;
    if (sortBy) queryParams['sortBy'] = sortBy;
    if (page > 1) queryParams['page'] = String(page);
    this.router.navigate([], { relativeTo: this.route, queryParams });
  }

  reload(): void {
    this.load();
  }

  private load(): void {
    this.loads.next();
  }

  private request(): Observable<unknown> {
    this.loading.set(true);
    this.error.set(null);
    const { search, categoryId, brandId, sortBy, availability, minPrice, maxPrice } = this.filters.getRawValue();
    return this.catalogue
      .listProducts({
        search: search || undefined,
        categoryId: categoryId ? Number(categoryId) : undefined,
        brandId: brandId ? Number(brandId) : undefined,
        sortBy: sortBy || undefined,
        availability: availability || undefined,
        minPrice: minPrice ? Number(minPrice) : undefined,
        maxPrice: maxPrice ? Number(maxPrice) : undefined,
        page: this.page(),
        pageSize: this.pageSize,
      })
      .pipe(
        tap((result) => {
          this.products.set(result.items);
          this.totalCount.set(result.totalCount);
          this.closestAnswer.set(!!result.closestMatches);
          this.loading.set(false);
        }),
        catchError(() => {
          this.error.set(this.t('productsLoadError'));
          this.loading.set(false);
          return EMPTY;
        }),
      );
  }
}
