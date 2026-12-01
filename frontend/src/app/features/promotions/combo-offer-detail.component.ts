import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, PLATFORM_ID, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { CartService } from '../../core/services/cart.service';
import { CatalogueService } from '../../core/services/catalogue.service';
import { ComboOfferService } from '../../core/services/combo-offer.service';
import { LocaleService } from '../../core/services/locale.service';
import { SeoService } from '../../core/services/seo.service';
import { plainText, productSchema } from '../../core/seo/structured-data';
import { shouldRefreshAfterHydration } from '../../core/seo/fresh-data';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { freeDeliveryLabel } from '../../core/utils/free-delivery-label';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { ComboOfferDetail, ComboOfferLineItem } from '../../core/models/combo-offer.models';
import { FlashSaleCountdownComponent } from './flash-sale-countdown.component';

import { UiBadgeComponent, UiCardComponent, UiEmptyStateComponent, UiPageHeaderComponent, UiSkeletonComponent } from '../../shared/ui';
import { apiErrorMessage } from '../../core/utils/api-error';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [RouterLink, DatePipe, DecimalPipe, IwnCurrencyPipe, FlashSaleCountdownComponent, UiSkeletonComponent, UiBadgeComponent, UiEmptyStateComponent, UiPageHeaderComponent, UiCardComponent],
  templateUrl: './combo-offer-detail.component.html',
  styleUrl: './combo-offer-detail.component.css',
})
export class ComboOfferDetailComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly combosApi = inject(ComboOfferService);
  private readonly cart = inject(CartService);
  readonly catalogue = inject(CatalogueService);
  readonly locale = inject(LocaleService);
  private readonly platformId = inject(PLATFORM_ID);
  private readonly router = inject(Router);
  private readonly seo = inject(SeoService);

  readonly combo = signal<ComboOfferDetail | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly adding = signal(false);
  readonly cartMessage = signal<string | null>(null);

  readonly freeDeliveryText = computed(() => freeDeliveryLabel(this.combo(), this.locale));

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  comboName(combo: ComboOfferDetail): string {
    return this.locale.pick(combo.name, combo.nameAr ?? '');
  }

  itemTitle(item: ComboOfferLineItem): string {
    return item.title;
  }

  readonly activeImage = signal<string | null>(null);

  ngOnInit(): void {
    const id = Number(this.route.snapshot.paramMap.get('id'));
    if (!id) {
      this.error.set(this.t('comboNotFound'));
      this.loading.set(false);
      return;
    }
    const refreshLive = shouldRefreshAfterHydration(this.platformId, this.router);
    this.combosApi.getActive(id).subscribe({
      next: (combo) => {
        this.combo.set(combo);
        this.applySeo(combo);
        this.loading.set(false);
        if (refreshLive) {
          this.combosApi.getActive(id, true).subscribe({
            next: (live) => this.combo.set(live),
            error: () => undefined,
          });
        }
      },
      error: () => {
        this.error.set(this.t('comboNotFound'));
        this.seo.applyPage({ title: this.t('comboNotFound'), noindex: true });
        this.loading.set(false);
      },
    });
  }

  private applySeo(combo: ComboOfferDetail): void {
    const path = `/combos/${combo.id}`;
    const itemNames = combo.items.map((item) => item.title).join(', ');
    const savings = Math.round(combo.savingsPercent);
    const description =
      plainText(combo.description, 160) ||
      plainText(`Save ${savings}% on this bundle: ${itemNames}.`, 160);
    const descriptionAr = plainText(`وفّر ${savings}% مع هذه الباقة: ${itemNames}.`, 160);
    this.seo.applyPage({
      title: combo.name,
      titleAr: combo.nameAr,
      description,
      descriptionAr,
      imageUrl: combo.images?.[0]?.imageUrl || combo.imageUrl,
      imageAlt: this.comboName(combo),
      path,
      type: 'product',
    });
    this.seo.setBreadcrumbs([
      { label: this.t('comboOffers'), path: '/combos' },
      { label: this.comboName(combo) },
    ]);
    // A combo is sold as one purchasable bundle at a single price, so Product + Offer is accurate.
    this.seo.setStructuredData(
      'product',
      productSchema({
        siteUrl: this.seo.siteUrl,
        url: this.seo.localizedUrl(path),
        name: this.comboName(combo),
        description: this.locale.pick(description, descriptionAr),
        images: [combo.imageUrl, ...(combo.images ?? []).map((img) => img.imageUrl)]
          .map((url) => this.seo.absoluteImageUrl(url))
          .filter((url, i, all): url is string => !!url && all.indexOf(url) === i),
        price: combo.comboPrice,
        inStock: combo.inStock,
      })
    );
  }

  addToCart(): void {
    const c = this.combo();
    if (!c || c.items.length === 0) return;

    const first = c.items[0];
    this.adding.set(true);
    this.cartMessage.set(null);
    this.cart
      .addItem({
        productId: first.productId,
        quantity: 1,
        productVariantId: first.productVariantId,
        comboOfferId: c.id,
      }, { successMessage: this.t('comboAddedToCart') })
      .subscribe({
        next: () => this.adding.set(false),
        error: (err) => {
          this.cartMessage.set(apiErrorMessage(err, this.t('addToCartFailed')));
          this.adding.set(false);
        },
      });
  }
}
