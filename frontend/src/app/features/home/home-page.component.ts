import { DecimalPipe, NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnDestroy, OnInit, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import {
  Category,
  CategoryProductSection,
  ProductListItem,
} from '../../core/models/catalogue.models';
import { ComboOfferSummary } from '../../core/models/combo-offer.models';
import { FlashSaleProductPrice, FlashSaleSummary } from '../../core/models/flash-sale.models';
import { ServiceSubscriptionSummary } from '../../core/models/service.models';
import { CatalogueService } from '../../core/services/catalogue.service';
import { CartService } from '../../core/services/cart.service';
import { ComboOfferService } from '../../core/services/combo-offer.service';
import { FlashSaleService } from '../../core/services/flash-sale.service';
import { VideoBanner, VideoBannerService } from '../../core/services/video-banner.service';
import { ServiceSubscriptionService } from '../../core/services/service-subscription.service';
import { LocaleService } from '../../core/services/locale.service';
import { AuthService } from '../../core/services/auth.service';
import { WishlistService } from '../../core/services/wishlist.service';
import { ReviewService } from '../../core/services/review.service';
import {
  productQuickAddButtonLabel,
  quickAddProduct,
  shouldNavigateToProductForQuickAdd,
} from '../../core/utils/product-quick-add';
import { FeaturedReview } from '../../core/models/review.models';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { ProductCardPricing, resolveProductCardPricing } from '../../core/utils/product-card-pricing';
import { FlashSaleCountdownComponent } from '../promotions/flash-sale-countdown.component';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { itemListSchema } from '../../core/seo/structured-data';
import { SeoService } from '../../core/services/seo.service';
import { environment } from '../../../environments/environment';
import {
  UiBadgeComponent,
  UiProductCardComponent,
  UiSkeletonComponent,
  UiSectionHeaderComponent,
  UiReviewCardComponent,
  UiRatingStarsComponent,
  UiPriceComponent,
} from '../../shared/ui';
import { RevealOnScrollDirective } from '../../shared/directives/reveal-on-scroll.directive';
import { STORE_BRANCHES, STORE_CONTACT } from '../../core/utils/store-branches';
import { StorefrontNavService } from '../../core/services/storefront-nav.service';
import { categoryIcon } from '../../core/utils/category-icon';
import { resolveShopGoals } from '../../core/utils/shop-goals';

type DealsTab = 'flash' | 'sale' | 'combos';
type ProductsTab = 'best' | 'new';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    RouterLink,
    DecimalPipe,
    NgTemplateOutlet,
    IwnCurrencyPipe,
    FlashSaleCountdownComponent,
    UiBadgeComponent,
    UiProductCardComponent,
    UiSkeletonComponent,
    UiSectionHeaderComponent,
    UiReviewCardComponent,
    UiRatingStarsComponent,
    UiPriceComponent,
    RevealOnScrollDirective,
  ],
  templateUrl: './home-page.component.html',
  styleUrl: './home-page.component.css',
})
export class HomePageComponent implements OnInit, OnDestroy {
  readonly catalogue = inject(CatalogueService);
  readonly locale = inject(LocaleService);
  readonly auth = inject(AuthService);
  readonly wishlist = inject(WishlistService);
  private readonly cart = inject(CartService);
  private readonly router = inject(Router);
  private readonly flashSalesApi = inject(FlashSaleService);
  private readonly combosApi = inject(ComboOfferService);
  private readonly videoBannerApi = inject(VideoBannerService);
  private readonly servicesApi = inject(ServiceSubscriptionService);
  private readonly reviewsApi = inject(ReviewService);
  private readonly seo = inject(SeoService);

  readonly flashSales = signal<FlashSaleSummary[]>([]);
  readonly combos = signal<ComboOfferSummary[]>([]);
  readonly categories = signal<Category[]>([]);
  readonly bestSellers = signal<ProductListItem[]>([]);
  readonly newArrivals = signal<ProductListItem[]>([]);
  readonly discountedProducts = signal<ProductListItem[]>([]);
  readonly services = signal<ServiceSubscriptionSummary[]>([]);
  readonly categorySections = signal<CategoryProductSection[]>([]);
  readonly selectedCategoryId = signal<number | null>(null);
  readonly videoBanner = signal<VideoBanner | null>(null);
  readonly flashPrices = signal<FlashSaleProductPrice[]>([]);
  readonly loadingPromos = signal(true);
  readonly loadingMerch = signal(true);
  readonly loadingProducts = signal(true);
  readonly loadingReviews = signal(true);
  readonly featuredReviews = signal<FeaturedReview[]>([]);
  readonly wishlistBusyId = signal<number | null>(null);
  readonly quickAddBusyId = signal<number | null>(null);

  /** Deals band: one tinted section with tabs for whichever promo data exists. */
  readonly dealsTabChoice = signal<DealsTab | null>(null);
  readonly dealsTabs = computed(() => {
    const tabs: { id: DealsTab; label: string; icon: string }[] = [];
    if (this.flashSales().length > 0) tabs.push({ id: 'flash', label: this.t('flashSales'), icon: 'bolt' });
    if (this.discountedProducts().length > 0) tabs.push({ id: 'sale', label: this.t('homeDealsOnSale'), icon: 'sell' });
    if (this.combos().length > 0) tabs.push({ id: 'combos', label: this.t('comboOffers'), icon: 'inventory_2' });
    return tabs;
  });
  readonly activeDealsTab = computed<DealsTab | null>(() => {
    const tabs = this.dealsTabs();
    const chosen = this.dealsTabChoice();
    return tabs.find((tab) => tab.id === chosen)?.id ?? tabs[0]?.id ?? null;
  });
  readonly dealsViewAllLink = computed(() => {
    switch (this.activeDealsTab()) {
      case 'flash':
        return '/flash-sales';
      case 'combos':
        return '/combos';
      default:
        return '/offers';
    }
  });

  /** Best sellers / new arrivals share one tabbed rail. */
  readonly productsTabChoice = signal<ProductsTab | null>(null);
  readonly productsTabs = computed(() => {
    const tabs: { id: ProductsTab; label: string }[] = [];
    if (this.bestSellers().length > 0) tabs.push({ id: 'best', label: this.t('bestSellers') });
    if (this.newArrivals().length > 0) tabs.push({ id: 'new', label: this.t('newArrivals') });
    return tabs;
  });
  readonly activeProductsTab = computed<ProductsTab | null>(() => {
    const tabs = this.productsTabs();
    const chosen = this.productsTabChoice();
    return tabs.find((tab) => tab.id === chosen)?.id ?? tabs[0]?.id ?? null;
  });
  readonly activeProducts = computed(() =>
    this.activeProductsTab() === 'new' ? this.newArrivals() : this.bestSellers(),
  );

  /** Opener tiles: up to 5 categories plus an "All products" tile. */
  readonly introCategories = computed(() => this.categories().slice(0, 5));

  /** Only summarise real reviews; the static fallbacks must not pose as data. */
  readonly reviewSummary = computed(() => {
    const reviews = this.featuredReviews();
    if (reviews.length === 0) return null;
    const average = reviews.reduce((sum, review) => sum + review.rating, 0) / reviews.length;
    return { average, count: reviews.length };
  });

  readonly aboutPhotos = [
    'https://idealweightnutrition.ae/Images/Products/AboutUs00.jpeg',
    'https://idealweightnutrition.ae/Images/Products/AboutUs0.jpeg',
    'https://idealweightnutrition.ae/Images/Products/AboutUs1.jpeg',
    'https://idealweightnutrition.ae/Images/Products/AboutUs2.jpeg',
    'https://idealweightnutrition.ae/Images/Products/AboutUs3.jpeg',
  ];
  readonly aboutPhoto = signal(0);
  readonly welcomePoints = computed(() => [
    this.t('homeWelcomePoint1'),
    this.t('homeWelcomePoint2'),
    this.t('homeWelcomePoint3'),
  ]);
  readonly branches = computed(() =>
    STORE_BRANCHES.map((b) => ({ name: this.t(b.nameKey), address: this.t(b.addressKey), map: b.mapUrl })),
  );
  readonly contact = STORE_CONTACT;
  readonly whyCards = computed(() => [
    { icon: 'verified', title: this.t('whyAuthenticTitle'), lead: this.t('whyAuthenticLead') },
    { icon: 'support_agent', title: this.t('whyExpertTitle'), lead: this.t('whyExpertLead') },
    { icon: 'local_shipping', title: this.t('whyUaeTitle'), lead: this.t('whyUaeLead') },
    { icon: 'storefront', title: this.t('whyBranchesTitle'), lead: this.t('whyBranchesLead') },
  ]);
  readonly aboutPoints = computed(() => [
    { icon: 'workspace_premium', label: this.t('aboutPointQuality') },
    { icon: 'favorite', label: this.t('aboutPointService') },
    { icon: 'local_shipping', label: this.t('aboutPointShipping') },
    { icon: 'storefront', label: this.t('aboutPointBranches') },
  ]);
  readonly seoPoints = computed(() => [
    { icon: 'verified', title: this.t('homeSeoOriginalTitle'), lead: this.t('homeSeoOriginalLead') },
    { icon: 'local_shipping', title: this.t('homeSeoDeliveryTitle'), lead: this.t('homeSeoDeliveryLead') },
    { icon: 'sell', title: this.t('homeSeoPriceTitle'), lead: this.t('homeSeoPriceLead') },
    { icon: 'forum', title: this.t('homeSeoAdviceTitle'), lead: this.t('homeSeoAdviceLead') },
  ]);
  readonly supplementRange = computed(() => [
    { icon: 'fitness_center', title: this.t('homeRangeProtein'), lead: this.t('homeRangeProteinLead') },
    { icon: 'trending_up', title: this.t('homeRangeMass'), lead: this.t('homeRangeMassLead') },
    { icon: 'local_fire_department', title: this.t('homeRangeCut'), lead: this.t('homeRangeCutLead') },
    { icon: 'medication', title: this.t('homeRangeVitamins'), lead: this.t('homeRangeVitaminsLead') },
    { icon: 'bolt', title: this.t('homeRangePerformance'), lead: this.t('homeRangePerformanceLead') },
    { icon: 'favorite', title: this.t('homeRangeWellness'), lead: this.t('homeRangeWellnessLead') },
  ]);
  readonly displayReviews = computed(() => {
    const apiReviews = this.featuredReviews();
    if (apiReviews.length > 0) {
      return apiReviews.map((review) => ({
        id: review.id,
        quote: review.comment,
        author: this.publicAuthorName(review.userName),
        location: review.location ?? null,
        rating: review.rating,
        verified: review.isVerifiedPurchase,
      }));
    }
    return [];
  });

  readonly activeCategoryProducts = computed(() => {
    const sections = this.categorySections();
    const selectedId = this.selectedCategoryId();
    const section =
      sections.find((s) => s.category.id === selectedId) ?? sections[0] ?? null;
    return section?.products ?? [];
  });

  readonly activeCategoryName = computed(() => {
    const sections = this.categorySections();
    const selectedId = this.selectedCategoryId();
    const section =
      sections.find((s) => s.category.id === selectedId) ?? sections[0] ?? null;
    if (!section) return '';
    return this.locale.pick(section.category.name, section.category.nameAr);
  });

  readonly nextFlashEndDate = computed(() => {
    const now = Date.now();
    return (
      this.flashSales()
        .map((sale) => sale.endDate)
        .filter((endDate) => new Date(endDate).getTime() > now)
        .sort()[0] ?? null
    );
  });

  /** Hero media: the admin video banner, its poster, or the store photo fallback. */
  readonly heroMedia = computed(() => {
    const banner = this.videoBanner();
    const poster = banner?.hasPoster && banner.posterUrl ? this.catalogue.resolveImageUrl(banner.posterUrl) : null;
    if (banner?.hasVideo && banner.videoUrl) {
      return { video: this.catalogue.resolveImageUrl(banner.videoUrl), image: poster ?? HomePageComponent.heroFallbackPhoto };
    }
    return { video: null, image: poster ?? HomePageComponent.heroFallbackPhoto };
  });

  /** Up to two live promotions floated over the hero media (real flash sales / combos only). */
  readonly heroPromos = computed(() => {
    const promos: { kind: 'flash' | 'combo'; title: string; link: unknown[]; image: string | null; endDate?: string; savings?: number }[] = [];
    const sale = this.flashSales().find((s) => new Date(s.endDate).getTime() > Date.now());
    if (sale) {
      promos.push({ kind: 'flash', title: this.flashName(sale), link: ['/flash-sales', sale.id], image: sale.imageUrl ? this.catalogue.resolveImageUrl(sale.imageUrl) : null, endDate: sale.endDate });
    }
    const combo = this.combos()[0];
    if (combo) {
      promos.push({ kind: 'combo', title: this.comboName(combo), link: ['/combos', combo.id], image: combo.imageUrl ? this.catalogue.resolveImageUrl(combo.imageUrl) : null, savings: Math.round(combo.savingsPercent ?? 0) });
    }
    return promos;
  });

  readonly goals = computed(() => resolveShopGoals(this.categories()));
  readonly brands = computed(() => this.nav.brands());

  /** Store photo shown in the hero until an admin video/poster banner is uploaded. */
  private static readonly heroFallbackPhoto = 'https://idealweightnutrition.ae/Images/Products/AboutUs2.jpeg';
  private readonly nav = inject(StorefrontNavService);
  private static readonly homeSectionLimit = 4;
  private static readonly productSectionSize = 8;

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  /** Picks a Material icon from the category name (EN or AR) for tiles without an image. */
  categoryIcon(category: Category): string {
    return categoryIcon(category);
  }

  /**
   * Picks up to `limit` reviews round-robin by reviewer (keeping the API's
   * quality order), so the same name repeats only when there aren't enough
   * different customers.
   */
  private diverseReviews(reviews: FeaturedReview[], limit: number): FeaturedReview[] {
    const groups = new Map<string, FeaturedReview[]>();
    for (const review of reviews) {
      const key = (review.userName ?? '').trim().toLowerCase() || `#${review.id}`;
      const list = groups.get(key);
      if (list) list.push(review);
      else groups.set(key, [review]);
    }
    const queues = [...groups.values()];
    const picked: FeaturedReview[] = [];
    while (picked.length < limit && queues.some((q) => q.length > 0)) {
      for (const queue of queues) {
        if (picked.length >= limit) break;
        const next = queue.shift();
        if (next) picked.push(next);
      }
    }
    return picked;
  }

  /** Some accounts use their email as the display name; never show it publicly. */
  private publicAuthorName(name: string | null | undefined): string {
    const value = (name ?? '').trim();
    if (!value.includes('@')) return value || this.t('homeVerifiedCustomer');
    const local = value.split('@')[0].replace(/[._\-+0-9]+/g, ' ').trim();
    const first = local.split(/\s+/)[0] ?? '';
    return first ? first.charAt(0).toUpperCase() + first.slice(1) : this.t('homeVerifiedCustomer');
  }

  reviewSummaryText(summary: { average: number; count: number }): string {
    return this.t('homeReviewsSummary')
      .replace('{avg}', summary.average.toFixed(1))
      .replace('{n}', String(summary.count));
  }

  slideLabel(index: number): string {
    return this.t('slideNumber').replace('{n}', String(index + 1));
  }

  productTitle(p: ProductListItem): string {
    return this.locale.pick(p.title, p.titleAr);
  }

  categoryName(c: Category): string {
    return this.locale.pick(c.name, c.nameAr);
  }

  flashName(sale: FlashSaleSummary): string {
    return this.locale.pick(sale.name, sale.nameAr);
  }

  comboName(combo: ComboOfferSummary): string {
    return this.locale.pick(combo.name, combo.nameAr);
  }

  serviceTitle(service: ServiceSubscriptionSummary): string {
    return this.locale.pick(service.title, service.titleAr);
  }

  serviceLead(service: ServiceSubscriptionSummary): string {
    return this.locale.pick(service.description ?? '', service.descriptionAr);
  }

  selectCategory(categoryId: number): void {
    this.selectedCategoryId.set(categoryId);
  }

  cardPricing(product: ProductListItem): ProductCardPricing {
    return resolveProductCardPricing(product, this.flashPrices());
  }

  isInWishlist(productId: number): boolean {
    return this.wishlist.isInWishlist(productId);
  }

  toggleWishlist(_event: Event, productId: number): void {
    if (!this.auth.isAuthenticated()) return;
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


  /** Organization / WebSite are emitted site-wide by AppComponent; home adds its product list. */
  private emitFeaturedProductsStructuredData(): void {
    this.seo.setStructuredData(
      'home-featured-products',
      itemListSchema(
        this.t('bestSellers'),
        this.bestSellers().slice(0, 8).map((item) => ({
          name: this.productTitle(item),
          url: this.seo.localizedUrl(`/product/${item.slug}`),
          image: this.seo.absoluteImageUrl(item.imageUrl),
        }))
      )
    );
  }

  private dedupeProductRails(
    discounted: ProductListItem[],
    best: ProductListItem[],
    newest: ProductListItem[],
  ): { discounted: ProductListItem[]; bestSellers: ProductListItem[]; newArrivals: ProductListItem[] } {
    const seen = new Set<number>();
    for (const product of discounted) {
      seen.add(product.id);
    }
    const bestSellers = best.filter((product) => !seen.has(product.id));
    for (const product of bestSellers) {
      seen.add(product.id);
    }
    const newArrivals = newest.filter((product) => !seen.has(product.id));
    return { discounted, bestSellers, newArrivals };
  }

  ngOnInit(): void {
    if (this.auth.isAuthenticated()) {
      this.wishlist.loadProductIds().subscribe();
    }
    this.nav.ensureLoaded();

    forkJoin({
      flash: this.flashSalesApi.listActive().pipe(catchError(() => of([] as FlashSaleSummary[]))),
      flashPrices: this.flashSalesApi.listProductPrices().pipe(catchError(() => of([] as FlashSaleProductPrice[]))),
      combos: this.combosApi.listActive().pipe(catchError(() => of([] as ComboOfferSummary[]))),
      banner: this.videoBannerApi.getPublicBanner().pipe(catchError(() => of(null))),
      categories: this.catalogue.listCategories().pipe(catchError(() => of([] as Category[]))),
      discounted: this.catalogue
        .listDiscountedProducts(HomePageComponent.productSectionSize)
        .pipe(catchError(() => of([] as ProductListItem[]))),
      categorySections: this.catalogue
        .getCategoryProductSections(6, 4)
        .pipe(catchError(() => of([] as CategoryProductSection[]))),
      services: this.servicesApi
        .listServices()
        .pipe(catchError(() => of([] as ServiceSubscriptionSummary[]))),
      bestSellers: this.catalogue
        .listProducts({
          page: 1,
          pageSize: HomePageComponent.productSectionSize,
          sortBy: 'trending',
          availability: 'instock',
        })
        .pipe(catchError(() => of({ items: [] as ProductListItem[], totalCount: 0, page: 1, pageSize: 8 }))),
      newArrivals: this.catalogue
        .listProducts({
          page: 1,
          pageSize: HomePageComponent.productSectionSize,
          sortBy: 'new',
          availability: 'instock',
        })
        .pipe(catchError(() => of({ items: [] as ProductListItem[], totalCount: 0, page: 1, pageSize: 8 }))),
      // Ask for the max pool (12) so we can pick 6 with as many different reviewers as possible.
      featuredReviews: this.reviewsApi.listFeatured(12).pipe(catchError(() => of([] as FeaturedReview[]))),
    }).subscribe({
      next: ({
        flash,
        flashPrices,
        combos,
        banner,
        categories,
        discounted,
        categorySections,
        services,
        bestSellers,
        newArrivals,
        featuredReviews,
      }) => {
        this.flashSales.set(flash.slice(0, HomePageComponent.homeSectionLimit));
        this.flashPrices.set(flashPrices);
        this.combos.set(combos.slice(0, HomePageComponent.homeSectionLimit));
        this.videoBanner.set(banner);
        this.categories.set(categories.slice(0, HomePageComponent.homeSectionLimit * 2));
        const rails = this.dedupeProductRails(discounted, bestSellers.items, newArrivals.items);
        this.discountedProducts.set(rails.discounted);
        this.categorySections.set(categorySections);
        if (categorySections.length > 0) {
          this.selectedCategoryId.set(categorySections[0].category.id);
        }
        this.services.set(services.slice(0, HomePageComponent.homeSectionLimit));
        this.bestSellers.set(rails.bestSellers);
        this.emitFeaturedProductsStructuredData();
        this.newArrivals.set(rails.newArrivals);
        this.featuredReviews.set(this.diverseReviews(featuredReviews, 6));
        this.loadingPromos.set(false);
        this.loadingMerch.set(false);
        this.loadingProducts.set(false);
        this.loadingReviews.set(false);
      },
      error: () => {
        this.loadingPromos.set(false);
        this.loadingMerch.set(false);
        this.loadingProducts.set(false);
        this.loadingReviews.set(false);
      },
    });
  }

  ngOnDestroy(): void {
    this.seo.clearStructuredData('home-organization');
    this.seo.clearStructuredData('home-website');
    this.seo.clearStructuredData('home-featured-products');
  }
}
