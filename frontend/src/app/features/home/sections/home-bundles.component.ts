import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { ComboOfferSummary } from '../../../core/models/combo-offer.models';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { CatalogueService } from '../../../core/services/catalogue.service';
import { LocaleService } from '../../../core/services/locale.service';

/**
 * Live combo offers as compact horizontal cards: picture, name, item count,
 * combo price against the real original price, and the saving.
 * Hidden when no combo is live.
 */
@Component({
  selector: 'app-home-bundles',
  standalone: true,
  imports: [RouterLink, IwnCurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (combos().length > 0) {
      <section class="bd" [attr.aria-label]="t('homeBundlesTitle')">
        <div class="bd__head">
          <h2 class="bd__title display-title">
            <span class="bd__icon" aria-hidden="true"><span class="material-icons">redeem</span></span>
            {{ t('homeBundlesTitle') }}
          </h2>
          <a class="bd__all" routerLink="/combos">
            {{ t('viewAll') }}<span class="material-icons rtl:-scale-x-100" aria-hidden="true">chevron_right</span>
          </a>
        </div>
        <ul class="bd__row">
          @for (combo of combos(); track combo.id) {
            <li class="bd__item">
              <a class="bc" [routerLink]="['/combos', combo.id]">
                <span class="bc__media">
                  @if (combo.imageUrl) {
                    <img [src]="catalogue.resolveImageUrl(combo.imageUrl, 160)" alt="" width="160" height="160" loading="lazy" />
                  } @else {
                    <span class="material-icons" aria-hidden="true">inventory_2</span>
                  }
                  @if (combo.savingsPercent >= 1) {
                    <span class="bc__save">{{ t('homeHeroSave').replace('{n}', '' + round(combo.savingsPercent)) }}</span>
                  }
                </span>
                <span class="bc__body">
                  <span class="bc__name">{{ name(combo) }}</span>
                  @if (combo.productCount > 1) {
                    <span class="bc__count"><span class="material-icons" aria-hidden="true">layers</span>{{ t('homeBundleItems').replace('{n}', '' + combo.productCount) }}</span>
                  }
                  <span class="bc__prices">
                    <span class="bc__price">{{ combo.comboPrice | iwnCurrency }}</span>
                    @if (combo.originalPrice > combo.comboPrice) {
                      <s class="bc__was">{{ combo.originalPrice | iwnCurrency }}</s>
                    }
                  </span>
                  <span class="bc__cta">{{ t('viewCombo') }}<span class="material-icons rtl:-scale-x-100" aria-hidden="true">arrow_forward</span></span>
                </span>
              </a>
            </li>
          }
        </ul>
      </section>
    }
  `,
  styles: `
    :host { display: block; min-width: 0; }
    .bd__head { display: flex; align-items: center; justify-content: space-between; gap: 1rem; margin-bottom: 0.65rem; }
    .bd__title { display: flex; align-items: center; gap: 0.5rem; margin: 0; font-size: 1.0625rem; font-weight: 800; line-height: 1.25; color: rgb(var(--rgb-ink-900)); }
    .bd__icon {
      display: grid; place-items: center; flex: none; width: 1.9rem; height: 1.9rem; border-radius: 0.65rem;
      background: linear-gradient(135deg, rgb(var(--rgb-violet-solid)), rgb(var(--rgb-berry-solid))); color: #fff;
    }
    .bd__icon .material-icons { font-size: 1.1rem; }
    .bd__all {
      display: inline-flex; align-items: center; flex: none; min-height: 2rem; padding: 0.2rem 0.4rem 0.2rem 0.8rem;
      border-radius: 999px; background: rgb(var(--rgb-violet) / 0.1); color: rgb(var(--rgb-violet-fg));
      font-size: 0.8rem; font-weight: 700; text-decoration: none; white-space: nowrap;
    }
    :host-context([dir='rtl']) .bd__all { padding: 0.2rem 0.8rem 0.2rem 0.4rem; }
    .bd__all .material-icons { font-size: 18px; }

    .bd__row {
      display: flex; gap: 0.75rem; margin: 0; padding: 0.15rem 0.1rem 0.5rem; list-style: none;
      overflow-x: auto; overscroll-behavior-x: contain; scroll-snap-type: x mandatory; scrollbar-width: none;
    }
    .bd__row::-webkit-scrollbar { display: none; }
    .bd__item { flex: 0 0 86%; scroll-snap-align: start; }
    @media (min-width: 640px) { .bd__item { flex-basis: 48%; } }
    @media (min-width: 1024px) {
      .bd__row { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); overflow: visible; }
    }

    .bc {
      display: flex; gap: 0.75rem; height: 100%; padding: 0.6rem; border-radius: 1.1rem;
      background: linear-gradient(135deg, rgb(var(--rgb-violet-soft)) 0%, rgb(var(--rgb-surface-raised)) 65%);
      border: 1px solid rgb(var(--rgb-violet) / 0.16);
      color: rgb(var(--rgb-ink-900)); text-decoration: none;
      transition: transform 0.2s ease, box-shadow 0.2s ease;
    }
    @media (hover: hover) {
      .bc:hover { transform: translateY(-2px); box-shadow: 0 16px 28px -20px rgb(var(--rgb-violet) / 0.8); }
    }
    .bc:active { transform: scale(0.98); }
    .bc__media {
      position: relative; display: grid; place-items: center; flex: none; width: 6.5rem; aspect-ratio: 1;
      border-radius: 0.85rem; background: #fff; overflow: hidden;
    }
    .bc__media img { width: 100%; height: 100%; object-fit: contain; padding: 0.35rem; }
    .bc__media .material-icons { font-size: 2.25rem; color: rgb(var(--rgb-violet-solid)); }
    .bc__save {
      position: absolute; inset-inline-start: 0.3rem; top: 0.3rem; padding: 0.1rem 0.4rem; border-radius: 0.4rem;
      background: rgb(var(--rgb-berry-solid)); color: #fff; font-size: 0.65rem; font-weight: 800; white-space: nowrap;
    }
    .bc__body { display: flex; flex-direction: column; gap: 0.3rem; min-width: 0; flex: 1; padding-block: 0.15rem; }
    .bc__name {
      font-size: 0.875rem; font-weight: 700; line-height: 1.3;
      display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden;
    }
    .bc__count { display: inline-flex; align-items: center; gap: 0.2rem; font-size: 0.72rem; font-weight: 600; color: rgb(var(--rgb-violet-fg)); }
    .bc__count .material-icons { font-size: 14px; }
    .bc__prices { display: flex; flex-wrap: wrap; align-items: baseline; gap: 0.1rem 0.4rem; margin-top: auto; }
    .bc__price { font-size: 1rem; font-weight: 800; color: rgb(var(--rgb-ink-900)); }
    .bc__was { font-size: 0.75rem; color: rgb(var(--rgb-ink-500)); }
    .bc__cta { display: inline-flex; align-items: center; gap: 0.2rem; font-size: 0.75rem; font-weight: 800; color: rgb(var(--rgb-violet-fg)); }
    .bc__cta .material-icons { font-size: 15px; }
    @media (min-width: 640px) { .bd__title { font-size: 1.375rem; } }
    @media (prefers-reduced-motion: reduce) { .bc { transition: none; } .bc:hover, .bc:active { transform: none; } }
  `,
})
export class HomeBundlesComponent {
  readonly catalogue = inject(CatalogueService);
  private readonly locale = inject(LocaleService);

  readonly combos = input<ComboOfferSummary[]>([]);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  name(combo: ComboOfferSummary): string {
    return this.locale.pick(combo.name, combo.nameAr || combo.name);
  }

  round(n: number): number {
    return Math.round(n);
  }
}
