import { DecimalPipe, isPlatformBrowser } from '@angular/common';
import { BoughtTogetherMain, ProductBoughtTogetherComponent } from './product-bought-together.component';
import { STORE_BRANCHES } from '../../core/utils/store-branches';
import { RecentlyViewedService } from '../../core/services/recently-viewed.service';
import { ChangeDetectionStrategy, Component, ElementRef, computed, effect, inject, OnInit, PLATFORM_ID, signal, untracked, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { CatalogueService } from '../../core/services/catalogue.service';
import { CartService } from '../../core/services/cart.service';
import { AuthService } from '../../core/services/auth.service';
import { WishlistService } from '../../core/services/wishlist.service';
import { StockNotificationService } from '../../core/services/stock-notification.service';
import { WhatsAppService, WhatsAppSettings } from '../../core/services/whatsapp.service';
import { LocaleService } from '../../core/services/locale.service';
import { SeoService } from '../../core/services/seo.service';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { freeDeliveryLabel } from '../../core/utils/free-delivery-label';
import { formatIwnCurrency } from '../../core/utils/iwn-currency';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { Brand, ProductDetail, ProductListItem, ProductOption, ProductVariant } from '../../core/models/catalogue.models';
import { ProductReviewSummary } from '../../core/models/review.models';
import { ReviewService } from '../../core/services/review.service';
import { FlashSaleService } from '../../core/services/flash-sale.service';
import { FlashSaleProductPrice } from '../../core/models/flash-sale.models';
import { flashPriceFor, withFlashPrices } from '../../core/utils/product-card-pricing';
import { ProductReviewsComponent } from './product-reviews.component';
import { UiCardComponent, UiEmptyStateComponent, UiModalComponent, UiProductCardComponent, UiSectionHeaderComponent, UiSkeletonComponent, type UiBreadcrumb } from '../../shared/ui';
import { apiErrorMessage } from '../../core/utils/api-error';
import { plainText, productSchema } from '../../core/seo/structured-data';
import { shouldRefreshAfterHydration } from '../../core/seo/fresh-data';
import { RevealOnScrollDirective } from '../../shared/directives/reveal-on-scroll.directive';

/** Page-local copy that has no shared key in ui-text.ts. */
const COPY = {
  breadcrumb: { en: 'Breadcrumb', ar: 'مسار التنقل' },
  newBadge: { en: 'New', ar: 'جديد' },
} as const;

type InfoTabId = 'description' | 'specification' | 'suggestedUse' | 'healthNotes' | 'delivery';
interface InfoTab {
  id: InfoTabId;
  label: UiKey;
  icon: string;
}

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [RevealOnScrollDirective, 
    ProductBoughtTogetherComponent,
    RouterLink,
    DecimalPipe,
    FormsModule,
    ProductReviewsComponent,
    IwnCurrencyPipe,
    UiCardComponent,
    UiModalComponent,
    UiSkeletonComponent,
    UiEmptyStateComponent,
    UiProductCardComponent,
    UiSectionHeaderComponent,
  ],
  templateUrl: './product-detail.component.html',
  styleUrl: './product-detail.component.css',
})
export class ProductDetailComponent implements OnInit {
  readonly catalogue = inject(CatalogueService);
  readonly locale = inject(LocaleService);
  readonly auth = inject(AuthService);
  readonly wishlist = inject(WishlistService);
  private readonly stockNotify = inject(StockNotificationService);
  private readonly whatsapp = inject(WhatsAppService);
  private readonly cart = inject(CartService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly seo = inject(SeoService);
  private readonly reviews = inject(ReviewService);
  private readonly flashSales = inject(FlashSaleService);

  quantity = 1;
  readonly product = signal<ProductDetail | null>(null);
  readonly selectedOptionValues = signal<Record<number, number>>({});
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly adding = signal(false);
  readonly addMessage = signal<string | null>(null);
  readonly wishlistMessage = signal<string | null>(null);
  readonly wishlistBusy = signal(false);
  readonly stockNotifyEmail = signal('');
  readonly stockNotifyPhone = signal('');
  readonly stockNotifyMessage = signal<string | null>(null);
  readonly stockNotifyBusy = signal(false);
  readonly stockNotifyError = signal(false);
  readonly whatsappSettings = signal<WhatsAppSettings | null>(null);
  readonly selectedImage = signal<string | null>(null);
  /** View-only: which details tab is showing. */
  readonly infoTab = signal<InfoTabId>('description');
  readonly imageZoomOpen = signal(false);
  readonly reviewSummary = signal<ProductReviewSummary | null>(null);
  private readonly recentlyViewed = inject(RecentlyViewedService);
  /** Running flash prices; the cart charges these however the product is added. */
  private readonly flashPrices = signal<FlashSaleProductPrice[]>([]);
  readonly relatedProducts = signal<ProductListItem[]>([]);
  readonly relatedCards = computed(() => withFlashPrices(this.relatedProducts(), this.flashPrices()));
  /** Items most often ordered with this product (real orders). */
  readonly boughtTogether = signal<ProductListItem[]>([]);
  readonly boughtTogetherItems = computed(() => withFlashPrices(this.boughtTogether(), this.flashPrices()));
  readonly boughtTogetherMain = computed((): BoughtTogetherMain | null => {
    const p = this.product();
    if (!p) return null;
    const variant = this.selectedVariant();
    return {
      id: p.id,
      variantId: variant?.id ?? null,
      title: this.productTitle(p),
      imageUrl: this.catalogue.resolveImageUrl(this.activeImage()),
      price: this.displayPrice(),
      addable: this.displayInStock() && (!this.isVariable(p) || !!variant),
    };
  });
  readonly storeBranchCount = STORE_BRANCHES.length;
  /** Same-brand picks, excluding this product and anything already in the related rail. */
  readonly brandProducts = signal<ProductListItem[]>([]);
  readonly brandCards = computed(() => withFlashPrices(this.brandProducts(), this.flashPrices()));
  readonly relatedBusyId = signal<number | null>(null);
  readonly relatedMessage = signal<string | null>(null);

  readonly selectedVariant = computed(() => this.resolveSelectedVariant());
  private readonly normalPrice = computed(() => this.selectedVariant()?.price ?? this.product()?.price ?? 0);
  readonly flashPrice = computed(() => {
    const product = this.product();
    return product ? flashPriceFor(product.id, this.selectedVariant()?.id, this.normalPrice(), this.flashPrices()) : null;
  });
  readonly displayPrice = computed(() => this.flashPrice()?.flashSalePrice ?? this.normalPrice());
  readonly displayListPrice = computed(() => {
    const listPrice = this.selectedVariant()?.listPrice || this.product()?.listPrice || 0;
    return this.flashPrice() ? Math.max(listPrice, this.normalPrice()) : listPrice;
  });
  /** View-only sale helpers (same comparison the template always used). */
  readonly onSale = computed(() => this.displayListPrice() > this.displayPrice());
  readonly savingsPercent = computed(() => {
    const list = this.displayListPrice();
    return this.onSale() ? Math.round(((list - this.displayPrice()) / list) * 100) : 0;
  });
  readonly displayInStock = computed(() => {
    const product = this.product();
    if (!product) return false;
    if (product.productType === 'Variable') {
      const variant = this.selectedVariant();
      return !!variant && variant.stockQuantity > 0;
    }
    return product.inStock;
  });
  readonly displayStockQuantity = computed(() => {
    const product = this.product();
    if (!product) return 0;
    if (product.productType === 'Variable') {
      return this.selectedVariant()?.stockQuantity ?? 0;
    }
    return product.stockQuantity;
  });
  /** The most that can be added at once: what is in stock, or what the flash sale has left. */
  readonly maxQuantity = computed(() => {
    const stock = this.displayStockQuantity() || 99;
    const flashLeft = this.flashPrice()?.availableQuantity;
    return flashLeft ? Math.min(stock, flashLeft) : stock;
  });
  readonly displayImages = computed(() => {
    const product = this.product();
    if (!product) return [] as string[];
    const uniqueImages = this.uniqueImageUrls(product.imageUrls);
    const variantImage = this.selectedVariant()?.imageUrl;
    if (variantImage) {
      return [variantImage, ...uniqueImages.filter((url) => url !== variantImage)];
    }
    return uniqueImages;
  });
  readonly activeImage = computed(() => this.selectedImage() ?? this.displayImages()[0] ?? '');
  private readonly gallery = viewChild<ElementRef<HTMLElement>>('gallery');
  private readonly platformId = inject(PLATFORM_ID);
  private syncingGallery = false;

  /** A new image set (another product, or a variant photo) starts at the first slide. */
  private readonly resetGallery = effect(() => {
    const first = this.displayImages()[0];
    if (!first) return;
    untracked(() => queueMicrotask(() => this.scrollGalleryTo(first, 'auto')));
  });

  readonly freeDeliveryText = computed(() => freeDeliveryLabel(this.product(), this.locale));

  /**
   * Live free-delivery meter: from the real cart when it has items (the server
   * decides eligibility and the amount left), otherwise from this item's price
   * against its own minimum. Null when the item has no free-delivery minimum.
   */
  readonly freeDeliveryMeter = computed((): { text: string; progress: number; done: boolean } | null => {
    const p = this.product();
    const minimum = p?.freeDeliveryMinimumAmount ?? 0;
    if (!p?.allowFreeDelivery || minimum <= 0) return null;
    const pick = (key: 'freeDeliveryUnlocked' | 'freeDeliveryRemaining' | 'freeDeliveryThisItem' | 'freeDeliveryAddThis') =>
      this.locale.pick(UI[key].en, UI[key].ar);
    const cart = this.cart.cart();
    const live = cart && cart.items.length > 0 ? cart.freeDelivery : null;
    if (live?.available && live.threshold) {
      const done = live.qualifies;
      return {
        done,
        progress: done ? 1 : Math.max(0.04, Math.min(1, (live.threshold - live.amountRemaining) / live.threshold)),
        text: done ? pick('freeDeliveryUnlocked') : pick('freeDeliveryRemaining').replace('{amount}', formatIwnCurrency(live.amountRemaining, this.locale)),
      };
    }
    if (cart && cart.items.length > 0) return null;
    const price = this.displayPrice();
    const remaining = Math.max(0, minimum - price);
    return {
      done: remaining === 0,
      progress: Math.max(0.04, Math.min(1, price / minimum)),
      text: remaining === 0 ? pick('freeDeliveryThisItem') : pick('freeDeliveryAddThis').replace('{amount}', formatIwnCurrency(remaining, this.locale)),
    };
  });

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  copy(key: keyof typeof COPY): string {
    return this.locale.pick(COPY[key].en, COPY[key].ar);
  }

  /** Tabs with content for this product, in display order. */
  infoTabs(p: ProductDetail): InfoTab[] {
    const tabs: InfoTab[] = [{ id: 'description', label: 'productDescription', icon: 'article' }];
    if (this.productSpecification(p)) tabs.push({ id: 'specification', label: 'specification', icon: 'list_alt' });
    if (this.suggestedUse(p)) tabs.push({ id: 'suggestedUse', label: 'suggestedUse', icon: 'menu_book' });
    if (this.healthNotes(p)) tabs.push({ id: 'healthNotes', label: 'healthNotes', icon: 'health_and_safety' });
    tabs.push({ id: 'delivery', label: 'deliveryReturnsTitle', icon: 'local_shipping' });
    return tabs;
  }

  /** Falls back to the description when the chosen tab has no content for this product. */
  currentInfoTab(p: ProductDetail): InfoTabId {
    const id = this.infoTab();
    return this.infoTabs(p).some((tab) => tab.id === id) ? id : 'description';
  }

  productTitle(p: ProductDetail): string {
    return this.locale.pick(p.title, p.titleAr);
  }

  productBreadcrumbs(p: ProductDetail): UiBreadcrumb[] {
    const crumbs: UiBreadcrumb[] = [{ label: this.t('shop'), link: '/shop' }];
    if (p.category) {
      crumbs.push({
        label: this.locale.pick(p.category.name, p.category.nameAr),
        link: '/shop',
        queryParams: { categoryId: p.category.id },
      });
    }
    return crumbs;
  }

  optionName(option: ProductOption): string {
    return this.locale.pick(option.name, option.nameAr);
  }

  optionValueLabel(option: ProductOption, valueId: number): string {
    const value = option.values.find((v) => v.id === valueId);
    return value ? this.locale.pick(value.value, value.valueAr) : '';
  }

  brandName(brand: Brand): string {
    return this.locale.pick(brand.name, brand.nameAr);
  }

  productDescription(p: ProductDetail): string {
    return this.locale.pick(p.description, p.descriptionAr);
  }

  productSpecification(p: ProductDetail): string | undefined {
    const spec = this.locale.pick(p.specification ?? '', p.specificationAr ?? '');
    return spec || undefined;
  }

  suggestedUse(p: ProductDetail): string | undefined {
    const text = this.locale.pick(p.suggestedUse ?? '', p.suggestedUseAr ?? '');
    return text || undefined;
  }

  healthNotes(p: ProductDetail): string | undefined {
    const text = this.locale.pick(p.healthNotes ?? '', p.healthNotesAr ?? '');
    return text || undefined;
  }

  /** Five star slots for the rating row; filled up to the rounded average. */
  ratingStars(average: number): boolean[] {
    const rounded = Math.round(average);
    return Array.from({ length: 5 }, (_, i) => i < rounded);
  }

  productWhatsAppUrl(p: ProductDetail): string | null {
    const settings = this.whatsappSettings();
    if (!settings?.enabled || !settings.phoneNumber) return null;

    const intro = this.locale.pick(settings.defaultMessage, settings.defaultMessageAr);
    const title = this.productTitle(p);
    const message = `${intro}\n\n${title}\n${this.seo.localizedUrl(`/product/${p.slug}`)}`;
    return this.whatsapp.buildChatUrl(settings.phoneNumber, message);
  }

  isVariable(p: ProductDetail): boolean {
    return p.productType === 'Variable';
  }

  ngOnInit(): void {
    this.whatsapp.getSettings().subscribe((settings) => this.whatsappSettings.set(settings));

    this.route.paramMap.subscribe((params) => {
      const slug = params.get('slug');
      if (!slug) {
        this.error.set(this.t('productNotFound'));
        this.loading.set(false);
        return;
      }
      this.loading.set(true);
      this.error.set(null);
      const refreshLive = shouldRefreshAfterHydration(this.platformId, this.router);
      this.loadFlashPrices(refreshLive);
      this.catalogue.getProductBySlug(slug).subscribe({
        next: (p) => {
          if (refreshLive) this.refreshLiveFields(slug);
          this.product.set(p);
          this.recentlyViewed.record(p);
          this.initializeVariantSelection(p);
          this.selectedImage.set(this.uniqueImageUrls(p.imageUrls)[0] ?? null);
          this.reviewSummary.set(null);
          this.relatedProducts.set([]);
          this.brandProducts.set([]);
          this.relatedMessage.set(null);
          this.reviews.getProductSummary(p.id).subscribe({
            next: (summary) => {
              this.reviewSummary.set(summary);
              this.applyProductSchema(p);
            },
            error: () => this.reviewSummary.set(null),
          });
          this.boughtTogether.set([]);
          this.catalogue.listBoughtTogether(p.id, 3).subscribe({
            next: (items) => this.boughtTogether.set(items.filter((item) => item.id !== p.id)),
            error: () => this.boughtTogether.set([]),
          });
          if (p.category) {
            this.catalogue.listProducts({ categoryId: p.category.id, pageSize: 9 }).subscribe({
              next: (result) =>
                this.relatedProducts.set(result.items.filter((item) => item.id !== p.id).slice(0, 8)),
              error: () => this.relatedProducts.set([]),
            });
          }
          if (p.brand) {
            this.catalogue.listProducts({ brandId: p.brand.id, availability: 'instock', pageSize: 12 }).subscribe({
              next: (result) => {
                const taken = new Set(this.relatedProducts().map((item) => item.id));
                this.brandProducts.set(
                  result.items.filter((item) => item.id !== p.id && !taken.has(item.id)).slice(0, 8),
                );
              },
              error: () => this.brandProducts.set([]),
            });
          }
          this.applyProductSeo(p);
          this.loading.set(false);
        },
        error: () => {
          this.error.set(this.t('productNotFound'));
          this.seo.applyPage({ title: this.t('productNotFound'), noindex: true });
          this.loading.set(false);
        },
      });
    });
  }

  private loadFlashPrices(fresh: boolean): void {
    this.flashSales.listProductPrices(fresh).subscribe({
      next: (prices) => {
        this.flashPrices.set(prices);
        this.quantity = Math.min(this.quantity, this.maxQuantity());
        const product = this.product();
        if (product) this.applyProductSchema(product);
      },
      error: () => this.flashPrices.set([]),
    });
  }

  /** Swaps in live price/stock after hydrating a prerendered page, keeping the shopper's selections. */
  private refreshLiveFields(slug: string): void {
    this.catalogue.getProductBySlug(slug, true).subscribe({
      next: (live) => {
        const current = this.product();
        if (!current || current.id !== live.id) return;
        const variantsChanged =
          JSON.stringify(current.variants.map((v) => v.id)) !== JSON.stringify(live.variants.map((v) => v.id));
        this.product.set(live);
        if (variantsChanged) this.initializeVariantSelection(live);
      },
      error: () => undefined,
    });
  }

  private applyProductSeo(p: ProductDetail): void {
    const image = this.uniqueImageUrls(p.imageUrls)[0];
    const brand = p.brand?.name?.trim();
    const brandAr = p.brand?.nameAr?.trim() || brand;
    this.seo.applyPage({
      // Brand-qualified product titles match purchase-intent queries ("<brand> <product>").
      title: brand && !p.title.toLowerCase().includes(brand.toLowerCase()) ? `${p.title.trim()} – ${brand}` : p.title.trim(),
      titleAr:
        p.titleAr && brandAr && !p.titleAr.includes(brandAr) ? `${p.titleAr.trim()} – ${brandAr}` : p.titleAr?.trim(),
      description: plainText(p.description, 160) || this.fallbackDescription(p, 'en'),
      descriptionAr: plainText(p.descriptionAr, 160) || this.fallbackDescription(p, 'ar'),
      imageUrl: image,
      imageAlt: this.productTitle(p),
      path: `/product/${p.slug}`,
      type: 'product',
    });
    const crumbs: { label: string; path?: string }[] = [{ label: this.t('shop'), path: '/shop' }];
    if (p.category) {
      crumbs.push({
        label: this.locale.pick(p.category.name, p.category.nameAr),
        path: `/shop?categoryId=${p.category.id}`,
      });
    }
    crumbs.push({ label: this.productTitle(p) });
    this.seo.setBreadcrumbs(crumbs);
    this.applyProductSchema(p);
  }

  private applyProductSchema(p: ProductDetail): void {
    const summary = this.reviewSummary();
    const variable = p.productType === 'Variable' && p.variants.length > 0;
    const charged = (variantId: number | null, price: number) =>
      flashPriceFor(p.id, variantId, price, this.flashPrices())?.flashSalePrice ?? price;
    this.seo.setStructuredData(
      'product',
      productSchema({
        siteUrl: this.seo.siteUrl,
        url: this.seo.localizedUrl(`/product/${p.slug}`),
        name: this.productTitle(p),
        description: plainText(this.productDescription(p), 5000),
        images: this.uniqueImageUrls(p.imageUrls)
          .map((url) => this.seo.absoluteImageUrl(url))
          .filter((url): url is string => !!url),
        brand: p.brand ? this.locale.pick(p.brand.name, p.brand.nameAr) : undefined,
        category: p.category ? this.locale.pick(p.category.name, p.category.nameAr) : undefined,
        price: charged(null, p.price),
        inStock: p.inStock,
        variants: variable
          ? p.variants.map((v) => ({ sku: v.sku, price: charged(v.id, v.price), inStock: v.stockQuantity > 0 }))
          : undefined,
        rating: summary ? { average: summary.averageRating, count: summary.reviewCount } : null,
      })
    );
  }

  /** Used only when the product has no description text. */
  private fallbackDescription(p: ProductDetail, lang: 'en' | 'ar'): string {
    const name = lang === 'ar' ? p.titleAr || p.title : p.title;
    return lang === 'ar'
      ? `اشترِ ${name} أونلاين من ايديال ويت للتغذية مع توصيل داخل الإمارات.`
      : `Buy ${name} online from Ideal Weight Nutrition with delivery across the UAE.`;
  }

  selectOptionValue(optionId: number, valueId: number): void {
    this.selectedOptionValues.update((current) => ({ ...current, [optionId]: valueId }));
    this.quantity = 1;
    this.selectedImage.set(null);
  }

  changeQuantity(delta: number): void {
    this.quantity = Math.max(1, Math.min(this.maxQuantity(), this.quantity + delta));
  }

  chooseImage(url: string): void {
    this.selectedImage.set(url);
    this.scrollGalleryTo(url);
  }

  /** Keeps the thumbnail highlight in step with a swipe. */
  onGalleryScroll(event: Event): void {
    if (this.syncingGallery) return;
    const scroller = event.target as HTMLElement;
    const slides = scroller.querySelectorAll<HTMLElement>('[data-gallery-index]');
    if (!slides.length) return;
    const center = scroller.getBoundingClientRect().left + scroller.clientWidth / 2;
    let best = 0;
    let bestDistance = Number.POSITIVE_INFINITY;
    slides.forEach((slide, index) => {
      const box = slide.getBoundingClientRect();
      const distance = Math.abs(box.left + box.width / 2 - center);
      if (distance < bestDistance) {
        bestDistance = distance;
        best = index;
      }
    });
    const url = this.displayImages()[best];
    if (url && url !== this.selectedImage()) this.selectedImage.set(url);
  }

  private scrollGalleryTo(url: string, behavior: ScrollBehavior = 'smooth'): void {
    if (!isPlatformBrowser(this.platformId)) return;
    const scroller = this.gallery()?.nativeElement;
    if (!scroller) return;
    const index = this.displayImages().indexOf(url);
    const slide = scroller.querySelectorAll<HTMLElement>('[data-gallery-index]')[index];
    if (!slide) return;
    this.syncingGallery = true;
    slide.scrollIntoView({ behavior, block: 'nearest', inline: 'center' });
    window.setTimeout(() => {
      this.syncingGallery = false;
    }, behavior === 'smooth' ? 450 : 0);
  }

  isOptionValueAvailable(optionId: number, valueId: number): boolean {
    const product = this.product();
    if (!product || product.productType !== 'Variable') return true;

    const tentative = { ...this.selectedOptionValues(), [optionId]: valueId };
    const selectedIds = Object.values(tentative);
    return product.variants.some(
      (variant) =>
        variant.stockQuantity > 0 &&
        selectedIds.every((id) => variant.optionValueIds.includes(id)) &&
        variant.optionValueIds.length >= selectedIds.length
    );
  }

  isInWishlist(productId: number): boolean {
    return this.wishlist.isInWishlist(productId);
  }

  toggleWishlist(product: ProductDetail): void {
    if (!this.auth.isAuthenticated()) {
      this.wishlistMessage.set(this.t('loginForWishlist'));
      return;
    }
    this.wishlistBusy.set(true);
    this.wishlistMessage.set(null);
    this.wishlist.toggle(product.id).subscribe({
      next: () => {
        this.wishlistBusy.set(false);
      },
      error: () => {
        this.wishlistMessage.set(this.t('wishlistFailed'));
        this.wishlistBusy.set(false);
      },
    });
  }

  subscribeStockNotify(product: ProductDetail): void {
    const email = this.stockNotifyEmail().trim();
    const phone = this.stockNotifyPhone().trim();
    if (!email && !phone) {
      this.stockNotifyMessage.set(this.t('stockNotifyContactRequired'));
      this.stockNotifyError.set(true);
      return;
    }
    this.stockNotifyBusy.set(true);
    this.stockNotifyMessage.set(null);
    this.stockNotifyError.set(false);
    const variantId = this.selectedVariant()?.id;
    this.stockNotify
      .subscribe(product.id, {
        email: email || undefined,
        phoneNumber: phone || undefined,
        productVariantId: variantId,
      })
      .subscribe({
        next: (res) => {
          this.stockNotifyMessage.set(res.message || this.t('stockNotifySubscribed'));
          this.stockNotifyBusy.set(false);
        },
        error: (err) => {
          this.stockNotifyMessage.set(apiErrorMessage(err, this.t('stockNotifyFailed')));
          this.stockNotifyError.set(true);
          this.stockNotifyBusy.set(false);
        },
      });
  }

  addToCart(product: ProductDetail): void {
    const variant = this.selectedVariant();
    if (this.isVariable(product) && !variant) {
      this.addMessage.set(this.t('selectVariant'));
      return;
    }

    this.adding.set(true);
    this.addMessage.set(null);
    this.cart
      .addItem({
        productId: product.id,
        quantity: this.quantity,
        productVariantId: variant?.id,
      })
      .subscribe({
        next: () => this.adding.set(false),
        error: (err) => {
          this.addMessage.set(apiErrorMessage(err, this.t('addToCartFailed')));
          this.adding.set(false);
        },
      });
  }

  buyNow(product: ProductDetail): void {
    const variant = this.selectedVariant();
    if (this.isVariable(product) && !variant) {
      this.addMessage.set(this.t('selectVariant'));
      return;
    }
    if (!this.displayInStock()) return;

    this.adding.set(true);
    this.addMessage.set(null);
    this.cart
      .addItem({
        productId: product.id,
        quantity: this.quantity,
        productVariantId: variant?.id,
      }, { silent: true })
      .subscribe({
        next: () => {
          this.adding.set(false);
          this.router.navigate(['/checkout']);
        },
        error: (err) => {
          this.addMessage.set(apiErrorMessage(err, this.t('addToCartFailed')));
          this.adding.set(false);
        },
      });
  }

  relatedQuickAdd(product: ProductListItem): void {
    if (!product.inStock || this.relatedBusyId() !== null) return;
    this.relatedBusyId.set(product.id);
    this.relatedMessage.set(null);
    this.cart
      .addItem({
        productId: product.id,
        quantity: 1,
        productVariantId: product.displayVariantId ?? undefined,
      })
      .subscribe({
        next: () => this.relatedBusyId.set(null),
        error: (err) => {
          this.relatedMessage.set(apiErrorMessage(err, this.t('addToCartFailed')));
          this.relatedBusyId.set(null);
        },
      });
  }

  relatedToggleWishlist(product: ProductListItem): void {
    if (!this.auth.isAuthenticated()) {
      this.relatedMessage.set(this.t('loginForWishlist'));
      return;
    }
    if (this.relatedBusyId() !== null) return;
    this.relatedBusyId.set(product.id);
    this.relatedMessage.set(null);
    this.wishlist.toggle(product.id).subscribe({
      next: () => {
        this.relatedBusyId.set(null);
      },
      error: () => {
        this.relatedMessage.set(this.t('wishlistFailed'));
        this.relatedBusyId.set(null);
      },
    });
  }

  openImageZoom(): void {
    this.imageZoomOpen.set(true);
  }

  closeImageZoom(): void {
    this.imageZoomOpen.set(false);
  }

  private initializeVariantSelection(product: ProductDetail): void {
    if (product.productType !== 'Variable' || product.variants.length === 0) {
      this.selectedOptionValues.set({});
      return;
    }

    const first =
      product.variants.find((variant) => variant.stockQuantity > 0) ?? product.variants[0];
    const selection: Record<number, number> = {};
    for (const option of product.options) {
      const value = option.values.find((entry) => first.optionValueIds.includes(entry.id));
      if (value) selection[option.id] = value.id;
    }
    this.selectedOptionValues.set(selection);
  }

  private resolveSelectedVariant(): ProductVariant | null {
    const product = this.product();
    if (!product || product.productType !== 'Variable') return null;

    const selectedIds = Object.values(this.selectedOptionValues());
    if (selectedIds.length !== product.options.length) return null;

    return (
      product.variants.find(
        (variant) =>
          variant.optionValueIds.length === selectedIds.length &&
          selectedIds.every((id) => variant.optionValueIds.includes(id))
      ) ?? null
    );
  }

  private uniqueImageUrls(urls: string[]): string[] {
    const seen = new Set<string>();
    return urls.filter((url) => {
      if (!url) return false;
      const key = url.trim().replace(/\\/g, '/').replace(/\/{2,}/g, '/').toLowerCase();
      if (!key || seen.has(key)) return false;
      seen.add(key);
      return true;
    });
  }
}
