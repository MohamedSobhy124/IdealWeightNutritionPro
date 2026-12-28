import { NgOptimizedImage } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UiPriceComponent } from './ui-price.component';

export type ProductCardDensity = 'compact' | 'comfortable';

@Component({
  selector: 'ui-product-card',
  standalone: true,
  imports: [NgOptimizedImage, RouterLink, UiPriceComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <article class="product-card group" [class.product-card--compact]="density() === 'compact'">
      <div class="product-card__media">
        <a [routerLink]="['/product', slug()]" class="product-card__image" tabindex="-1" aria-hidden="true">
          @if (imageUrl()) {
            <img
              [ngSrc]="imageUrl()"
              [alt]="title()"
              fill
              [priority]="imageFirst()"
              sizes="(max-width: 640px) 45vw, (max-width: 1024px) 30vw, 18vw"
              class="object-contain p-1.5 motion-reduce:transform-none"
              [class.opacity-60]="!inStock()"
              (load)="markSharpImage($event)"
            />
          } @else {
            <span class="product-card__empty"><span class="material-icons">inventory_2</span></span>
          }
        </a>

        @if (discountPercent() > 0 || flashSale()) {
          <span class="product-card__off">
            @if (flashSale()) {
              <span class="material-icons product-card__flash" role="img" [attr.aria-label]="flashLabel()">bolt</span>
            }
            @if (discountPercent() > 0) {
              <span dir="ltr">-{{ discountPercent() }}%</span>
            }
          </span>
        }

        @if (showQuickView()) {
          <button
            type="button"
            class="product-card__peek"
            [disabled]="busy()"
            (click)="onQuickView($event)"
            [attr.aria-label]="quickViewLabel()"
            [attr.title]="quickViewLabel()"
          >
            <span class="material-icons" aria-hidden="true">visibility</span>
          </button>
        }
      </div>

      <div class="product-card__body">
        <a [routerLink]="['/product', slug()]" class="product-card__link">
          @if (brand()) {
            <p class="product-card__brand">{{ brand() }}</p>
          }
          <h3 class="product-card__title">{{ title() }}</h3>
          @if (optionChips().length > 0) {
            <span class="product-card__opts" [attr.aria-label]="optionsLabel()">
              @for (chip of optionChips(); track chip; let last = $last) {
                <span class="product-card__opt">{{ chip }}</span>@if (!last) {<span aria-hidden="true"> · </span>}
              }
              @if (optionsMore() > 0) {
                <span class="product-card__opt product-card__opt--more" dir="ltr">+{{ optionsMore() }}</span>
              }
            </span>
          }
          <span class="product-card__facts">
            @if (rating() > 0) {
              <span class="product-card__rate" role="img" [attr.aria-label]="rating().toFixed(1) + ' / 5'">
                <span class="material-icons" aria-hidden="true">star</span>{{ rating().toFixed(1) }}
                @if (reviewCount() > 0 && !hasNote()) {
                  <span class="product-card__count">({{ reviewCount() }})</span>
                }
              </span>
            }
            @if (!inStock()) {
              <span class="product-card__stock">{{ outOfStockLabel() }}</span>
            } @else if (lowStockLabel() && stockLeft() > 0 && stockLeft() <= lowStockAt) {
              <span class="product-card__low">{{ lowStockLabel() }}</span>
            } @else if (isNew() && newLabel()) {
              <span class="product-card__tag product-card__tag--new">{{ newLabel() }}</span>
            } @else if (trending() && trendingLabel()) {
              <span class="product-card__tag product-card__tag--hot">{{ trendingLabel() }}</span>
            }
          </span>
        </a>

        <div class="product-card__foot">
          <ui-price class="product-card__price" [price]="price()" [listPrice]="listPrice()" />
          @if (cartQuantity() > 0) {
            <div class="product-card__stepper" role="group" [attr.aria-label]="inCartLabel() + ' - ' + title()">
              <button
                type="button"
                class="product-card__step"
                [disabled]="busy()"
                (click)="decrease.emit()"
                [attr.aria-label]="(cartQuantity() > 1 ? decreaseLabel() : removeLabel()) + ' - ' + title()"
              >
                <span class="material-icons" aria-hidden="true">{{ cartQuantity() > 1 ? 'remove' : 'delete_outline' }}</span>
              </button>
              <span class="product-card__qty" aria-live="polite" [attr.aria-busy]="busy()">
                <bdi>{{ cartQuantity() }}</bdi>
                <span class="sr-only">{{ inCartLabel() }}</span>
              </span>
              <button
                type="button"
                class="product-card__step"
                [disabled]="busy() || (maxQuantity() > 0 && cartQuantity() >= maxQuantity())"
                (click)="increase.emit()"
                [attr.aria-label]="increaseLabel() + ' - ' + title()"
              >
                <span class="material-icons" aria-hidden="true">add</span>
              </button>
            </div>
          } @else if (!inStock()) {
            <a
              [routerLink]="['/product', slug()]"
              class="product-card__add product-card__add--notify"
              [attr.aria-label]="notifyLabel() + ' - ' + title()"
              [attr.title]="notifyLabel()"
            >
              <span class="material-icons" aria-hidden="true">notifications_none</span>
            </a>
          } @else {
            <button
              type="button"
              class="product-card__add"
              [disabled]="busy()"
              [attr.aria-busy]="busy()"
              [attr.aria-label]="quickAddLabel() + ' - ' + title()"
              [attr.title]="quickAddLabel()"
              (click)="quickAdd.emit()"
            >
              <span class="material-icons" aria-hidden="true">add</span>
            </button>
          }
        </div>
      </div>

      <button
        type="button"
        class="product-card__wish"
        [class.product-card__wish--on]="inWishlist()"
        [disabled]="busy()"
        (click)="onToggleWishlist($event)"
        [attr.aria-label]="wishlistLabel()"
        [attr.aria-pressed]="inWishlist()"
      >
        <span class="material-icons" aria-hidden="true">{{ inWishlist() ? 'favorite' : 'favorite_border' }}</span>
      </button>
    </article>
  `,
  styles: `
    :host { display: block; height: 100%; min-width: 0; }
    .product-card {
      position: relative;
      display: flex;
      flex-direction: column;
      gap: 0.5rem;
      height: 100%;
      padding: 0.5rem;
      border: 1px solid rgb(var(--rgb-ink-200));
      border-radius: 0.75rem;
      background: rgb(var(--rgb-surface-raised));
      transition: border-color 0.2s ease, box-shadow 0.2s ease;
    }
    @media (hover: hover) {
      .product-card:hover { border-color: rgb(var(--rgb-brand-400)); box-shadow: var(--shadow-card); }
    }
    .product-card__media {
      position: relative;
      flex: none;
      aspect-ratio: 1 / 0.9;
      overflow: hidden;
      border-radius: 0.5625rem;
      background: rgb(var(--rgb-photo));
    }
    .product-card__image { position: relative; display: block; width: 100%; height: 100%; }
    /* White photo backgrounds take the soft green, so products don't sit in white boxes. */
    .product-card__image img { mix-blend-mode: multiply; }
    .product-card__empty { display: grid; place-items: center; height: 100%; color: rgb(98 110 103); }
    .product-card__empty .material-icons { font-size: 2.25rem; }
    .product-card__img--zoom { transition: transform 0.4s var(--ease-out); }
    @media (hover: hover) and (prefers-reduced-motion: no-preference) {
      .group:hover .product-card__img--zoom { transform: scale(1.05); }
    }
    .product-card__off {
      position: absolute;
      top: 0;
      inset-inline-start: 0;
      z-index: 1;
      display: inline-flex;
      align-items: center;
      padding: 0.1rem 0.4rem;
      border-end-end-radius: 0.5rem;
      background: rgb(var(--rgb-deal-red-solid));
      color: #fff;
      font-size: 0.78rem;
      font-weight: 800;
      line-height: 1.35;
      pointer-events: none;
    }
    .product-card__flash { font-size: 0.95rem; margin-inline-start: -0.2rem; color: rgb(var(--rgb-deal)); }
    .product-card__peek {
      position: absolute;
      bottom: 0.25rem;
      inset-inline-end: 0.25rem;
      z-index: 1;
      display: none;
      width: 2rem;
      height: 2rem;
      place-items: center;
      border: 0;
      border-radius: 0.5rem;
      background: #fff;
      color: rgb(var(--rgb-brand-solid));
      box-shadow: 0 2px 8px rgb(0 0 0 / 0.2);
      cursor: pointer;
    }
    .product-card__peek .material-icons { font-size: 1.1rem; }
    @media (hover: hover) and (min-width: 640px) {
      .product-card__peek { display: grid; opacity: 0; transition: opacity 0.15s ease; }
      .group:hover .product-card__peek, .product-card__peek:focus-visible { opacity: 1; }
    }
    .product-card__body { display: flex; flex: 1; flex-direction: column; justify-content: space-between; gap: 0.25rem; min-width: 0; }
    .product-card__link { display: block; min-width: 0; color: inherit; text-decoration: none; }
    .product-card__brand {
      overflow: hidden;
      margin: 0;
      font-size: 0.72rem;
      font-weight: 700;
      line-height: 1.35;
      color: rgb(var(--rgb-brand-600));
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .product-card__title {
      display: -webkit-box;
      -webkit-box-orient: vertical;
      -webkit-line-clamp: 2;
      overflow: hidden;
      margin: 0;
      font-family: inherit;
      font-size: 0.875rem;
      font-weight: 600;
      line-height: 1.35;
      letter-spacing: 0;
      color: rgb(var(--rgb-ink-900));
    }
    .group:hover .product-card__title { color: rgb(var(--rgb-brand-600)); }
    /* Options (e.g. flavours) on one line, extra values folded into "+N". */
    .product-card__opts {
      display: block;
      overflow: hidden;
      margin-top: 0.1rem;
      font-size: 0.72rem;
      line-height: 1.4;
      color: rgb(var(--rgb-ink-500));
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .product-card__opt--more { margin-inline-start: 0.25rem; font-weight: 700; color: rgb(var(--rgb-brand-700)); }
    .product-card__facts {
      display: flex;
      align-items: center;
      gap: 0.4rem;
      overflow: hidden;
      margin-top: 0.15rem;
      font-size: 0.78rem;
      line-height: 1.4;
      color: rgb(var(--rgb-ink-500));
      white-space: nowrap;
    }
    .product-card__rate { display: inline-flex; flex: none; align-items: center; gap: 0.2rem; font-variant-numeric: tabular-nums; }
    .product-card__rate .material-icons { font-size: 0.95rem; color: rgb(217 145 0); }
    .product-card__low, .product-card__stock, .product-card__tag { overflow: hidden; font-weight: 700; text-overflow: ellipsis; }
    .product-card__low, .product-card__tag--hot { color: rgb(var(--rgb-deal-red)); }
    .product-card__stock { color: rgb(var(--rgb-ink-700)); }
    .product-card__tag--new { color: rgb(var(--rgb-brand-700)); }
    .product-card__foot { display: flex; align-items: flex-end; justify-content: space-between; gap: 0.25rem 0.5rem; }
    /* The quantity buttons need more room than the add button. */
    .product-card__foot:has(.product-card__stepper) { flex-wrap: wrap; }
    /* Old price above the price, so the price keeps its place next to the button. */
    .product-card__price { min-width: 0; flex-direction: column-reverse; align-items: flex-start; gap: 0; line-height: 1.25; white-space: nowrap; }
    .product-card__add {
      position: relative;
      display: grid;
      place-items: center;
      flex: none;
      width: 2.5rem;
      height: 2.5rem;
      margin-inline-start: auto;
      border: 0;
      border-radius: 0.6875rem;
      background: rgb(var(--rgb-brand-solid));
      color: #fff;
      cursor: pointer;
      text-decoration: none;
      transition: background-color 0.15s ease, transform 0.15s ease;
    }
    /* A finger needs more room than the button shows. */
    .product-card__add::after { content: ''; position: absolute; inset: -0.35rem; }
    .product-card__add:hover:not(:disabled) { background: rgb(var(--rgb-brand-solid-hover)); }
    .product-card__add:active { transform: scale(0.94); }
    .product-card__add:disabled { opacity: 0.55; cursor: progress; }
    .product-card__add .material-icons { font-size: 1.4rem; }
    /* Two cards in a row on a phone: the price stays on one line next to a smaller button. */
    @media (max-width: 639.98px) {
      .product-card__foot { gap: 0.25rem; }
      .product-card__price { letter-spacing: -0.02em; }
      .product-card__price ::ng-deep > span:first-child { font-size: 0.95rem; }
      .product-card__add { width: 2.25rem; height: 2.25rem; }
      .product-card__add::after { inset: -0.5rem; }
    }
    .product-card__add--notify, .product-card__add--notify:hover:not(:disabled) {
      border: 1.5px solid rgb(var(--rgb-brand-600));
      background: transparent;
      color: rgb(var(--rgb-brand-600));
    }
    .product-card__add:focus-visible, .product-card__step:focus-visible, .product-card__wish:focus-visible, .product-card__peek:focus-visible {
      outline: 2px solid rgb(var(--rgb-brand-500));
      outline-offset: 2px;
    }
    .product-card__wish {
      position: absolute;
      top: 0.5rem;
      inset-inline-end: 0.5rem;
      z-index: 1;
      display: grid;
      place-items: center;
      width: 2.75rem;
      height: 2.75rem;
      padding: 0;
      border: 0;
      background: transparent;
      color: rgb(var(--rgb-deal-fg));
      cursor: pointer;
    }
    /* The photo is light in both themes, and so is the disc that keeps the heart readable on it. */
    .product-card__wish::before { content: ''; position: absolute; inset: 0.375rem; border-radius: 999px; background: rgb(255 255 255 / 0.88); }
    .product-card__wish .material-icons { position: relative; font-size: 1.2rem; transition: transform 0.2s var(--ease-spring); }
    .product-card__wish:hover .material-icons { transform: scale(1.12); }
    .product-card__wish--on { color: rgb(var(--rgb-deal-red-solid)); }
    /* In-cart quantity (takes the place of the add button once the item is in the cart). */
    .product-card__stepper {
      display: flex;
      flex: none;
      align-items: center;
      height: 2.5rem;
      margin-inline-start: auto;
      border-radius: 0.6875rem;
      background: rgb(var(--rgb-brand-50));
    }
    .product-card__step {
      position: relative;
      display: grid;
      place-items: center;
      width: 2.1rem;
      height: 2.5rem;
      padding: 0;
      border: 0;
      border-radius: 0.6875rem;
      background: rgb(var(--rgb-brand-solid));
      color: #fff;
      cursor: pointer;
    }
    .product-card__step::after { content: ''; position: absolute; inset: -0.35rem -0.2rem; }
    .product-card__step .material-icons { font-size: 1.1rem; }
    .product-card__step:disabled { opacity: 0.45; cursor: not-allowed; }
    .product-card__qty { min-width: 1.6rem; text-align: center; font-size: 0.95rem; font-weight: 800; color: rgb(var(--rgb-brand-700)); }
    .product-card__qty[aria-busy='true'] { opacity: 0.55; }
    @media (prefers-reduced-motion: reduce) {
      .product-card__add:active { transform: none; }
    }
  `,
})
export class UiProductCardComponent {
  readonly title = input.required<string>();
  readonly slug = input.required<string>();
  readonly imageUrl = input.required<string>();
  /** Load the photo straight away: for the cards at the top of a list, which are on screen first. */
  readonly imageFirst = input(false);
  readonly price = input.required<number>();
  readonly listPrice = input<number>(0);
  readonly brand = input<string | null>(null);
  readonly flashSale = input(false);
  readonly inWishlist = input(false);
  readonly busy = input(false);
  readonly rating = input(0);
  readonly reviewCount = input(0);
  readonly inStock = input(true);
  readonly showQuickView = input(false);
  readonly density = input<ProductCardDensity>('compact');
  readonly alwaysShowActions = input(false);
  readonly quickAddLabel = input('View');
  readonly quickViewLabel = input('Quick view');
  readonly flashLabel = input('Flash');
  readonly wishlistLabel = input('Wishlist');
  readonly outOfStockLabel = input('Out of stock');
  /** Name of the bell that leads to the stock alert on the product page. */
  readonly notifyLabel = input('Notify me');
  /** "New" / "Trending" tags (shown only with a label; one at a time, New first). */
  readonly isNew = input(false);
  readonly trending = input(false);
  readonly newLabel = input('');
  readonly trendingLabel = input('');
  /** Real units left; with a label, 1–5 shows a low-stock chip. */
  readonly stockLeft = input(0);
  readonly lowStockLabel = input('');
  readonly lowStockAt = 5;
  /** Optional second picture shown on hover. */
  readonly secondImageUrl = input<string | null>(null);
  /** Option values to show as small chips under the title (e.g. flavours). */
  readonly optionChips = input<string[]>([]);
  /** How many more values exist beyond the chips ("+N"). */
  readonly optionsMore = input(0);
  /** Accessible name for the chip row, e.g. "Flavour: Chocolate, Vanilla and 3 more". */
  readonly optionsLabel = input<string | null>(null);
  /** Quantity of this product already in the cart; above 0 the add button becomes a stepper. */
  readonly cartQuantity = input(0);
  readonly maxQuantity = input(0);
  readonly inCartLabel = input('In cart');
  readonly increaseLabel = input('Increase quantity');
  readonly decreaseLabel = input('Decrease quantity');
  readonly removeLabel = input('Remove');

  readonly quickAdd = output<void>();
  readonly increase = output<void>();
  readonly decrease = output<void>();
  readonly quickView = output<void>();
  readonly toggleWishlist = output<Event>();

  protected readonly discountPercent = computed(() => {
    const list = this.listPrice();
    const price = this.price();
    if (!list || list <= price) return 0;
    return Math.round(((list - price) / list) * 100);
  });

  /** A stock note or tag takes the place of the review count on the one line there is. */
  protected readonly hasNote = computed(
    () =>
      !this.inStock() ||
      (!!this.lowStockLabel() && this.stockLeft() > 0 && this.stockLeft() <= this.lowStockAt) ||
      (this.isNew() && !!this.newLabel()) ||
      (this.trending() && !!this.trendingLabel()),
  );

  protected onToggleWishlist(event: Event): void {
    event.stopPropagation();
    event.preventDefault();
    this.toggleWishlist.emit(event);
  }

  protected onQuickView(event: Event): void {
    event.stopPropagation();
    event.preventDefault();
    this.quickView.emit();
  }

  /** Skip the hover zoom when the source is too small to scale cleanly. */
  protected markSharpImage(event: Event): void {
    const img = event.target as HTMLImageElement | null;
    if (!img) return;
    // With several sizes on offer, naturalWidth is the width of the place on the page. The file itself,
    // already in the browser's cache, knows how many pixels there are.
    const file = new Image();
    file.onload = () => {
      const asked = Number(/[?&]w=(\d+)/.exec(file.src)?.[1] ?? 200);
      if (file.naturalWidth >= Math.min(200, asked)) img.classList.add('product-card__img--zoom');
    };
    file.src = img.currentSrc || img.src;
  }
}
