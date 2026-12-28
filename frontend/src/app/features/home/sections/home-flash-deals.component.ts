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
                <ui-skeleton height="15rem" />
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
    .fd {
      position: relative;
      isolation: isolate;
      overflow: hidden;
      border-radius: 1.5rem;
      padding: 0.9rem 0.75rem 0.6rem;
      background:
        radial-gradient(120% 80% at 100% 0%, rgb(var(--rgb-sun) / 0.22), transparent 60%),
        linear-gradient(180deg, rgb(var(--rgb-berry-soft)) 0%, rgb(var(--rgb-surface-raised)) 62%);
      border: 1px solid rgb(var(--rgb-berry) / 0.14);
    }
    .fd__head {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 0.6rem 0.75rem;
      margin-bottom: 0.75rem;
      padding: 0.6rem 0.75rem;
      border-radius: 1.1rem;
      background: var(--grad-warm);
      color: #fff;
      box-shadow: 0 14px 26px -18px rgb(var(--rgb-berry) / 0.9);
    }
    .fd__title-wrap { display: flex; align-items: center; gap: 0.55rem; min-width: 0; flex: 1 1 auto; }
    .fd__bolt {
      display: grid;
      place-items: center;
      flex: none;
      width: 2.1rem;
      height: 2.1rem;
      border-radius: 0.75rem;
      background: rgb(255 255 255 / 0.22);
    }
    .fd__bolt .material-icons { font-size: 1.3rem; animation: fd-pulse 1.6s ease-in-out infinite; }
    .fd__title { margin: 0; color: inherit; font-size: 1.05rem; font-weight: 800; line-height: 1.2; }
    .fd__sub { margin: 0.1rem 0 0; font-size: 0.72rem; }
    .fd__timer { display: flex; align-items: center; gap: 0.45rem; order: 3; width: 100%; }
    .fd__ends { font-size: 0.72rem; font-weight: 700; }
    .fd__all {
      display: inline-flex;
      align-items: center;
      min-height: 2rem;
      padding: 0.2rem 0.4rem 0.2rem 0.75rem;
      border-radius: 999px;
      background: #fff;
      color: rgb(var(--rgb-berry-solid));
      font-size: 0.78rem;
      font-weight: 800;
      text-decoration: none;
      white-space: nowrap;
    }
    :host-context([dir='rtl']) .fd__all { padding: 0.2rem 0.75rem 0.2rem 0.4rem; }
    .fd__all .material-icons { font-size: 18px; }
    .fd__skel { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 0.75rem; }
    @media (min-width: 640px) { .fd__skel { grid-template-columns: repeat(4, minmax(0, 1fr)); } }

    @media (min-width: 640px) {
      .fd { padding: 1rem 1rem 0.75rem; }
      .fd__head { flex-wrap: nowrap; padding: 0.75rem 1rem; }
      .fd__timer { order: 0; width: auto; }
      .fd__title { font-size: 1.35rem; }
    }
    @media (min-width: 1024px) {
      .fd { padding: 1.25rem 1.25rem 1rem; border-radius: 1.75rem; }
    }

    /* ---- Flash item card ---- */
    .fc {
      display: flex;
      flex-direction: column;
      height: 100%;
      overflow: hidden;
      border-radius: 1rem;
      background: rgb(var(--rgb-surface-raised));
      box-shadow: 0 1px 2px rgb(0 0 0 / 0.05), 0 10px 22px -18px rgb(var(--rgb-ink-900) / 0.45);
      color: rgb(var(--rgb-ink-900));
      text-decoration: none;
      transition: transform 0.2s ease, box-shadow 0.2s ease;
    }
    @media (hover: hover) {
      .fc:hover { transform: translateY(-3px); box-shadow: 0 18px 30px -18px rgb(var(--rgb-berry) / 0.55); }
    }
    .fc:active { transform: scale(0.98); }
    .fc__media {
      position: relative;
      display: block;
      aspect-ratio: 1;
      background: rgb(var(--rgb-ink-50, 248 250 252));
    }
    :host-context(.dark) .fc__media { background: rgb(255 255 255 / 0.95); }
    .fc__media img { width: 100%; height: 100%; object-fit: contain; padding: 0.6rem; }
    .fc__off {
      position: absolute;
      top: 0.5rem;
      inset-inline-start: 0.5rem;
      padding: 0.15rem 0.45rem;
      border-radius: 0.45rem;
      background: rgb(var(--rgb-berry-solid));
      color: #fff;
      font-size: 0.75rem;
      font-weight: 800;
      direction: ltr;
    }
    .fc__body { display: flex; flex: 1; flex-direction: column; gap: 0.3rem; padding: 0.6rem 0.7rem 0.75rem; }
    .fc__name {
      font-size: 0.8rem;
      font-weight: 600;
      line-height: 1.3;
      display: -webkit-box;
      -webkit-line-clamp: 2;
      -webkit-box-orient: vertical;
      overflow: hidden;
      min-height: 2.1em;
    }
    .fc__prices { display: flex; flex-wrap: wrap; align-items: baseline; gap: 0.1rem 0.4rem; margin-top: auto; }
    .fc__price { font-size: 0.95rem; font-weight: 800; color: rgb(var(--rgb-berry-fg)); }
    .fc__was { font-size: 0.72rem; color: rgb(var(--rgb-ink-500)); }
    .fc__stock { display: flex; flex-direction: column; gap: 0.2rem; font-size: 0.68rem; font-weight: 700; color: rgb(var(--rgb-berry-fg)); }
    .fc__stock--out { color: rgb(var(--rgb-ink-500)); }
    .fc__bar { display: block; height: 0.3rem; border-radius: 999px; background: rgb(var(--rgb-berry) / 0.15); overflow: hidden; }
    .fc__bar > span { display: block; height: 100%; border-radius: inherit; background: var(--grad-warm); }

    @keyframes fd-pulse { 0%, 100% { transform: scale(1); } 50% { transform: scale(1.15); } }
    @media (prefers-reduced-motion: reduce) {
      .fd__bolt .material-icons { animation: none; }
      .fc { transition: none; }
      .fc:hover, .fc:active { transform: none; }
    }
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
