import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, PLATFORM_ID, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { EMPTY, Observable, catchError, concat, tap } from 'rxjs';
import { IwnDatePipe } from '../../core/pipes/iwn-date.pipe';
import { CartService } from '../../core/services/cart.service';
import { CatalogueService } from '../../core/services/catalogue.service';
import { ComboOfferService } from '../../core/services/combo-offer.service';
import { LocaleService } from '../../core/services/locale.service';
import { isNotFound } from '../../core/utils/load-failure';
import { recordPage } from '../../core/utils/record-page';
import { SeoService } from '../../core/services/seo.service';
import { plainText, productSchema } from '../../core/seo/structured-data';
import { shouldRefreshAfterHydration } from '../../core/seo/fresh-data';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { freeDeliveryLabel } from '../../core/utils/free-delivery-label';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { ComboOfferDetail, ComboOfferLineItem } from '../../core/models/combo-offer.models';
import { FlashSaleCountdownComponent } from './flash-sale-countdown.component';

import { UiBadgeComponent, UiCardComponent, UiEmptyStateComponent, UiLoadErrorComponent, UiPageHeaderComponent, UiSkeletonComponent } from '../../shared/ui';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [RouterLink, IwnDatePipe, DecimalPipe, IwnCurrencyPipe, FlashSaleCountdownComponent, UiSkeletonComponent, UiBadgeComponent, UiEmptyStateComponent, UiLoadErrorComponent, UiPageHeaderComponent, UiCardComponent],
  templateUrl: './combo-offer-detail.component.html',
  styleUrl: './combo-offer-detail.component.css',
})
export class ComboOfferDetailComponent implements OnInit {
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
  /** Not "not found": it could not be loaded this time. */
  readonly failed = signal(false);
  protected readonly record = recordPage('id');
  readonly adding = signal(false);

  readonly freeDeliveryText = computed(() => freeDeliveryLabel(this.combo(), this.locale));

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  comboName(combo: ComboOfferDetail): string {
    return this.locale.pick(combo.name, combo.nameAr ?? '');
  }

  itemTitle(item: ComboOfferLineItem): string {
    return this.locale.pick(item.title, item.titleAr);
  }

  readonly activeImage = signal<string | null>(null);

  ngOnInit(): void {
    this.record.follow((key) => this.load(Number(key)));
  }

  private load(id: number): Observable<unknown> {
    this.error.set(null);
    this.failed.set(false);
    if (!id) {
      this.error.set(this.t('comboNotFound'));
      this.seo.applyPage({ title: this.t('comboNotFound'), missing: true });
      this.loading.set(false);
      return EMPTY;
    }
    this.loading.set(true);
    const refreshLive = shouldRefreshAfterHydration(this.platformId, this.router);
    const show = this.combosApi.getActive(id).pipe(
      tap((combo) => {
        this.combo.set(combo);
        this.applySeo(combo);
        this.loading.set(false);
      }),
      catchError((error: unknown) => this.showFailure(error)),
    );
    if (!refreshLive) return show;
    const live = this.combosApi.getActive(id, true).pipe(
      tap((combo) => this.combo.set(combo)),
      catchError(() => EMPTY),
    );
    return concat(show, live);
  }

  /** Only a record that does not exist may tell search engines so. */
  private showFailure(error: unknown): Observable<never> {
    if (isNotFound(error)) {
      this.error.set(this.t('comboNotFound'));
      this.seo.applyPage({ title: this.t('comboNotFound'), missing: true });
    } else {
      this.failed.set(true);
    }
    this.loading.set(false);
    return EMPTY;
  }

  private applySeo(combo: ComboOfferDetail): void {
    const path = `/combos/${combo.id}`;
    const itemNames = combo.items.map((item) => item.title).join(', ');
    const itemNamesAr = combo.items.map((item) => item.titleAr || item.title).join(', ');
    const savings = Math.round(combo.savingsPercent);
    const description =
      plainText(combo.description, 160) ||
      plainText(`Save ${savings}% on this bundle: ${itemNames}.`, 160);
    const descriptionAr =
      plainText(combo.descriptionAr, 160) ||
      plainText(`وفّر ${savings}% مع هذه الباقة: ${itemNamesAr}.`, 160);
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
          this.cart.announceAddFailed(err);
          this.adding.set(false);
        },
      });
  }
}
