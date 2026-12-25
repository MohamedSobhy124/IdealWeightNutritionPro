import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { LocaleService } from '../../core/services/locale.service';
import { UiModalComponent } from './ui-modal.component';

/**
 * Product quick view: big photo on a soft stage, price with savings, stock, options
 * and trust perks, then add to cart / full details. Bottom sheet on phones.
 */
@Component({
  selector: 'ui-quick-view',
  standalone: true,
  imports: [RouterLink, IwnCurrencyPipe, UiModalComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ui-modal [open]="open()" [heading]="title()" [closeLabel]="closeLabel()" size="xl" [bare]="true" (closed)="closed.emit()">
      <div modal-bare class="qv">
        <div class="qv__stage">
          @if (discount() > 0) {
            <span class="qv__off"><bdi dir="ltr">-{{ discount() }}%</bdi></span>
          }
          @if (imageUrl()) {
            <img class="qv__img" [src]="imageUrl()" [alt]="title()" />
          } @else {
            <span class="material-icons qv__ph" aria-hidden="true">inventory_2</span>
          }
        </div>

        <div class="qv__info">
          @if (brand()) {
            <span class="qv__brand">{{ brand() }}</span>
          }
          <p class="qv__title">{{ title() }}</p>

          @if (reviewCount() > 0) {
            <p class="qv__rating">
              <span class="qv__stars" aria-hidden="true">
                @for (s of [1, 2, 3, 4, 5]; track s) {
                  <span class="material-icons">{{ rating() >= s ? 'star' : rating() >= s - 0.5 ? 'star_half' : 'star_border' }}</span>
                }
              </span>
              <span class="qv__rating-num">{{ rating().toFixed(1) }}</span>
              <span class="qv__rating-count">({{ reviewCount() }} {{ t('reviewsCountLabel') }})</span>
            </p>
          }

          <div class="qv__price-row">
            <span class="qv__price" [class.is-sale]="discount() > 0">{{ price() | iwnCurrency }}</span>
            @if (discount() > 0) {
              <span class="qv__was">{{ listPrice() | iwnCurrency }}</span>
              @let saved = listPrice() - price() | iwnCurrency;
              <span class="qv__save">{{ t('qvYouSave').replace('{amount}', saved) }}</span>
            }
          </div>

          <span class="qv__stock" [class.is-out]="!inStock()">
            <span class="qv__dot" aria-hidden="true"></span>{{ inStock() ? inStockLabel() : outOfStockLabel() }}
          </span>

          @if (description()) {
            <p class="qv__desc">{{ description() }}</p>
          }

          @if (optionChips().length) {
            <div class="qv__opts">
              <span class="qv__opts-label">{{ optionsLabel() || t('qvOptions') }}</span>
              <div class="qv__chips">
                @for (c of optionChips(); track c) {
                  <span class="qv__chip">{{ c }}</span>
                }
                @if (optionsMore() > 0) {
                  <span class="qv__chip qv__chip--more">+{{ optionsMore() }}</span>
                }
              </div>
            </div>
          }

          <ul class="qv__perks">
            <li><span class="material-icons" aria-hidden="true">verified</span>{{ t('qvOriginal') }}</li>
            <li><span class="material-icons" aria-hidden="true">local_shipping</span>{{ t('homeHeroPerkDelivery') }}</li>
            <li><span class="material-icons" aria-hidden="true">credit_card</span>{{ t('homeHeroPerkPay') }}</li>
          </ul>

          <div class="qv__actions">
            <button type="button" class="qv__add" [disabled]="!inStock() || busy()" (click)="addToCart.emit()">
              <span class="material-icons" aria-hidden="true">{{ busy() ? 'hourglass_top' : 'add_shopping_cart' }}</span>
              {{ addToCartLabel() }}
            </button>
            <a class="qv__more" [routerLink]="['/product', slug()]" (click)="closed.emit()">
              {{ t('qvViewFull') }}
              <span class="material-icons rtl:-scale-x-100" aria-hidden="true">arrow_forward</span>
            </a>
          </div>
        </div>
      </div>
    </ui-modal>
  `,
  styles: `
    .qv { display: grid; grid-template-columns: 1fr; }
    .qv__stage {
      position: relative; display: grid; place-items: center; overflow: hidden; width: 100%; height: min(18rem, 38dvh);
      background:
        radial-gradient(120% 90% at 50% 0%, rgb(255 255 255 / 0.95), transparent 60%),
        rgb(var(--rgb-stage));
    }
    :host-context(.dark) .qv__stage {
      background: radial-gradient(62% 60% at 50% 48%, #f3f6f4 0%, #e6ece8 48%, #a9b5ae 74%, rgb(var(--rgb-stage)) 100%);
    }
    .qv__img { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: contain; padding: 1.25rem; mix-blend-mode: multiply; }
    .qv__ph { font-size: 64px; color: rgb(var(--rgb-ink-300)); }
    .qv__off {
      position: absolute; top: 0.85rem; inset-inline-start: 0.85rem; z-index: 2; padding: 0.2rem 0.6rem; border-radius: 999px;
      background: rgb(var(--rgb-berry-solid)); color: #fff; font-size: 0.8rem; font-weight: 800;
      box-shadow: 0 8px 16px -10px rgb(var(--rgb-berry) / 0.9);
    }

    .qv__info { display: flex; flex-direction: column; gap: 0.6rem; padding: 1.1rem 1.15rem 1.25rem; }
    .qv__brand {
      align-self: flex-start; padding: 0.15rem 0.6rem; border-radius: 999px; background: rgb(var(--rgb-brand-50));
      color: rgb(var(--rgb-brand-700)); font-size: 0.7rem; font-weight: 800; letter-spacing: 0.04em;
    }
    .qv__title { margin: 0; font-size: 1.15rem; font-weight: 800; line-height: 1.35; color: rgb(var(--rgb-ink-900)); }
    .qv__rating { display: flex; align-items: center; gap: 0.35rem; margin: 0; font-size: 0.8rem; }
    .qv__stars { display: inline-flex; color: rgb(var(--rgb-sun)); }
    .qv__stars .material-icons { font-size: 17px; }
    .qv__rating-num { font-weight: 800; color: rgb(var(--rgb-ink-900)); }
    .qv__rating-count { color: rgb(var(--rgb-ink-500)); }

    .qv__price-row { display: flex; flex-wrap: wrap; align-items: baseline; gap: 0.5rem; }
    .qv__price { font-size: 1.6rem; font-weight: 900; color: rgb(var(--rgb-ink-900)); font-variant-numeric: tabular-nums; }
    .qv__price.is-sale { color: rgb(var(--rgb-berry-fg)); }
    .qv__was { font-size: 0.95rem; color: rgb(var(--rgb-ink-500)); text-decoration: line-through; }
    .qv__save {
      padding: 0.15rem 0.55rem; border-radius: 999px; background: rgb(var(--rgb-success-soft)); color: rgb(var(--rgb-success-fg));
      font-size: 0.72rem; font-weight: 800;
    }
    .qv__stock { display: inline-flex; align-items: center; gap: 0.4rem; font-size: 0.8rem; font-weight: 700; color: rgb(var(--rgb-success-fg)); }
    .qv__stock.is-out { color: rgb(var(--rgb-danger)); }
    .qv__dot { width: 0.5rem; height: 0.5rem; border-radius: 999px; background: currentColor; box-shadow: 0 0 0 3px color-mix(in srgb, currentColor 22%, transparent); }
    .qv__desc { margin: 0; font-size: 0.85rem; line-height: 1.55; color: rgb(var(--rgb-ink-600)); display: -webkit-box; -webkit-line-clamp: 3; -webkit-box-orient: vertical; overflow: hidden; }

    .qv__opts { display: flex; flex-direction: column; gap: 0.35rem; }
    .qv__opts-label { font-size: 0.72rem; font-weight: 700; color: rgb(var(--rgb-ink-500)); }
    .qv__chips { display: flex; flex-wrap: wrap; gap: 0.35rem; }
    .qv__chip {
      padding: 0.25rem 0.65rem; border-radius: 0.6rem; border: 1px solid rgb(var(--rgb-ink-200)); background: rgb(var(--rgb-surface-raised));
      font-size: 0.75rem; font-weight: 700; color: rgb(var(--rgb-ink-800));
    }
    .qv__chip--more { background: rgb(var(--rgb-ink-100)); color: rgb(var(--rgb-ink-600)); }

    .qv__perks {
      display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 0.4rem; margin: 0.15rem 0 0; padding: 0; list-style: none;
    }
    .qv__perks li {
      display: flex; flex-direction: column; align-items: center; gap: 0.2rem; padding: 0.5rem 0.3rem; border-radius: 0.8rem;
      background: rgb(var(--rgb-ink-50)); color: rgb(var(--rgb-ink-700)); font-size: 0.68rem; font-weight: 700; text-align: center;
    }
    .qv__perks .material-icons { font-size: 18px; color: rgb(var(--rgb-brand-600)); }

    .qv__actions { display: flex; flex-direction: column; gap: 0.5rem; margin-top: 0.25rem; }
    .qv__add {
      display: inline-flex; align-items: center; justify-content: center; gap: 0.45rem; min-height: 3rem; border: 0; border-radius: 999px;
      background: var(--grad-brand, rgb(var(--rgb-brand-solid))); color: #fff; font: inherit; font-size: 0.95rem; font-weight: 800; cursor: pointer;
      box-shadow: 0 14px 26px -16px rgb(var(--rgb-brand-600) / 0.95); transition: transform 0.15s ease, filter 0.15s ease;
    }
    .qv__add:hover:not(:disabled) { filter: brightness(1.06); transform: translateY(-1px); }
    .qv__add:active:not(:disabled) { transform: scale(0.98); }
    .qv__add:disabled { opacity: 0.55; cursor: not-allowed; }
    .qv__more {
      display: inline-flex; align-items: center; justify-content: center; gap: 0.3rem; min-height: 2.75rem; border-radius: 999px;
      border: 1.5px solid rgb(var(--rgb-ink-200)); color: rgb(var(--rgb-ink-800)); font-size: 0.88rem; font-weight: 700; text-decoration: none;
    }
    .qv__more:hover { border-color: rgb(var(--rgb-brand-500)); color: rgb(var(--rgb-brand-700)); }
    .qv__more .material-icons { font-size: 18px; }

    @media (min-width: 640px) {
      .qv { grid-template-columns: minmax(0, 1.05fr) minmax(0, 1fr); }
      .qv__stage { height: auto; min-height: 26rem; }
      .qv__img { padding: 2.5rem; }
      .qv__info { padding: 2rem 1.75rem 1.75rem; }
      .qv__title { font-size: 1.35rem; padding-inline-end: 2rem; }
      .qv__actions { flex-direction: row; }
      .qv__add { flex: 1.3; }
      .qv__more { flex: 1; }
    }
    @media (prefers-reduced-motion: reduce) {
      .qv__add { transition: none; }
      .qv__add:hover:not(:disabled), .qv__add:active:not(:disabled) { transform: none; }
    }
  `,
})
export class UiQuickViewComponent {
  private readonly locale = inject(LocaleService);

  readonly open = input(false);
  readonly title = input.required<string>();
  readonly slug = input.required<string>();
  readonly imageUrl = input.required<string>();
  readonly price = input.required<number>();
  readonly listPrice = input(0);
  readonly brand = input<string | null>(null);
  readonly description = input<string | null>(null);
  readonly inStock = input(true);
  readonly busy = input(false);
  readonly rating = input(0);
  readonly reviewCount = input(0);
  readonly optionChips = input<string[]>([]);
  readonly optionsMore = input(0);
  readonly optionsLabel = input<string | null>(null);
  readonly inStockLabel = input('In stock');
  readonly outOfStockLabel = input('Out of stock');
  readonly addToCartLabel = input('Add to cart');
  readonly viewDetailsLabel = input('View details');
  readonly closeLabel = input('Close');

  readonly closed = output<void>();
  readonly addToCart = output<void>();

  readonly discount = computed(() => {
    const list = this.listPrice();
    const price = this.price();
    return list > price && list > 0 ? Math.round(((list - price) / list) * 100) : 0;
  });

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
