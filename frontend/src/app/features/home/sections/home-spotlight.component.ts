import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';
import { formatIwnCurrency } from '../../../core/utils/iwn-currency';

export interface HomeSpotlightDeal {
  title: string;
  slug: string;
  image: string;
  price: number;
  listPrice: number;
}

export interface HomePriceTile {
  label: string;
  params: Record<string, string>;
  image: string;
}

/** One large real deal next to "Shop by price". Either half can stand alone. */
@Component({
  selector: 'app-home-spotlight',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (deal() || tiles().length > 0) {
      <div class="sp" [class.sp--pair]="deal() && tiles().length > 0">
        @if (deal(); as d) {
          <section class="sp__deal" [attr.aria-label]="t('homeSpotlightTitle')">
            <div class="sp__copy">
              <h2 class="sp__tag"><span class="material-icons" aria-hidden="true">local_fire_department</span>{{ t('homeSpotlightTitle') }}</h2>
              <a class="sp__name display-title" [routerLink]="['/product', d.slug]">{{ d.title }}</a>
              <p class="sp__prices">
                <strong>{{ money(d.price) }}</strong>
                <s>{{ money(d.listPrice) }}</s>
              </p>
              <p class="sp__save">{{ saving() }}</p>
              <button type="button" class="sp__cta" [disabled]="busy()" (click)="add.emit()">
                <span class="material-icons" aria-hidden="true">add_shopping_cart</span>{{ addLabel() }}
              </button>
            </div>
            <a class="sp__photo" [routerLink]="['/product', d.slug]" tabindex="-1" aria-hidden="true">
              <img [src]="d.image" alt="" width="320" height="320" loading="lazy" />
              <span class="sp__off" dir="ltr">-{{ percent() }}%</span>
            </a>
          </section>
        }
        @if (tiles().length > 0) {
          <nav class="sp__prices-nav" [attr.aria-label]="t('homePriceTitle')">
            <h2 class="sp__heading display-title">
              <span class="sp__heading-icon" aria-hidden="true"><span class="material-icons">payments</span></span>{{ t('homePriceTitle') }}
            </h2>
            <div class="sp__tiles">
              @for (tile of tiles(); track tile.label) {
                <a class="sp__tile" routerLink="/shop" [queryParams]="tile.params">
                  <span class="sp__tile-label">{{ tile.label }}</span>
                  <img [src]="tile.image" alt="" width="96" height="96" loading="lazy" />
                </a>
              }
            </div>
          </nav>
        }
      </div>
    }
  `,
  styles: `
    :host { display: block; min-width: 0; }
    .sp { display: grid; gap: 1.35rem; }
    .sp__deal {
      display: grid; grid-template-columns: minmax(0, 1fr) 8.5rem; align-items: center; gap: 0.85rem; overflow: hidden; padding: 1.1rem; border-radius: 1.35rem;
      background: radial-gradient(70% 90% at 90% 0%, rgb(var(--rgb-sky-solid)) 0%, transparent 70%), rgb(8 72 60); color: #fff;
    }
    .sp__copy { min-width: 0; }
    .sp__tag { display: inline-flex; align-items: center; gap: 0.3rem; margin: 0; padding: 0.25rem 0.7rem; border-radius: 999px; background: rgb(var(--rgb-citrus-solid)); color: #fff; font-size: 0.8125rem; font-weight: 800; }
    .sp__tag .material-icons { font-size: 1.05rem; }
    .sp__name { display: -webkit-box; overflow: hidden; margin-top: 0.7rem; color: #fff; font-size: 1.125rem; font-weight: 800; line-height: 1.4; text-decoration: none; -webkit-box-orient: vertical; -webkit-line-clamp: 3; }
    .sp__name:hover { text-decoration: underline; }
    .sp__prices { display: flex; flex-wrap: wrap; align-items: baseline; gap: 0.15rem 0.6rem; margin: 0.5rem 0 0; }
    .sp__prices strong { font-size: 1.5rem; font-weight: 800; }
    .sp__prices s { color: rgb(255 255 255 / 0.8); font-size: 0.875rem; }
    .sp__save { margin: 0.2rem 0 0; color: rgb(var(--rgb-lime)); font-size: 0.875rem; font-weight: 700; }
    .sp__cta {
      display: inline-flex; align-items: center; justify-content: center; gap: 0.45rem; min-height: 2.75rem; margin-top: 0.9rem; padding: 0.5rem 1.15rem; border: 0; border-radius: 999px;
      background: rgb(var(--rgb-lime)); color: rgb(10 40 32); font: inherit; font-size: 0.9375rem; font-weight: 800; cursor: pointer;
    }
    .sp__cta:disabled { opacity: 0.6; cursor: wait; }
    .sp__cta .material-icons { font-size: 1.2rem; }
    .sp__cta:focus-visible, .sp__name:focus-visible { outline: 2px solid #fff; outline-offset: 3px; }
    /* The product photos have a white background, so the box stays white in dark mode too. */
    .sp__photo { position: relative; display: grid; place-items: center; width: 100%; aspect-ratio: 1; border-radius: 1.25rem; background: #fff; }
    .sp__photo img { width: 86%; height: 86%; object-fit: contain; }
    .sp__off { position: absolute; top: -0.5rem; inset-inline-end: -0.35rem; padding: 0.3rem 0.6rem; border-radius: 999px; background: rgb(var(--rgb-citrus-solid)); color: #fff; font-size: 0.9375rem; font-weight: 800; }
    .sp__prices-nav { display: flex; flex-direction: column; min-width: 0; }
    .sp__heading { display: flex; align-items: center; gap: 0.5rem; margin: 0 0 0.75rem; color: rgb(var(--rgb-ink-900)); font-size: 1.0625rem; font-weight: 800; line-height: 1.25; }
    .sp__heading-icon { display: grid; flex: none; place-items: center; width: 1.9rem; height: 1.9rem; border-radius: 0.65rem; background: var(--grad-brand); color: #fff; }
    .sp__heading-icon .material-icons { font-size: 1.1rem; }
    .sp__tiles { display: grid; flex: 1; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 0.65rem; }
    .sp__tile {
      display: flex; align-items: center; justify-content: space-between; gap: 0.4rem; min-height: 5.25rem; padding: 0.6rem 0.75rem; border-radius: 1.1rem;
      background: rgb(205 236 222); color: rgb(16 40 34); text-decoration: none; transition: transform 0.2s ease;
    }
    .sp__tile:nth-child(2) { background: rgb(255 226 206); }
    .sp__tile:nth-child(3) { background: rgb(208 236 242); }
    .sp__tile:nth-child(4) { background: rgb(226 219 252); }
    .sp__tile:focus-visible { outline: 2px solid rgb(var(--rgb-brand-500)); outline-offset: 2px; }
    .sp__tile-label { min-width: 0; font-size: 0.9375rem; font-weight: 800; line-height: 1.35; }
    .sp__tile img { flex: none; width: 3.5rem; height: 3.5rem; object-fit: contain; mix-blend-mode: multiply; }
    @media (hover: hover) { .sp__tile:hover { transform: translateY(-3px); } }
    @media (min-width: 640px) {
      .sp__deal { grid-template-columns: minmax(0, 1fr) 14rem; gap: 1.5rem; padding: 1.75rem; }
      .sp__name { font-size: 1.5rem; }
      .sp__prices strong { font-size: 2rem; }
      .sp__heading { font-size: 1.375rem; }
      .sp__heading-icon { width: 2.25rem; height: 2.25rem; }
      .sp__tile { padding: 0.75rem 1rem; }
      .sp__tile-label { font-size: 1.0625rem; }
      .sp__tile img { width: 5rem; height: 5rem; }
    }
    @media (min-width: 1024px) { .sp--pair { grid-template-columns: minmax(0, 1.3fr) minmax(0, 1fr); gap: 1.5rem; } }
    @media (prefers-reduced-motion: reduce) { .sp__tile { transition: none; } .sp__tile:hover { transform: none; } }
  `,
})
export class HomeSpotlightComponent {
  private readonly locale = inject(LocaleService);
  readonly deal = input<HomeSpotlightDeal | null>(null);
  readonly tiles = input<HomePriceTile[]>([]);
  readonly addLabel = input('');
  readonly busy = input(false);
  readonly add = output<void>();

  /** Rounded like the badge on the product cards. */
  protected readonly percent = computed(() => {
    const d = this.deal();
    return d ? Math.round(((d.listPrice - d.price) / d.listPrice) * 100) : 0;
  });
  protected readonly saving = computed(() => {
    const d = this.deal();
    return d ? this.t('qvYouSave').replace('{amount}', this.money(d.listPrice - d.price)) : '';
  });

  /** Read in the template, so the currency follows a language change straight away. */
  protected money(value: number): string {
    return formatIwnCurrency(value, this.locale);
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
