import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { LocaleService } from '../../../core/services/locale.service';

export interface HomeDealBoxItem {
  slug: string;
  title: string;
  image: string;
  price: number;
  /** Whole %, 0 without a discount. */
  discount: number;
}

export interface HomeDealBox {
  id: string;
  title: string;
  params: Record<string, string>;
  items: HomeDealBoxItem[];
}

/** Boxes of four small product tiles: one per department, and one with everything under a price. */
@Component({
  selector: 'app-home-deal-boxes',
  standalone: true,
  imports: [RouterLink, IwnCurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (boxes().length > 0) {
      <div class="db">
        @for (box of boxes(); track box.id) {
          <section class="db__box" [attr.aria-label]="box.title">
            <a class="db__head" routerLink="/shop" [queryParams]="box.params" [attr.aria-label]="t('viewAll') + ': ' + box.title">
              <h2>{{ box.title }}</h2>
              <span class="material-icons rtl:-scale-x-100" aria-hidden="true">chevron_right</span>
            </a>
            <div class="db__grid">
              @for (p of box.items; track p.slug) {
                <a class="db__tile" [routerLink]="['/product', p.slug]">
                  @if (p.discount > 0) {
                    <span class="db__off" dir="ltr">-{{ p.discount }}%</span>
                  }
                  <img [src]="p.image" [alt]="p.title" width="96" height="96" loading="lazy" />
                  <span class="db__price" [class.is-sale]="p.discount > 0">{{ p.price | iwnCurrency }}</span>
                </a>
              }
            </div>
          </section>
        }
      </div>
    }
  `,
  styles: `
    :host { display: block; min-width: 0; }
    .db {
      display: grid; grid-auto-flow: column; grid-auto-columns: min(15rem, 66%); gap: 0.625rem; overflow-x: auto;
      overscroll-behavior-x: contain; scroll-snap-type: x mandatory; scrollbar-width: none;
    }
    .db::-webkit-scrollbar { display: none; }
    /* Always light, also in dark mode: the photos in it are white. */
    .db__box { padding: 0.6rem; border-radius: 0.75rem; background: rgb(var(--rgb-photo)); scroll-snap-align: start; }
    .db__head { display: flex; align-items: center; justify-content: space-between; gap: 0.5rem; min-height: 2.75rem; padding-inline: 0.25rem 0; color: rgb(var(--rgb-deal-fg)); text-decoration: none; }
    .db__head h2 { overflow: hidden; margin: 0; color: inherit; font-size: 1rem; font-weight: 800; text-overflow: ellipsis; white-space: nowrap; }
    .db__head .material-icons { display: grid; place-items: center; flex: none; width: 2.25rem; height: 2.25rem; border-radius: 999px; background: #fff; font-size: 1.25rem; }
    .db__grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 0.4rem; margin-top: 0.4rem; }
    .db__tile {
      position: relative; display: flex; flex-direction: column; align-items: center; gap: 0.25rem; overflow: hidden; padding: 0.5rem 0.25rem 0.4rem;
      border-radius: 0.6rem; background: #fff; color: rgb(var(--rgb-deal-fg)); text-decoration: none;
    }
    .db__tile img { width: auto; max-width: 100%; height: 4.25rem; object-fit: contain; }
    .db__price { font-size: 0.875rem; font-weight: 800; font-variant-numeric: tabular-nums; white-space: nowrap; }
    .db__price.is-sale { color: rgb(var(--rgb-deal-red-solid)); }
    .db__off {
      position: absolute; top: 0; inset-inline-start: 0; padding: 0.05rem 0.35rem; border-end-end-radius: 0.45rem;
      background: rgb(var(--rgb-deal-red-solid)); color: #fff; font-size: 0.72rem; font-weight: 800;
    }
    .db__tile:hover .db__price { text-decoration: underline; }
    .db__tile:focus-visible, .db__head:focus-visible { outline: 2px solid rgb(var(--rgb-brand-solid)); outline-offset: -2px; border-radius: 0.6rem; }
    @media (min-width: 1024px) {
      .db { grid-auto-flow: row; grid-template-columns: repeat(auto-fit, minmax(14rem, 1fr)); overflow: visible; }
      .db__head h2 { font-size: 1.1rem; }
      .db__tile img { height: 5.5rem; }
    }
  `,
})
export class HomeDealBoxesComponent {
  private readonly locale = inject(LocaleService);
  readonly boxes = input<HomeDealBox[]>([]);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
