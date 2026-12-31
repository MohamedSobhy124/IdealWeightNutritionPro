import { NgOptimizedImage } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UiPriceComponent } from './ui-price.component';
import { UiRatingStarsComponent } from './ui-rating-stars.component';

export type ProductCardDensity = 'compact' | 'comfortable';

@Component({
  selector: 'ui-product-card',
  standalone: true,
  imports: [NgOptimizedImage, RouterLink, UiPriceComponent, UiRatingStarsComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <article
      class="product-card group flex h-full flex-col"
      [class.product-card--compact]="density() === 'compact'"
    >
      <div class="product-card__media relative aspect-[4/5] sm:aspect-square">
        <div class="product-card__badges absolute start-2.5 top-2.5 z-10 flex flex-col items-start gap-1">
          @if (flashSale()) {
            <span class="product-card__flash">
              <span class="material-icons !text-[13px]" aria-hidden="true">bolt</span>{{ flashLabel() }}
            </span>
          }
          @if (discountPercent() > 0) {
            <span class="product-card__off" dir="ltr">-{{ discountPercent() }}%</span>
          }
          @if (isNew() && newLabel()) {
            <span class="product-card__tag product-card__tag--new">{{ newLabel() }}</span>
          } @else if (trending() && trendingLabel()) {
            <span class="product-card__tag product-card__tag--hot">
              <span class="material-icons !text-[12px]" aria-hidden="true">local_fire_department</span>{{ trendingLabel() }}
            </span>
          }
        </div>

        @if (!inStock()) {
          <span class="product-card__stock absolute start-2.5 bottom-2.5 z-10">
            {{ outOfStockLabel() }}
          </span>
        } @else if (lowStockLabel() && stockLeft() > 0 && stockLeft() <= lowStockAt) {
          <span class="product-card__low absolute start-2.5 bottom-2.5 z-10">
            <span class="material-icons !text-[13px]" aria-hidden="true">schedule</span>{{ lowStockLabel() }}
          </span>
        }

        <button
          type="button"
          class="product-card__wish absolute end-2.5 top-2.5 z-10"
          [class.product-card__wish--on]="inWishlist()"
          [disabled]="busy()"
          (click)="onToggleWishlist($event)"
          [attr.aria-label]="wishlistLabel()"
          [attr.aria-pressed]="inWishlist()"
        >
          <span class="material-icons !text-[18px]" aria-hidden="true">{{ inWishlist() ? 'favorite' : 'favorite_border' }}</span>
        </button>

        @if (showQuickView()) {
          <button
            type="button"
            class="product-card__peek absolute bottom-2.5 end-2.5 z-10"
            [disabled]="busy()"
            (click)="onQuickView($event)"
            [attr.aria-label]="quickViewLabel()"
            [attr.title]="quickViewLabel()"
          >
            <span class="material-icons !text-[18px]" aria-hidden="true">visibility</span>
          </button>
        }

        <a [routerLink]="['/product', slug()]" class="product-card__image relative block h-full" tabindex="-1" aria-hidden="true">
          @if (imageUrl()) {
            <img
              [ngSrc]="imageUrl()"
              [alt]="title()"
              fill
              sizes="(max-width: 640px) 50vw, (max-width: 1024px) 33vw, 25vw"
              class="object-contain p-5 motion-reduce:transform-none"
              [class.opacity-60]="!inStock()"
              (load)="markSharpImage($event)"
            />
          } @else {
            <span class="flex h-full items-center justify-center text-ink-300">
              <span class="material-icons !text-[48px]">inventory_2</span>
            </span>
          }
        </a>
      </div>

      <div class="product-card__body flex flex-1 flex-col gap-1 px-2.5 pb-2.5 pt-3 sm:px-3 sm:pb-3">
        <a [routerLink]="['/product', slug()]" class="block min-w-0 flex-1 no-underline">
          @if (brand()) {
            <p class="product-card__brand">{{ brand() }}</p>
          }
          <h3 class="product-card__title">{{ title() }}</h3>
          @if (optionChips().length > 0) {
            <span class="product-card__opts" [attr.aria-label]="optionsLabel()">
              @for (chip of optionChips(); track chip) {
                <span class="product-card__opt">{{ chip }}</span>
              }
              @if (optionsMore() > 0) {
                <span class="product-card__opt product-card__opt--more" dir="ltr">+{{ optionsMore() }}</span>
              }
            </span>
          }
          @if (rating() > 0) {
            <ui-rating-stars class="mt-1.5" [rating]="rating()" [count]="reviewCount()" [size]="13" [showValue]="true" />
          }
          <ui-price class="product-card__price mt-2" [price]="price()" [listPrice]="listPrice()" />
        </a>

        <div class="product-card__actions mt-auto flex gap-2 pt-2.5">
          @if (cartQuantity() > 0) {
            <div class="product-card__stepper" role="group" [attr.aria-label]="inCartLabel() + ' - ' + title()">
              <button
                type="button"
                class="product-card__step"
                [disabled]="busy()"
                (click)="decrease.emit()"
                [attr.aria-label]="(cartQuantity() > 1 ? decreaseLabel() : removeLabel()) + ' - ' + title()"
              >
                <span class="material-icons !text-[18px]" aria-hidden="true">{{ cartQuantity() > 1 ? 'remove' : 'delete_outline' }}</span>
              </button>
              <span class="product-card__qty" aria-live="polite" [attr.aria-busy]="busy()">
                <bdi>{{ cartQuantity() }}</bdi>
                <span class="product-card__qty-label">{{ inCartLabel() }}</span>
              </span>
              <button
                type="button"
                class="product-card__step"
                [disabled]="busy() || (maxQuantity() > 0 && cartQuantity() >= maxQuantity())"
                (click)="increase.emit()"
                [attr.aria-label]="increaseLabel() + ' - ' + title()"
              >
                <span class="material-icons !text-[18px]" aria-hidden="true">add</span>
              </button>
            </div>
          } @else {
          <button
            type="button"
            class="product-card__add ui-btn-primary w-full min-w-0 flex-1"
            [disabled]="busy() || !inStock()"
            [attr.aria-busy]="busy()"
            [attr.aria-label]="quickAddLabel() + ' - ' + title()"
            (click)="quickAdd.emit()"
          >
            <span class="material-icons !text-[18px]" aria-hidden="true">add_shopping_cart</span>
            <span class="truncate text-xs font-semibold sm:text-sm">{{ quickAddLabel() }}</span>
          </button>
          }
        </div>
      </div>
    </article>
  `,
  styles: `
    :host { display: block; height: 100%; }
    .product-card {
      position: relative;
      border-radius: 1.25rem;
      border: 1px solid rgb(var(--rgb-ink-200) / 0.7);
      background: rgb(var(--rgb-surface-raised));
      padding: 0.375rem;
      transition:
        box-shadow 0.3s var(--ease-out),
        border-color 0.3s var(--ease-out),
        transform 0.3s var(--ease-out);
    }
    @media (hover: hover) {
      .product-card:hover {
        border-color: rgb(var(--rgb-brand-200) / 0.9);
        box-shadow: var(--shadow-lift);
        transform: translateY(-3px);
      }
    }
    .product-card__media {
      overflow: hidden;
      border-radius: 0.95rem;
      background:
        radial-gradient(120% 80% at 50% 0%, rgb(255 255 255 / 0.9), transparent 60%),
        rgb(var(--rgb-stage));
    }
    /* Dark mode: a soft "spotlight" pedestal. White photo backgrounds multiply into the
       lit centre, so products glow on the card instead of sitting in white boxes. */
    :host-context(.dark) .product-card__media {
      background: radial-gradient(70% 66% at 50% 48%, #f3f6f4 0%, #e6ece8 48%, #a9b5ae 74%, rgb(var(--rgb-stage)) 100%);
      box-shadow: inset 0 0 0 1px rgb(255 255 255 / 0.04);
    }
    :host-context(.dark) .product-card__image img {
      mix-blend-mode: multiply;
    }
    .product-card__img--zoom {
      transition: transform 0.6s var(--ease-out);
    }
    @media (hover: hover) and (prefers-reduced-motion: no-preference) {
      .group:hover .product-card__img--zoom {
        transform: scale(1.06);
      }
    }
    .product-card__flash,
    .product-card__off {
      display: inline-flex;
      align-items: center;
      gap: 0.15rem;
      border-radius: 999px;
      padding: 0.2rem 0.55rem;
      font-size: 0.7rem;
      font-weight: 800;
      line-height: 1.25;
    }
    .product-card__flash {
      background: rgb(var(--rgb-night));
      color: rgb(var(--rgb-lime));
    }
    .product-card__off {
      background: rgb(var(--rgb-citrus-solid));
      color: #fff;
    }
    .product-card__stock {
      border-radius: 999px;
      background: rgb(var(--rgb-ink-900) / 0.88);
      color: rgb(var(--rgb-surface));
      padding: 0.2rem 0.6rem;
      font-size: 0.7rem;
      font-weight: 700;
      line-height: 1.3;
    }
    .product-card__wish,
    .product-card__peek {
      display: inline-flex;
      height: 2.25rem;
      width: 2.25rem;
      align-items: center;
      justify-content: center;
      border-radius: 999px;
      border: 1px solid rgb(var(--rgb-ink-200) / 0.8);
      background: rgb(var(--rgb-surface-raised) / 0.92);
      color: rgb(var(--rgb-ink-600));
      cursor: pointer;
      backdrop-filter: blur(6px);
      transition: color 0.15s ease, background 0.15s ease, transform 0.2s var(--ease-spring), opacity 0.2s ease;
    }
    .product-card__wish:hover,
    .product-card__peek:hover {
      color: rgb(var(--rgb-brand-700));
      transform: scale(1.08);
    }
    .product-card__wish:active { transform: scale(0.92); }
    /* Phones: no room next to the low-stock label; the picture opens the product. */
    @media (max-width: 639.98px) {
      .product-card__peek { display: none; }
    }
    .product-card__wish--on {
      color: rgb(var(--rgb-danger));
      border-color: rgb(var(--rgb-danger) / 0.25);
      background: rgb(var(--rgb-danger-soft));
    }
    @media (hover: hover) {
      .product-card__peek { opacity: 0; transform: translateY(6px); }
      .group:hover .product-card__peek,
      .product-card__peek:focus-visible { opacity: 1; transform: none; }
    }
    .product-card__brand {
      margin: 0 0 0.15rem;
      font-size: 0.65rem;
      font-weight: 700;
      letter-spacing: 0.08em;
      text-transform: uppercase;
      color: rgb(var(--rgb-brand-600));
    }
    :host-context([dir='rtl']) .product-card__brand { letter-spacing: 0; font-size: 0.72rem; }
    .product-card__title {
      margin: 0;
      display: -webkit-box;
      -webkit-box-orient: vertical;
      -webkit-line-clamp: 2;
      overflow: hidden;
      min-height: 2.45rem;
      font-family: Outfit, Manrope, system-ui, sans-serif;
      font-size: 0.92rem;
      font-weight: 600;
      line-height: 1.33;
      letter-spacing: -0.015em;
      color: rgb(var(--rgb-ink-900));
      transition: color 0.15s ease;
    }
    .group:hover .product-card__title { color: rgb(var(--rgb-brand-600)); }
    /* Option chips (e.g. flavours): one line of whole chips; one that does not fit wraps out of sight. */
    .product-card__opts {
      display: flex;
      flex-wrap: wrap;
      gap: 0.25rem;
      height: calc(1.19rem + 2px);
      margin-top: 0.35rem;
      overflow: hidden;
    }
    .product-card__opt {
      flex: none;
      max-width: min(7.5rem, 100%);
      padding: 0.1rem 0.45rem;
      border-radius: 999px;
      background: rgb(var(--rgb-ink-100) / 0.8);
      border: 1px solid rgb(var(--rgb-ink-200) / 0.7);
      color: rgb(var(--rgb-ink-600));
      font-size: 0.66rem;
      font-weight: 600;
      line-height: 1.5;
      white-space: nowrap;
      overflow: hidden;
      text-overflow: ellipsis;
    }
    .product-card__opt--more {
      background: rgb(var(--rgb-brand-50));
      border-color: rgb(var(--rgb-brand-500) / 0.25);
      color: rgb(var(--rgb-brand-700));
      font-weight: 800;
    }
    :host-context([dir='rtl']) .product-card__title {
      font-family: 'IBM Plex Sans Arabic', Tajawal, system-ui, sans-serif;
      letter-spacing: 0;
      line-height: 1.5;
      min-height: 2.75rem;
    }
    .product-card__add {
      min-height: 2.75rem;
      border-radius: 0.85rem;
    }
    .product-card__add:active { transform: scale(0.97); }
    /* Narrow cards: the words on the button come before its icon and side space. */
    .product-card__actions { container-type: inline-size; }
    @container (max-width: 11rem) {
      .product-card__add { gap: 0.3rem; padding-inline: 0.4rem; }
    }
    @container (max-width: 8.5rem) {
      .product-card__add .material-icons { display: none; }
    }
    @container (max-width: 7rem) {
      .product-card__add .truncate { white-space: normal; line-height: 1.2; }
    }
    /* Low stock chip ("Only 3 left") from the real stock count. */
    .product-card__low {
      display: inline-flex;
      align-items: center;
      gap: 0.2rem;
      border-radius: 999px;
      padding: 0.2rem 0.55rem;
      background: rgb(var(--rgb-berry-solid));
      color: #fff;
      font-size: 0.68rem;
      font-weight: 800;
      line-height: 1.3;
      box-shadow: 0 6px 14px -8px rgb(var(--rgb-berry) / 0.9);
    }
    .product-card__tag {
      display: inline-flex;
      align-items: center;
      gap: 0.1rem;
      border-radius: 999px;
      padding: 0.15rem 0.5rem;
      font-size: 0.65rem;
      font-weight: 800;
      line-height: 1.3;
    }
    .product-card__tag--new { background: rgb(var(--rgb-sky-solid)); color: #fff; }
    .product-card__tag--hot { background: rgb(var(--rgb-sun-soft)); color: rgb(var(--rgb-sun-fg)); }
    /* In-cart quantity stepper (replaces the add button once the item is in the cart). */
    .product-card__stepper {
      display: flex;
      flex: 1;
      align-items: center;
      justify-content: space-between;
      gap: 0.25rem;
      min-height: 2.75rem;
      padding: 0.2rem;
      border-radius: 0.85rem;
      background: rgb(var(--rgb-brand-500) / 0.1);
      border: 1px solid rgb(var(--rgb-brand-500) / 0.3);
      animation: pc-pop 0.25s ease;
    }
    .product-card__step {
      display: grid;
      place-items: center;
      width: 2.3rem;
      height: 2.3rem;
      border: 0;
      border-radius: 0.65rem;
      background: rgb(var(--rgb-brand-solid));
      color: #fff;
      cursor: pointer;
      transition: transform 0.15s ease, opacity 0.2s ease;
    }
    .product-card__step:active { transform: scale(0.92); }
    .product-card__step:disabled { opacity: 0.45; cursor: not-allowed; }
    .product-card__qty {
      display: flex;
      flex-direction: column;
      align-items: center;
      min-width: 0;
      font-size: 0.95rem;
      font-weight: 800;
      line-height: 1.1;
      color: rgb(var(--rgb-brand-700));
    }
    .product-card__qty[aria-busy='true'] { opacity: 0.55; }
    .product-card__qty-label { font-size: 0.6rem; font-weight: 600; color: rgb(var(--rgb-ink-500)); white-space: nowrap; }
    @keyframes pc-pop { from { transform: scale(0.96); opacity: 0.4; } to { transform: none; opacity: 1; } }
    @media (prefers-reduced-motion: reduce) {
      .product-card__stepper { animation: none; }
      .product-card__add:active, .product-card__step:active { transform: none; }
    }
  `,
})
export class UiProductCardComponent {
  readonly title = input.required<string>();
  readonly slug = input.required<string>();
  readonly imageUrl = input.required<string>();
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
