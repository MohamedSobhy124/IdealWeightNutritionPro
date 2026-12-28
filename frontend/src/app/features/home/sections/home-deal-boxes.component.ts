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
  /** Price before the discount; 0 without one. */
  was: number;
  /** Whole %, 0 without a discount. */
  discount: number;
}

export interface HomeDealBox {
  id: string;
  title: string;
  tone: 'green' | 'mint' | 'yellow';
  params: Record<string, string>;
  items: HomeDealBoxItem[];
}

/** Coloured boxes of four products with photo, name and price: one per department, and one with everything under a price. */
@Component({
  selector: 'app-home-deal-boxes',
  standalone: true,
  imports: [RouterLink, IwnCurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (boxes().length > 0) {
      <div class="db">
        @for (box of boxes(); track box.id) {
          <section class="db__box" [attr.data-tone]="box.tone" [attr.aria-label]="box.title">
            <a class="db__head" routerLink="/shop" [queryParams]="box.params" [attr.aria-label]="t('viewAll') + ': ' + box.title">
              <h2>{{ box.title }}</h2>
              <span class="db__all">{{ t('viewAll') }}<span class="material-icons rtl:-scale-x-100" aria-hidden="true">chevron_right</span></span>
            </a>
            <div class="db__grid">
              @for (p of box.items; track p.slug) {
                <a class="db__tile" [routerLink]="['/product', p.slug]">
                  <span class="db__photo">
                    @if (p.discount > 0) {
                      <span class="db__off" dir="ltr">-{{ p.discount }}%</span>
                    }
                    <img [src]="p.image" alt="" width="240" height="240" loading="lazy" />
                  </span>
                  <span class="db__name">{{ p.title }}</span>
                  <span class="db__prices">
                    <span class="db__price" [class.is-sale]="p.discount > 0">{{ p.price | iwnCurrency }}</span>
                    @if (p.was > p.price) {
                      <s class="db__was">{{ p.was | iwnCurrency }}</s>
                    }
                  </span>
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
      display: grid; grid-auto-flow: column; grid-auto-columns: min(23rem, 90%); gap: 0.75rem; overflow-x: auto;
      overscroll-behavior-x: contain; scroll-snap-type: x mandatory; scrollbar-width: none;
    }
    .db::-webkit-scrollbar { display: none; }
    /* The tiles stay white and the texts on them dark, also in dark mode: product photos are white. */
    .db__box { display: flex; flex-direction: column; padding: 0.75rem; border-radius: 1rem; scroll-snap-align: start; }
    .db__box[data-tone='green'] { background: rgb(var(--rgb-brand-solid)); color: #fff; }
    .db__box[data-tone='mint'] { background: rgb(190 226 207); color: rgb(var(--rgb-deal-fg)); }
    .db__box[data-tone='yellow'] { background: rgb(var(--rgb-deal)); color: rgb(var(--rgb-deal-fg)); }
    .db__head { display: flex; align-items: center; justify-content: space-between; gap: 0.75rem; min-height: 2.75rem; padding-inline-start: 0.25rem; color: inherit; text-decoration: none; }
    .db__head h2 { overflow: hidden; margin: 0; color: inherit; font-size: 1.25rem; font-weight: 800; line-height: 1.35; text-overflow: ellipsis; white-space: nowrap; }
    .db__all {
      display: inline-flex; flex: none; align-items: center; padding: 0.3rem 0.5rem 0.3rem 0.8rem; border-radius: 999px;
      background: #fff; color: rgb(var(--rgb-deal-fg)); font-size: 0.8125rem; font-weight: 700; white-space: nowrap;
    }
    :host-context([dir='rtl']) .db__all { padding: 0.3rem 0.8rem 0.3rem 0.5rem; }
    .db__all .material-icons { font-size: 1.1rem; }
    .db__box[data-tone='green'] .db__all { background: rgb(var(--rgb-deal)); }
    .db__grid { display: grid; flex: 1; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 0.5rem; margin-top: 0.6rem; }
    .db__tile {
      display: flex; flex-direction: column; gap: 0.4rem; min-width: 0; padding: 0.5rem; border-radius: 0.75rem;
      background: #fff; color: rgb(var(--rgb-deal-fg)); text-decoration: none; transition: box-shadow 0.2s ease, transform 0.2s ease;
    }
    .db__photo { position: relative; display: block; overflow: hidden; height: 7.5rem; }
    .db__photo img { display: block; width: 100%; height: 100%; object-fit: contain; transition: transform 0.3s ease; }
    .db__name { display: -webkit-box; overflow: hidden; min-height: 2.7em; font-size: 0.875rem; font-weight: 600; line-height: 1.35; -webkit-box-orient: vertical; -webkit-line-clamp: 2; }
    .db__prices { display: flex; flex-wrap: wrap; align-items: baseline; gap: 0 0.4rem; margin-top: auto; white-space: nowrap; }
    .db__price { font-size: 1.0625rem; font-weight: 800; font-variant-numeric: tabular-nums; }
    .db__price.is-sale { color: rgb(var(--rgb-deal-red-solid)); }
    .db__was { color: rgb(90 102 96); font-size: 0.78rem; }
    .db__off {
      position: absolute; top: 0; inset-inline-start: 0; z-index: 1; padding: 0.1rem 0.45rem; border-radius: 0.45rem;
      background: rgb(var(--rgb-deal-red-solid)); color: #fff; font-size: 0.78rem; font-weight: 800;
    }
    .db__tile:focus-visible, .db__head:focus-visible { outline: 2px solid currentColor; outline-offset: -2px; border-radius: 0.75rem; }
    @media (hover: hover) {
      .db__tile:hover { box-shadow: 0 8px 20px -8px rgb(4 40 33 / 0.45); }
      .db__tile:hover .db__name, .db__head:hover h2 { text-decoration: underline; text-underline-offset: 3px; }
    }
    @media (hover: hover) and (prefers-reduced-motion: no-preference) {
      .db__tile:hover { transform: translateY(-2px); }
      .db__tile:hover img { transform: scale(1.05); }
    }
    @media (max-width: 359.98px) {
      .db__box { padding: 0.6rem; }
      .db__head { gap: 0.4rem; }
      .db__head h2 { font-size: 1.05rem; }
    }
    @media (min-width: 640px) {
      .db { grid-auto-columns: calc((100% - 0.75rem) / 2.08); }
    }
    @media (min-width: 1024px) {
      .db { grid-auto-flow: row; grid-template-columns: repeat(auto-fit, minmax(18rem, 1fr)); overflow: visible; }
      .db__box { padding: 1rem; }
      .db__head h2 { font-size: 1.4rem; }
      .db__photo { height: 9rem; }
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
