import { ChangeDetectionStrategy, Component, inject, OnInit, PLATFORM_ID, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { EMPTY, Observable, catchError, concat, tap } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { CartService } from '../../core/services/cart.service';
import { CatalogueService } from '../../core/services/catalogue.service';
import { FlashSaleService } from '../../core/services/flash-sale.service';
import { LocaleService } from '../../core/services/locale.service';
import { isNotFound } from '../../core/utils/load-failure';
import { recordPage } from '../../core/utils/record-page';
import { SeoService } from '../../core/services/seo.service';
import { WishlistService } from '../../core/services/wishlist.service';
import { itemListSchema, plainText } from '../../core/seo/structured-data';
import { shouldRefreshAfterHydration } from '../../core/seo/fresh-data';
import { FlashSaleCountdownComponent } from './flash-sale-countdown.component';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { FlashSaleDetail, FlashSaleItem } from '../../core/models/flash-sale.models';
import {
  isVariableProduct,
  productQuickAddButtonLabel,
  quickAddProduct,
  shouldNavigateToProductForQuickAdd,
} from '../../core/utils/product-quick-add';

import { UiEmptyStateComponent, UiLoadErrorComponent, UiPageHeaderComponent, UiProductCardComponent, UiSkeletonComponent } from '../../shared/ui';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    RouterLink,
    FlashSaleCountdownComponent,
    UiPageHeaderComponent,
    UiProductCardComponent,
    UiSkeletonComponent,
    UiEmptyStateComponent, UiLoadErrorComponent,
  ],
  templateUrl: './flash-sale-detail.component.html',
  styleUrl: './flash-sale-detail.component.css',
})
export class FlashSaleDetailComponent implements OnInit {
  private readonly router = inject(Router);
  private readonly flashSales = inject(FlashSaleService);
  private readonly cart = inject(CartService);
  readonly catalogue = inject(CatalogueService);
  readonly locale = inject(LocaleService);
  private readonly platformId = inject(PLATFORM_ID);
  private readonly seo = inject(SeoService);
  private readonly auth = inject(AuthService);
  protected readonly wishlist = inject(WishlistService);

  readonly sale = signal<FlashSaleDetail | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  /** Not "not found": it could not be loaded this time. */
  readonly failed = signal(false);
  protected readonly record = recordPage('id');
  readonly adding = signal(false);
  readonly wishlistBusyId = signal<number | null>(null);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  saleName(sale: FlashSaleDetail): string {
    return this.locale.pick(sale.name, sale.nameAr ?? '');
  }

  itemTitle(item: FlashSaleItem): string {
    return this.locale.pick(item.title, item.titleAr);
  }

  ngOnInit(): void {
    if (this.auth.isAuthenticated()) {
      this.wishlist.loadProductIds().subscribe({ error: () => undefined });
    }
    this.record.follow((key) => this.load(Number(key)));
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

  private load(id: number): Observable<unknown> {
    this.error.set(null);
    this.failed.set(false);
    if (!id) {
      this.error.set(this.t('flashSaleNotFound'));
      this.seo.applyPage({ title: this.t('flashSaleNotFound'), missing: true });
      this.loading.set(false);
      return EMPTY;
    }
    this.loading.set(true);
    const refreshLive = shouldRefreshAfterHydration(this.platformId, this.router);
    const show = this.flashSales.getActive(id).pipe(
      tap((sale) => {
        this.sale.set(sale);
        this.applySeo(sale);
        this.loading.set(false);
      }),
      catchError((error: unknown) => this.showFailure(error)),
    );
    if (!refreshLive) return show;
    const live = this.flashSales.getActive(id, true).pipe(
      tap((sale) => this.sale.set(sale)),
      catchError(() => EMPTY),
    );
    return concat(show, live);
  }

  /** Only a record that does not exist may tell search engines so. */
  private showFailure(error: unknown): Observable<never> {
    if (isNotFound(error)) {
      this.error.set(this.t('flashSaleNotFound'));
      this.seo.applyPage({ title: this.t('flashSaleNotFound'), missing: true });
    } else {
      this.failed.set(true);
    }
    this.loading.set(false);
    return EMPTY;
  }

  private applySeo(sale: FlashSaleDetail): void {
    const path = `/flash-sales/${sale.id}`;
    const maxDiscount = Math.round(Math.max(0, ...sale.items.map((item) => item.discountPercent)));
    const names = sale.items.slice(0, 4).map((item) => item.title).join(', ');
    const namesAr = sale.items.slice(0, 4).map((item) => item.titleAr || item.title).join(', ');
    const upToEn = maxDiscount ? ` – up to ${maxDiscount}% off` : '';
    const upToAr = maxDiscount ? ` – خصم حتى ${maxDiscount}%` : '';
    this.seo.applyPage({
      title: sale.name,
      titleAr: sale.nameAr,
      description: plainText(sale.description, 160) || plainText(`Limited-time flash sale${upToEn}: ${names}.`, 160),
      descriptionAr: plainText(sale.descriptionAr, 160) || plainText(`عرض خاطف لفترة محدودة${upToAr}: ${namesAr}.`, 160),
      imageUrl: sale.imageUrl,
      imageAlt: this.saleName(sale),
      path,
    });
    this.seo.setBreadcrumbs([
      { label: this.t('flashSales'), path: '/flash-sales' },
      { label: this.saleName(sale) },
    ]);
    this.seo.setStructuredData(
      'flash-sale-items',
      itemListSchema(
        this.saleName(sale),
        sale.items.map((item) => ({
          name: this.itemTitle(item),
          url: this.seo.localizedUrl(`/product/${item.slug}`),
          image: this.seo.absoluteImageUrl(item.imageUrl),
        }))
      )
    );
  }

  addLabel(item: FlashSaleItem): string {
    if (this.adding()) {
      return this.t('adding');
    }

    const inStock = item.availableQuantity > 0;
    if (inStock && isVariableProduct(item.productType) && !item.productVariantId) {
      return this.t('chooseVariant');
    }

    return productQuickAddButtonLabel(
      { inStock, productType: item.productType },
      { addToCart: this.t('addToCart'), chooseVariant: this.t('chooseVariant') },
    );
  }

  addToCart(item: FlashSaleItem): void {
    const product = {
      id: item.productId,
      slug: item.slug,
      inStock: item.availableQuantity > 0,
      productType: item.productType,
      displayVariantId: item.productVariantId,
    };

    if (shouldNavigateToProductForQuickAdd(product, { pinnedVariantId: item.productVariantId })) {
      void this.router.navigate(['/product', item.slug]);
      return;
    }

    this.adding.set(true);

    quickAddProduct(this.router, this.cart, product, {
      pinnedVariantId: item.productVariantId,
      flashSaleItemId: item.id,
      successMessage: this.t('addedFlashPrice'),
      onAdded: () => this.adding.set(false),
      onFailed: () => this.adding.set(false),
    });
  }
}
