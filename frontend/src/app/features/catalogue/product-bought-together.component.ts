import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { catchError, concatMap, from, map, of, toArray } from 'rxjs';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { ProductListItem } from '../../core/models/catalogue.models';
import { CartService } from '../../core/services/cart.service';
import { CatalogueService } from '../../core/services/catalogue.service';
import { LocaleService } from '../../core/services/locale.service';
import { isVariableProduct } from '../../core/utils/product-quick-add';
import { UiPriceComponent } from '../../shared/ui';
import { UiToastService } from '../../shared/ui/ui-toast.service';

export interface BoughtTogetherMain {
  id: number;
  variantId: number | null;
  title: string;
  imageUrl: string;
  price: number;
  /** In stock and, for variable products, an option is chosen. */
  addable: boolean;
}

/**
 * "Frequently bought together": this product plus the items most often ordered
 * with it (real orders). Tick/untick items, see the total, add them all at once.
 * Items that need an option choice (variable products) link to their page instead.
 */
@Component({
  selector: 'app-product-bought-together',
  standalone: true,
  imports: [RouterLink, UiPriceComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (items().length > 0) {
      <section class="fbt ui-card" [attr.aria-label]="t('fbtTitle')">
        <h2 class="fbt__title display-title">
          <span class="fbt__icon" aria-hidden="true"><span class="material-icons">add_shopping_cart</span></span>
          {{ t('fbtTitle') }}
        </h2>

        <div class="fbt__row">
          <ul class="fbt__items">
            <li class="fbt__item is-main">
              <label class="fbt__pick">
                <input type="checkbox" checked disabled />
                <span class="fbt__img"><img [src]="main().imageUrl" alt="" width="96" height="96" loading="lazy" /></span>
              </label>
              <span class="fbt__name"><span class="fbt__tag">{{ t('fbtThisItem') }}</span>{{ main().title }}</span>
              <ui-price class="fbt__price" [price]="main().price" />
            </li>
            @for (item of items(); track item.id) {
              <li class="fbt__plus" aria-hidden="true"><span class="material-icons">add</span></li>
              <li class="fbt__item" [class.is-off]="!isPicked(item)">
                @if (needsChoice(item)) {
                  <a class="fbt__pick" [routerLink]="['/product', item.slug]">
                    <span class="fbt__img"><img [src]="catalogue.resolveImageUrl(item.imageUrl, 96)" alt="" width="96" height="96" loading="lazy" /></span>
                  </a>
                } @else {
                  <label class="fbt__pick">
                    <input type="checkbox" [checked]="isPicked(item)" (change)="toggle(item)" [attr.aria-label]="name(item)" />
                    <span class="fbt__img"><img [src]="catalogue.resolveImageUrl(item.imageUrl, 96)" alt="" width="96" height="96" loading="lazy" /></span>
                  </label>
                }
                <a class="fbt__name" [routerLink]="['/product', item.slug]">{{ name(item) }}</a>
                <ui-price class="fbt__price" [price]="item.price" [listPrice]="item.listPrice" />
              </li>
            }
          </ul>

          <div class="fbt__sum">
            <span class="fbt__sum-label">{{ t('fbtTotal').replace('{n}', '' + pickedCount()) }}</span>
            <ui-price class="fbt__sum-price" [price]="total()" />
            <button type="button" class="ui-btn-primary fbt__btn" [disabled]="busy() || !main().addable" (click)="addAll()">
              <span class="material-icons" aria-hidden="true">shopping_bag</span>{{ t('fbtAddAll').replace('{n}', '' + pickedCount()) }}
            </button>
            @if (!main().addable) {
              <p class="fbt__hint">{{ t('fbtChooseFirst') }}</p>
            }
          </div>
        </div>
      </section>
    }
  `,
  styles: `
    :host { display: block; }
    .fbt { padding: 1.1rem; }
    .fbt__title { display: flex; align-items: center; gap: 0.5rem; margin: 0 0 0.9rem; font-size: 1.05rem; font-weight: 800; color: rgb(var(--rgb-ink-900)); }
    .fbt__icon {
      display: grid; place-items: center; width: 2rem; height: 2rem; border-radius: 0.7rem;
      background: linear-gradient(135deg, rgb(var(--rgb-violet-solid)), rgb(var(--rgb-berry-solid))); color: #fff;
    }
    .fbt__icon .material-icons { font-size: 1.1rem; }
    .fbt__row { display: flex; flex-direction: column; gap: 1rem; }
    .fbt__items { display: flex; align-items: stretch; gap: 0.35rem; margin: 0; padding: 0 0 0.25rem; list-style: none; overflow-x: auto; scrollbar-width: none; }
    .fbt__items::-webkit-scrollbar { display: none; }
    .fbt__item { display: flex; flex: 0 0 8.25rem; flex-direction: column; gap: 0.35rem; min-width: 0; transition: opacity 0.2s ease; }
    .fbt__item.is-off { opacity: 0.45; }
    .fbt__plus { display: grid; place-items: center; flex: none; align-self: center; margin-top: -2.5rem; color: rgb(var(--rgb-ink-400)); }
    .fbt__pick { position: relative; display: block; cursor: pointer; }
    .fbt__pick input {
      position: absolute; top: 0.4rem; inset-inline-start: 0.4rem; z-index: 1; width: 1.15rem; height: 1.15rem;
      accent-color: rgb(var(--rgb-brand-600)); cursor: pointer;
    }
    .fbt__img {
      display: grid; place-items: center; aspect-ratio: 1; overflow: hidden; border-radius: 0.9rem;
      background: rgb(var(--rgb-ink-100) / 0.6); border: 1px solid rgb(var(--rgb-ink-200) / 0.7);
    }
    .is-main .fbt__img { border-color: rgb(var(--rgb-brand-500) / 0.5); box-shadow: 0 0 0 2px rgb(var(--rgb-brand-500) / 0.15); }
    .fbt__img img { width: 100%; height: 100%; object-fit: contain; padding: 0.4rem; }
    .fbt__name {
      font-size: 0.75rem; font-weight: 600; line-height: 1.35; color: rgb(var(--rgb-ink-800)); text-decoration: none;
      display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden;
    }
    a.fbt__name:hover { color: rgb(var(--rgb-brand-700)); }
    .fbt__tag { display: block; color: rgb(var(--rgb-brand-700)); font-size: 0.68rem; font-weight: 800; }
    .fbt__price { font-size: 0.85rem; }
    .fbt__sum {
      display: flex; flex-direction: column; align-items: flex-start; gap: 0.35rem; padding: 0.9rem 1rem; border-radius: 1rem;
      background: linear-gradient(135deg, rgb(var(--rgb-violet-soft)), rgb(var(--rgb-sky-soft)));
    }
    .fbt__sum-label { font-size: 0.78rem; font-weight: 700; color: rgb(var(--rgb-ink-600)); }
    .fbt__sum-price { font-size: 1.25rem; }
    .fbt__btn { display: inline-flex; align-items: center; justify-content: center; gap: 0.35rem; width: 100%; margin-top: 0.25rem; }
    .fbt__btn .material-icons { font-size: 18px; }
    .fbt__hint { margin: 0; font-size: 0.72rem; color: rgb(var(--rgb-ink-600)); }
    @media (min-width: 1024px) {
      .fbt { padding: 1.4rem 1.5rem; }
      .fbt__row { flex-direction: row; align-items: center; justify-content: space-between; }
      .fbt__item { flex-basis: 9rem; }
      .fbt__sum { flex: 0 0 15rem; }
    }
    @media (prefers-reduced-motion: reduce) { .fbt__item { transition: none; } }
  `,
})
export class ProductBoughtTogetherComponent {
  private readonly locale = inject(LocaleService);
  private readonly cart = inject(CartService);
  private readonly toast = inject(UiToastService);
  protected readonly catalogue = inject(CatalogueService);

  readonly main = input.required<BoughtTogetherMain>();
  readonly items = input<ProductListItem[]>([]);

  /** Ids the shopper unticked (everything addable starts ticked). */
  private readonly unpicked = signal<ReadonlySet<number>>(new Set());
  readonly busy = signal(false);

  readonly picked = computed(() => this.items().filter((i) => !this.needsChoice(i) && !this.unpicked().has(i.id)));
  readonly pickedCount = computed(() => 1 + this.picked().length);
  readonly total = computed(() => this.main().price + this.picked().reduce((sum, i) => sum + i.price, 0));

  needsChoice(item: ProductListItem): boolean {
    return isVariableProduct(item.productType) && !item.displayVariantId;
  }

  isPicked(item: ProductListItem): boolean {
    return !this.needsChoice(item) && !this.unpicked().has(item.id);
  }

  toggle(item: ProductListItem): void {
    this.unpicked.update((set) => {
      const next = new Set(set);
      if (next.has(item.id)) next.delete(item.id);
      else next.add(item.id);
      return next;
    });
  }

  name(item: ProductListItem): string {
    return this.locale.pick(item.title, item.titleAr || item.title);
  }

  /** Ids already put in the cart by a try that did not get everything in. */
  private readonly inCart = new Set<number>();
  private forProduct = 0;

  addAll(): void {
    const main = this.main();
    if (!main.addable || this.busy()) return;
    if (this.forProduct !== main.id) {
      this.forProduct = main.id;
      this.inCart.clear();
    }
    const lines = [
      { id: main.id, name: main.title, variantId: main.variantId },
      ...this.picked().map((item) => ({ id: item.id, name: this.name(item), variantId: item.displayVariantId })),
    ];
    // After a partly failed try, only what is missing is sent again.
    const waiting = lines.filter((line) => !this.inCart.has(line.id));
    this.busy.set(true);
    // One request at a time: the cart is one server document.
    from(waiting)
      .pipe(
        concatMap((line, index) => {
          const everything = index === waiting.length - 1 && waiting.slice(0, index).every((l) => this.inCart.has(l.id));
          return this.cart
            .addItem(
              { productId: line.id, quantity: 1, productVariantId: line.variantId ?? undefined },
              everything ? { successMessage: this.t('fbtAdded').replace('{n}', String(waiting.length)) } : { silent: true },
            )
            .pipe(
              map(() => {
                this.inCart.add(line.id);
                return null;
              }),
              catchError((error: unknown) => of({ line, error })),
            );
        }),
        toArray(),
      )
      .subscribe((results) => {
        this.busy.set(false);
        const failures = results.filter((result) => result !== null);
        if (failures.length === 0) this.inCart.clear();
        else if (failures.length === waiting.length) this.cart.announceAddFailed(failures[0].error);
        else this.announcePartly(failures.map((failure) => failure.line.name));
      });
  }

  private announcePartly(missed: string[]): void {
    this.toast.warning(this.t('fbtPartly').replace('{names}', missed.join(this.locale.pick(', ', '، '))), {
      duration: 10000,
      actionLabel: this.t('viewCart'),
      action: () => this.cart.openDrawer(),
    });
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
