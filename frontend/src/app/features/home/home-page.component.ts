import { NgTemplateOutlet, isPlatformBrowser } from '@angular/common';
import { productOptionChips, ProductOptionChips } from '../../core/utils/product-option-chips';
import { ChangeDetectionStrategy, Component, computed, inject, OnDestroy, OnInit, PLATFORM_ID, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { catchError, map, switchMap } from 'rxjs/operators';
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
import { ProductCardPricing, resolveProductCardPricing } from '../../core/utils/product-card-pricing';
import { HomeFinderComponent } from './sections/home-finder.component';
import { HomeWhyComponent } from './sections/home-why.component';
import { HomeGoalsComponent } from './sections/home-goals.component';
import { HomeReviewsComponent } from './sections/home-reviews.component';
import { HomeNewsletterComponent } from './sections/home-newsletter.component';
import { HomeFlashDealsComponent } from './sections/home-flash-deals.component';
import { HomeRailTab, HomeTabbedRailComponent } from './sections/home-tabbed-rail.component';
import { HomeBundlesComponent } from './sections/home-bundles.component';
import { HomeDiscoverComponent } from './sections/home-discover.component';
import { HomeServicesComponent } from './sections/home-services.component';
import { HomeBlogComponent } from './sections/home-blog.component';
import { HomePromosComponent, HomePromoTile } from './sections/home-promos.component';
import { HomeShortcut, HomeShortcutsComponent } from './sections/home-shortcuts.component';
import { HomeDealBox, HomeDealBoxItem, HomeDealBoxesComponent } from './sections/home-deal-boxes.component';
import { WhatsAppService, WhatsAppSettings } from '../../core/services/whatsapp.service';
import { formatIwnCurrency } from '../../core/utils/iwn-currency';
import { OrderService } from '../../core/services/order.service';
import { CartItem } from '../../core/models/cart.models';
import { BlogService } from '../../core/services/blog.service';
import { BlogPostSummary } from '../../core/models/blog.models';
import { RecentlyViewedService } from '../../core/services/recently-viewed.service';
import { HomeHeroComponent, HomeHeroMedia, HomeHeroPhoto, HomeHeroPromo } from './home-hero.component';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { itemListSchema } from '../../core/seo/structured-data';
import { SeoService } from '../../core/services/seo.service';
import { UiProductCardComponent, UiQuickViewComponent, UiSkeletonComponent, UiProductRailComponent } from '../../shared/ui';
import { categoryIcon } from '../../core/utils/category-icon';
import { resolveShopGoals } from '../../core/utils/shop-goals';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    RouterLink,
    NgTemplateOutlet,
    UiProductCardComponent,
    UiQuickViewComponent,
    UiSkeletonComponent,
    UiProductRailComponent,
    HomeHeroComponent,
    HomeFinderComponent,
    HomeWhyComponent,
    HomeFlashDealsComponent,
    HomeTabbedRailComponent,
    HomeBundlesComponent,
    HomeGoalsComponent,
    HomeReviewsComponent,
    HomeDiscoverComponent,
    HomeServicesComponent,
    HomeBlogComponent,
    HomeNewsletterComponent,
    HomePromosComponent,
    HomeShortcutsComponent,
    HomeDealBoxesComponent,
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
  private readonly blogApi = inject(BlogService);
  private readonly platformId = inject(PLATFORM_ID);
  private readonly reviewsApi = inject(ReviewService);
  private readonly seo = inject(SeoService);
  private readonly ordersApi = inject(OrderService);
  private readonly whatsappApi = inject(WhatsAppService);

  readonly whatsapp = signal<WhatsAppSettings | null>(null);

  readonly flashSales = signal<FlashSaleSummary[]>([]);
  readonly combos = signal<ComboOfferSummary[]>([]);
  readonly categories = signal<Category[]>([]);
  readonly bestSellers = signal<ProductListItem[]>([]);
  readonly newArrivals = signal<ProductListItem[]>([]);
  readonly discountedProducts = signal<ProductListItem[]>([]);
  readonly services = signal<ServiceSubscriptionSummary[]>([]);
  readonly blogPosts = signal<BlogPostSummary[]>([]);
  /** Products from the shopper's recent orders (browser + signed in only). */
  readonly buyAgain = signal<ProductListItem[]>([]);
  readonly categorySections = signal<CategoryProductSection[]>([]);
  readonly videoBanner = signal<VideoBanner | null>(null);
  readonly flashPrices = signal<FlashSaleProductPrice[]>([]);
  readonly loadingPromos = signal(true);
  readonly loadingMerch = signal(true);
  readonly loadingProducts = signal(true);
  readonly loadingReviews = signal(true);
  readonly featuredReviews = signal<FeaturedReview[]>([]);
  readonly wishlistBusyId = signal<number | null>(null);
  readonly quickAddBusyId = signal<number | null>(null);
  /** Product open in the quick-view dialog (from any card on the page). */
  readonly quickViewProduct = signal<ProductListItem | null>(null);

  /** Only summarise real reviews; the static fallbacks must not pose as data. */
  readonly reviewSummary = computed(() => {
    const reviews = this.featuredReviews();
    if (reviews.length === 0) return null;
    const average = reviews.reduce((sum, review) => sum + review.rating, 0) / reviews.length;
    return { average, count: reviews.length };
  });

  /** The live flash sale ending soonest (drives the flash-deals block). */
  readonly liveSale = computed(() => {
    const now = Date.now();
    return (
      this.flashSales()
        .filter((sale) => new Date(sale.endDate).getTime() > now)
        .sort((x, y) => new Date(x.endDate).getTime() - new Date(y.endDate).getTime())[0] ?? null
    );
  });

  /** Best sellers / New / On sale behind tabs ("On sale" only when the deals block shows a flash sale instead). */
  readonly pickTabs = computed((): HomeRailTab[] => {
    const tabs: HomeRailTab[] = [
      { id: 'best', label: this.t('bestSellers'), icon: 'trending_up', products: this.bestSellers(), link: '/shop', params: { sortBy: 'trending' } },
      { id: 'new', label: this.t('newArrivals'), icon: 'fiber_new', products: this.newArrivals(), link: '/shop', params: { sortBy: 'new' } },
    ];
    if (this.liveSale()) {
      tabs.push({ id: 'sale', label: this.t('homeDealsOnSale'), icon: 'sell', products: this.discountedProducts(), link: '/offers' });
    }
    return tabs;
  });

  /** One tab per department that has at least two products. */
  readonly departmentTabs = computed((): HomeRailTab[] =>
    this.categoryRails()
      .slice(0, 6)
      // The fullest department opens first, so the row is not half empty.
      .sort((a, b) => b.products.length - a.products.length)
      .map((section) => ({
        id: `c${section.category.id}`,
        label: this.categoryName(section.category),
        icon: categoryIcon(section.category),
        products: section.products,
        link: '/shop',
        params: { categoryId: String(section.category.id) },
      })),
  );

  /** "Buy it again" for returning customers, else "Recently viewed" (2+ products). */
  readonly personalRail = computed(() => {
    if (this.buyAgain().length > 1) {
      return { title: this.t('homeBuyAgainTitle'), products: this.buyAgain() };
    }
    if (this.recentProducts().length > 1) {
      return { title: this.t('homeRecentTitle'), products: this.recentProducts() };
    }
    return null;
  });

  /** Store photo for the "Our stores" teaser. */
  readonly storePhoto = '/images/stores/store-front.webp';

  readonly welcomePoints = computed(() => [
    this.t('homeWelcomePoint1'),
    this.t('homeWelcomePoint2'),
    this.t('homeWelcomePoint3'),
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

  /** Departments with at least two products get their own rail. */
  readonly categoryRails = computed(() => this.categorySections().filter((s) => s.products.length >= 2));

  /** Hero media: the admin video banner, its poster, or the store photo fallback. */
  readonly heroMedia = computed((): HomeHeroMedia => {
    const banner = this.videoBanner();
    const poster = banner?.hasPoster && banner.posterUrl ? this.catalogue.resolveImageUrl(banner.posterUrl) : null;
    if (banner?.hasVideo && banner.videoUrl) {
      return { video: this.catalogue.resolveImageUrl(banner.videoUrl), image: poster ?? HomePageComponent.heroFallbackPhoto };
    }
    return { video: null, image: poster ?? HomePageComponent.heroFallbackPhoto };
  });

  /** Banner slides: up to two live flash sales and two combos (real promotions only). */
  readonly heroPromos = computed(() => {
    const now = Date.now();
    const promos: HomeHeroPromo[] = [];
    for (const sale of this.flashSales().filter((s) => new Date(s.endDate).getTime() > now).slice(0, 2)) {
      promos.push({ kind: 'flash', title: this.flashName(sale), link: ['/flash-sales', sale.id], image: sale.imageUrl ? this.catalogue.resolveImageUrl(sale.imageUrl, 800) : null, endDate: sale.endDate });
    }
    for (const combo of this.combos().slice(0, 2)) {
      promos.push({ kind: 'combo', title: this.comboName(combo), link: ['/combos', combo.id], image: combo.imageUrl ? this.catalogue.resolveImageUrl(combo.imageUrl, 800) : null, savings: Math.round(combo.savingsPercent ?? 0) });
    }
    return promos;
  });

  /** The department with food and snacks, when the shop has one. */
  private readonly snackSection = computed(() => this.categorySections().find((s) => /food|snack/i.test(s.category.name)) ?? null);

  /** Shop photos after the store banner; only for things the shop really has. */
  readonly heroPhotos = computed((): HomeHeroPhoto[] => {
    const photos: HomeHeroPhoto[] = [];
    const snacks = this.snackSection();
    if (snacks) {
      photos.push({
        kind: 'photo', title: this.t('homeSlideSnackTitle'), lead: this.t('homeSlideSnackLead'), cta: this.t('shopNow'),
        link: ['/shop'], params: { categoryId: String(snacks.category.id) }, image: this.storePhoto, position: '50% 88%', tone: 'yellow',
      });
    }
    if (this.services().length > 0) {
      photos.push({
        kind: 'photo', title: this.t('homeSlideServiceTitle'), lead: this.t('homeSlideServiceLead'), cta: this.t('homeSlideServiceCta'),
        link: ['/services'], image: HomePageComponent.heroFallbackPhoto, position: '20% 50%', tone: 'mint',
      });
    }
    return photos;
  });

  /** The four small promotions beside the banner. */
  readonly promoTiles = computed((): HomePromoTile[] => {
    const snacks = this.snackSection();
    const cheapest = snacks ? this.withPhoto(snacks.products).sort((x, y) => this.cardPricing(x).price - this.cardPricing(y).price)[0] : undefined;
    const chat = this.whatsapp();
    return [
      { id: 'pay', tone: 'deal', icon: 'credit_card', title: this.t('homePromoPayTitle'), lead: this.t('homePromoPayLead'), link: ['/shop'] },
      snacks && cheapest
        ? {
            id: 'snacks', tone: 'soft', icon: 'cookie', title: this.categoryName(snacks.category),
            lead: this.t('homePromoFrom').replace('{price}', formatIwnCurrency(this.cardPricing(cheapest).price, this.locale)),
            image: this.catalogue.resolveImageUrl(cheapest.imageUrl, 120), link: ['/shop'], params: { categoryId: String(snacks.category.id) },
          }
        : { id: 'new', tone: 'soft', icon: 'fiber_new', title: this.t('newArrivals'), lead: this.t('homeCollectionNewLead'), link: ['/shop'], params: { sortBy: 'new' } },
      { id: 'combos', tone: 'soft', icon: 'redeem', title: this.t('homePromoComboTitle'), lead: this.t('homePromoComboLead'), link: ['/combos'] },
      chat?.enabled && chat.phoneNumber
        ? {
            id: 'advice', tone: 'dark', icon: 'chat', title: this.t('homePromoAdviceTitle'), lead: this.t('homePromoAdviceLead'),
            href: this.whatsappApi.buildChatUrl(chat.phoneNumber, this.locale.pick(chat.defaultMessage, chat.defaultMessageAr)),
          }
        : { id: 'finder', tone: 'dark', icon: 'quiz', title: this.t('homeShortcutFinder'), lead: this.t('homePromoFinderLead'), link: ['/finder'] },
    ];
  });

  /** Round shortcuts: up to four departments, then combos, brands, services and the finder. */
  readonly shortcuts = computed((): HomeShortcut[] => [
    ...this.categories().slice(0, 4).map((category): HomeShortcut => {
      const products = this.categorySections().find((s) => s.category.id === category.id)?.products ?? [];
      const image = category.imageUrl || this.withPhoto(products)[0]?.imageUrl;
      return {
        id: `c${category.id}`, label: this.categoryName(category), icon: this.categoryIcon(category),
        image: image ? this.catalogue.resolveImageUrl(image, 240) : null, link: ['/shop'], params: { categoryId: String(category.id) },
      };
    }),
    { id: 'combos', label: this.t('combos'), icon: 'redeem', link: ['/combos'] },
    { id: 'offers', label: this.t('navOffers'), icon: 'local_offer', link: ['/offers'] },
    { id: 'services', label: this.t('navWellnessServices'), icon: 'self_improvement', link: ['/services'] },
    { id: 'finder', label: this.t('homeShortcutFinder'), icon: 'quiz', link: ['/finder'] },
  ]);

  /** Up to three departments and one box under a price, four products in each. */
  readonly dealBoxes = computed((): HomeDealBox[] => {
    const boxes: HomeDealBox[] = this.categorySections()
      .filter((s) => this.withPhoto(s.products).length >= 4)
      .slice(0, 3)
      .map((s, i) => ({
        id: `c${s.category.id}`, title: this.categoryName(s.category), tone: i % 2 === 0 ? 'green' : 'mint', params: { categoryId: String(s.category.id) },
        items: this.withPhoto(s.products).slice(0, 4).map((p) => this.boxItem(p)),
      }));
    const max = HomePageComponent.budgetPrice;
    const all = [...this.discountedProducts(), ...this.bestSellers(), ...this.newArrivals()];
    const cheap = this.withPhoto(all.filter((p, i) => all.findIndex((x) => x.id === p.id) === i)).filter((p) => this.cardPricing(p).price < max);
    if (cheap.length >= 4) {
      boxes.push({
        id: 'budget', tone: 'yellow', title: this.t('homeUnderPrice').replace('{price}', this.locale.pick(`AED ${max}`, `${max} د.إ`)),
        params: { maxPrice: String(max) }, items: cheap.slice(0, 4).map((p) => this.boxItem(p)),
      });
    }
    return boxes;
  });

  private withPhoto(products: ProductListItem[]): ProductListItem[] {
    return products.filter((p) => p.inStock && p.imageUrl);
  }

  private boxItem(product: ProductListItem): HomeDealBoxItem {
    const { price, listPrice } = this.cardPricing(product);
    return {
      slug: product.slug, title: this.productTitle(product), image: this.catalogue.resolveImageUrl(product.imageUrl, 320), price,
      was: listPrice > price ? listPrice : 0,
      discount: listPrice > price ? Math.floor(((listPrice - price) / listPrice) * 100) : 0,
    };
  }

  /** Best real discount among the products on sale now (whole %, rounded down). */
  readonly maxDiscount = computed(() => {
    let best = 0;
    for (const p of this.discountedProducts()) {
      const { price, listPrice } = this.cardPricing(p);
      if (listPrice > price && listPrice > 0) best = Math.max(best, (listPrice - price) / listPrice);
    }
    return Math.floor(best * 100);
  });

  readonly goals = computed(() => resolveShopGoals(this.categories()));
  /** Browser-only; filled from localStorage + live product data. */
  readonly recentProducts = signal<ProductListItem[]>([]);
  private readonly recentlyViewed = inject(RecentlyViewedService);

  /** Store photo shown in the hero until an admin video/poster banner is uploaded. */
  private static readonly heroFallbackPhoto = '/images/stores/store-inside.webp';
  /** "Under AED 150" box. */
  private static readonly budgetPrice = 150;
  private static readonly homeSectionLimit = 4;
  private static readonly productSectionSize = 12;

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

  /** First product picture of a list, for the collection cards. */
  collectionImage(products: ProductListItem[]): string | null {
    const url = products.find((p) => p.imageUrl)?.imageUrl;
    return url ? this.catalogue.resolveImageUrl(url, 160) : null;
  }

  /** This product's own cart line (not a combo line), used for the card's quantity stepper. */
  cartLine(product: ProductListItem): CartItem | null {
    const items = this.cart.cart()?.items ?? [];
    return items.find((item) => item.productId === product.id && !item.comboOfferId) ?? null;
  }

  /** Stepper on a card: +1 / -1 on the cart line; at 1, minus removes it. */
  changeQuantity(product: ProductListItem, delta: 1 | -1): void {
    const line = this.cartLine(product);
    if (!line) return;
    const next = line.quantity + delta;
    if (delta > 0 && line.maxQuantity > 0 && next > line.maxQuantity) return;
    this.quickAddBusyId.set(product.id);
    const request = next <= 0 ? this.cart.removeItem(line.lineId) : this.cart.updateQuantity(line.lineId, next);
    request.subscribe({
      next: () => this.quickAddBusyId.set(null),
      error: (err) => {
        this.quickAddBusyId.set(null);
        this.cart.announceUpdateFailed(err);
      },
    });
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

  cardOptions(product: ProductListItem): ProductOptionChips {
    return productOptionChips(product, this.locale);
  }

  cardPricing(product: ProductListItem): ProductCardPricing {
    return resolveProductCardPricing(product, this.flashPrices());
  }

  isInWishlist(productId: number): boolean {
    return this.wishlist.isInWishlist(productId);
  }

  toggleWishlist(_event: Event, productId: number): void {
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
    // Prefer distinct products per rail, but never empty a rail on a small
    // catalogue: fall back to the unfiltered list when too few remain.
    const minRail = 4;
    const uniqueBest = best.filter((product) => !seen.has(product.id));
    const bestSellers = uniqueBest.length >= minRail ? uniqueBest : best;
    for (const product of bestSellers) {
      seen.add(product.id);
    }
    const uniqueNew = newest.filter((product) => !seen.has(product.id));
    const newArrivals = uniqueNew.length >= minRail ? uniqueNew : newest;
    return { discounted, bestSellers, newArrivals };
  }

  ngOnInit(): void {
    if (this.auth.isAuthenticated()) {
      this.wishlist.loadProductIds().subscribe();
    }
    this.whatsappApi.getSettings().subscribe((settings) => this.whatsapp.set(settings));
    this.recentlyViewed.loadProducts().subscribe((items) => this.recentProducts.set(items));
    // Below-the-fold extras load in the browser only, so server rendering /
    // prerendering (which shares one API rate-limit bucket) stays lean.
    if (isPlatformBrowser(this.platformId)) {
      this.loadBuyAgain();
      this.blogApi
        .listPosts()
        .pipe(catchError(() => of([] as BlogPostSummary[])))
        .subscribe((posts) => this.blogPosts.set(posts ?? []));
      this.servicesApi
        .listServices()
        .pipe(catchError(() => of([] as ServiceSubscriptionSummary[])))
        .subscribe((services) => this.services.set((services ?? []).slice(0, HomePageComponent.homeSectionLimit)));
    }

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
        .getCategoryProductSections(6, 12)
        .pipe(catchError(() => of([] as CategoryProductSection[]))),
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

  /** Products from the last three orders, newest first, de-duplicated (up to 8). */
  private loadBuyAgain(): void {
    if (!this.auth.isAuthenticated()) return;
    this.ordersApi
      .listMyOrders()
      .pipe(
        map((orders) =>
          [...(orders ?? [])]
            .filter((order) => !/cancel/i.test(order.orderStatus ?? ''))
            .sort((x, y) => new Date(y.orderDate).getTime() - new Date(x.orderDate).getTime())
            .slice(0, 3),
        ),
        switchMap((orders) =>
          orders.length === 0
            ? of([])
            : forkJoin(orders.map((order) => this.ordersApi.getOrder(order.id).pipe(catchError(() => of(null))))),
        ),
        map((details) => {
          const slugs: string[] = [];
          for (const order of details) {
            for (const line of order?.items ?? []) {
              if (line.slug && !slugs.includes(line.slug)) slugs.push(line.slug);
            }
          }
          return slugs.slice(0, 8);
        }),
        switchMap((slugs) => this.recentlyViewed.loadBySlugs(slugs)),
        catchError(() => of([] as ProductListItem[])),
      )
      .subscribe((products) => this.buyAgain.set(products));
  }

  ngOnDestroy(): void {
    this.seo.clearStructuredData('home-organization');
    this.seo.clearStructuredData('home-website');
    this.seo.clearStructuredData('home-featured-products');
  }
}
