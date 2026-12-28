import { isPlatformBrowser, NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  PLATFORM_ID,
  TemplateRef,
  computed,
  effect,
  inject,
  input,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { ProductListItem } from '../../../core/models/catalogue.models';
import { FlashSaleItem, FlashSaleSummary } from '../../../core/models/flash-sale.models';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { CatalogueService } from '../../../core/services/catalogue.service';
import { FlashSaleService } from '../../../core/services/flash-sale.service';
import { LocaleService } from '../../../core/services/locale.service';
import { UiProductRailComponent, UiSkeletonComponent } from '../../../shared/ui';
import { FlashSaleCountdownComponent } from '../../promotions/flash-sale-countdown.component';

/**
 * Deals block near the top of the home page. With a live flash sale it shows
 * the sale's real items (flash price, % off, and a stock bar from the sale's
 * available quantity) under a big countdown. Without one it falls back to
 * discounted products in the shared card template; with neither it hides.
 */
@Component({
  selector: 'app-home-flash-deals',
  standalone: true,
  imports: [RouterLink, NgTemplateOutlet, IwnCurrencyPipe, FlashSaleCountdownComponent, UiProductRailComponent, UiSkeletonComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (showSale() || fallback().length > 0) {
      <section class="fd" [attr.aria-label]="title()">
        <header class="fd__head">
          <div class="fd__title-wrap">
            <span class="fd__bolt" aria-hidden="true"><span class="material-icons">{{ showSale() ? 'bolt' : 'local_fire_department' }}</span></span>
            <div class="min-w-0">
              <h2 class="fd__title display-title">{{ title() }}</h2>
              @if (!showSale()) {
                <p class="fd__sub">{{ t('homeHotDealsLead') }}</p>
              }
            </div>
          </div>
          @if (showSale() && sale(); as s) {
            <div class="fd__timer">
              <span class="fd__ends">{{ t('saleEndsIn') }}</span>
              <app-flash-sale-countdown [endDate]="s.endDate" tone="boxes" [live]="true" />
            </div>
          }
          <a class="fd__all" [routerLink]="showSale() ? ['/flash-sales', sale()!.id] : '/offers'">
            {{ t('viewAll') }}<span class="material-icons rtl:-scale-x-100" aria-hidden="true">chevron_right</span>
          </a>
        </header>

        @if (showSale()) {
          @if (loading()) {
            <div class="fd__skel" aria-hidden="true">
              @for (i of [1, 2, 3, 4]; track i) {
                <ui-skeleton height="7.25rem" />
              }
            </div>
          } @else {
            <ui-product-rail [label]="title()" [prevLabel]="t('previousSlide')" [nextLabel]="t('nextSlide')">
              @for (item of items(); track item.id) {
                <a class="fc" role="listitem" [routerLink]="['/product', item.slug]">
                  <span class="fc__media">
                    <img [src]="catalogue.resolveImageUrl(item.imageUrl, 240)" [alt]="itemTitle(item)" width="240" height="240" loading="lazy" />
                    @if (item.discountPercent > 0) {
                      <span class="fc__off">-{{ round(item.discountPercent) }}%</span>
                    }
                  </span>
                  <span class="fc__body">
                    <span class="fc__name">{{ itemTitle(item) }}</span>
                    <span class="fc__prices">
                      <span class="fc__price">{{ item.flashSalePrice | iwnCurrency }}</span>
                      @if (item.normalPrice > item.flashSalePrice) {
                        <s class="fc__was">{{ item.normalPrice | iwnCurrency }}</s>
                      }
                    </span>
                    @if (item.availableQuantity > 0 && item.availableQuantity <= lowStock) {
                      <span class="fc__stock">
                        <span class="fc__bar" aria-hidden="true"><span [style.width.%]="stockPercent(item)"></span></span>
                        {{ t('homeOnlyLeft').replace('{n}', '' + item.availableQuantity) }}
                      </span>
                    } @else if (item.availableQuantity <= 0) {
                      <span class="fc__stock fc__stock--out">{{ t('outOfStock') }}</span>
                    }
                  </span>
                </a>
              }
            </ui-product-rail>
          }
        } @else {
          <ui-product-rail [label]="title()" [prevLabel]="t('previousSlide')" [nextLabel]="t('nextSlide')">
            @for (p of fallback(); track p.id) {
              <ng-container [ngTemplateOutlet]="cardTemplate()" [ngTemplateOutletContext]="{ $implicit: p }" />
            }
          </ui-product-rail>
        }
      </section>
    }
  `,
  styles: `
    :host { display: block; min-width: 0; }
    .fd { padding: 0.625rem; border-radius: 0.75rem; background: rgb(var(--rgb-deal)); color: rgb(var(--rgb-deal-fg)); }
    .fd__head { display: flex; flex-wrap: wrap; align-items: center; gap: 0.25rem 0.6rem; margin-bottom: 0.5rem; padding-inline: 0.25rem; }
    .fd__title-wrap { display: flex; flex: 1 1 auto; align-items: center; gap: 0.35rem; min-width: 0; }
    .fd__bolt { flex: none; line-height: 0; }
    .fd__bolt .material-icons { font-size: 1.5rem; }
    .fd__title { margin: 0; color: inherit; font-size: 1.1rem; font-weight: 800; line-height: 1.3; }
    .fd__sub { margin: 0; font-size: 0.8rem; line-height: 1.4; }
    .fd__timer { display: flex; align-items: center; gap: 0.45rem; }
    .fd__ends { font-size: 0.8rem; font-weight: 600; }
    .fd__all { display: inline-flex; align-items: center; min-height: 2.75rem; color: inherit; font-size: 0.875rem; font-weight: 700; text-decoration: none; white-space: nowrap; }
    .fd__all:hover { text-decoration: underline; }
    .fd__all:focus-visible { outline: 2px solid rgb(var(--rgb-deal-fg)); outline-offset: 2px; border-radius: 0.4rem; }
    .fd__all .material-icons { font-size: 18px; }
    .fd ui-product-rail { --rail-rows: 2; min-width: 0; }
    .fd__skel { display: grid; gap: 0.5rem; }
    @media (min-width: 640px) { .fd__skel { grid-template-columns: repeat(3, minmax(0, 1fr)); } }

    /* Desktop: the heading stands beside the cards. */
    @media (min-width: 1280px) {
      .fd { display: grid; grid-template-columns: 17rem minmax(0, 1fr); align-items: center; gap: 1rem; padding: 0.75rem 0.75rem 0.75rem 1.25rem; }
      :host-context([dir='rtl']) .fd { padding: 0.75rem 1.25rem 0.75rem 0.75rem; }
      .fd__head { flex-direction: column; align-items: flex-start; gap: 0.75rem; margin: 0; padding: 0; }
      .fd__title-wrap { flex: none; align-items: flex-start; }
      .fd__bolt .material-icons { font-size: 2rem; }
      .fd__title { font-size: 1.6rem; }
      .fd__sub { font-size: 0.95rem; }
      .fd__timer { flex-direction: column; align-items: flex-start; }
      .fd__all { justify-content: center; width: 100%; border-radius: 0.6875rem; background: rgb(var(--rgb-brand-solid)); color: #fff; }
      .fd__all:hover { background: rgb(var(--rgb-brand-solid-hover)); text-decoration: none; }
      .fd ui-product-rail { --rail-columns: 3; }
      .fd__skel { grid-column: 2; }
    }

    /* ---- Flash item card: same shape as the shared product card ---- */
    .fc {
      display: flex; gap: 0.625rem; height: 100%; min-height: 7.25rem; padding: 0.5rem; border-radius: 0.75rem;
      background: rgb(var(--rgb-surface-raised)); color: rgb(var(--rgb-ink-900)); text-decoration: none;
    }
    .fc:hover .fc__name { color: rgb(var(--rgb-brand-600)); }
    .fc:focus-visible { outline: 2px solid rgb(var(--rgb-deal-fg)); outline-offset: -3px; }
    .fc__media { position: relative; display: block; flex: none; overflow: hidden; width: 5.75rem; border-radius: 0.5625rem; background: rgb(var(--rgb-photo)); }
    .fc__media img { width: 100%; height: 100%; object-fit: contain; padding: 0.375rem; mix-blend-mode: multiply; }
    .fc__off {
      position: absolute; top: 0; inset-inline-start: 0; padding: 0.1rem 0.4rem; border-end-end-radius: 0.5rem;
      background: rgb(var(--rgb-deal-red-solid)); color: #fff; font-size: 0.78rem; font-weight: 800; direction: ltr;
    }
    .fc__body { display: flex; flex: 1; flex-direction: column; gap: 0.2rem; min-width: 0; }
    .fc__name { display: -webkit-box; overflow: hidden; font-size: 0.875rem; font-weight: 600; line-height: 1.35; -webkit-box-orient: vertical; -webkit-line-clamp: 2; }
    .fc__prices { display: flex; flex-direction: column-reverse; order: 1; margin-top: auto; line-height: 1.3; }
    .fc__price { font-size: 1.05rem; font-weight: 800; color: rgb(var(--rgb-deal-red)); }
    .fc__was { font-size: 0.75rem; color: rgb(var(--rgb-ink-500)); }
    .fc__stock { display: flex; flex-direction: column; gap: 0.2rem; font-size: 0.78rem; font-weight: 700; color: rgb(var(--rgb-deal-red)); }
    .fc__stock--out { color: rgb(var(--rgb-ink-700)); }
    .fc__bar { display: block; overflow: hidden; height: 0.3rem; border-radius: 999px; background: rgb(var(--rgb-ink-200)); }
    .fc__bar > span { display: block; height: 100%; border-radius: inherit; background: rgb(var(--rgb-deal-red-solid)); }
  `,
})
export class HomeFlashDealsComponent {
  readonly catalogue = inject(CatalogueService);
  private readonly locale = inject(LocaleService);
  private readonly api = inject(FlashSaleService);
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  /** The live sale ending soonest, or null. */
  readonly sale = input<FlashSaleSummary | null>(null);
  readonly saleName = input('');
  /** Discounted products, used when no flash sale is live. */
  readonly fallback = input<ProductListItem[]>([]);
  readonly cardTemplate = input.required<TemplateRef<unknown>>();

  readonly lowStock = 10;
  readonly items = signal<FlashSaleItem[]>([]);
  readonly loading = signal(true);

  /** A live sale whose items are loading or loaded (an empty sale falls back to discounted products). */
  readonly showSale = computed(() => !!this.sale() && (this.loading() || this.items().length > 0));

  readonly title = computed(() => (this.showSale() ? this.saleName() || this.t('flashSales') : this.t('homeHotDeals')));

  constructor() {
    effect(() => {
      const sale = this.sale();
      if (!sale || !this.isBrowser) return;
      this.loading.set(true);
      this.api
        .getActive(sale.id, true)
        .pipe(catchError(() => of(null)))
        .subscribe((detail) => {
          this.items.set(detail?.items?.slice(0, 12) ?? []);
          this.loading.set(false);
        });
    });
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  itemTitle(item: FlashSaleItem): string {
    return this.locale.pick(item.title, item.titleAr);
  }

  round(n: number): number {
    return Math.round(n);
  }

  /** Bar fill: how much of the low-stock window is left (never 0 while in stock). */
  stockPercent(item: FlashSaleItem): number {
    return Math.max(8, Math.min(100, (item.availableQuantity / this.lowStock) * 100));
  }
}
