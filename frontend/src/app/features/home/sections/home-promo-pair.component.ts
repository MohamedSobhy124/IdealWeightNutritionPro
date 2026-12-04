import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';
import { FlashSaleCountdownComponent } from '../../promotions/flash-sale-countdown.component';
import { HomeHeroPromo } from '../home-hero.component';

/**
 * Large promo banners built only from live promotions (the first active flash
 * sale and combo). With none live, a single neutral "shop all offers" banner
 * links to /offers without claiming any discount.
 */
@Component({
  selector: 'app-home-promo-pair',
  standalone: true,
  imports: [RouterLink, FlashSaleCountdownComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="pp" [class.pp--single]="promos().length < 2">
      @for (promo of promos(); track promo.kind) {
        <a class="pp__card group" [attr.data-kind]="promo.kind" [routerLink]="promo.link">
          @if (promo.image) {
            <img class="pp__img" [src]="promo.image" alt="" loading="lazy" width="800" height="450" />
          }
          <span class="pp__scrim" aria-hidden="true"></span>
          <span class="pp__body">
            <span class="pp__tag">
              @if (promo.kind === 'flash') {
                <span class="material-icons !text-[15px]" aria-hidden="true">bolt</span>{{ t('flashSaleBadge') }}
              } @else {
                <span class="material-icons !text-[15px]" aria-hidden="true">redeem</span>
                {{ promo.savings ? t('homeHeroSave').replace('{n}', '' + promo.savings) : t('homeHeroComboBadge') }}
              }
            </span>
            <span class="pp__title display-title">{{ promo.title }}</span>
            @if (promo.endDate) {
              <span class="pp__meta">{{ t('saleEndsIn') }} <app-flash-sale-countdown [endDate]="promo.endDate" /></span>
            }
            <span class="pp__cta">{{ t('shopNow') }}<span class="material-icons !text-[18px] rtl:-scale-x-100" aria-hidden="true">arrow_forward</span></span>
          </span>
        </a>
      } @empty {
        <a class="pp__card pp__card--fallback group" routerLink="/offers">
          <span class="pp__body">
            <span class="pp__tag"><span class="material-icons !text-[15px]" aria-hidden="true">local_offer</span>{{ t('navOffers') }}</span>
            <span class="pp__title display-title">{{ t('megaOffersTitle') }}</span>
            <span class="pp__meta">{{ t('megaOffersLead') }}</span>
            <span class="pp__cta">{{ t('megaSeeOffers') }}<span class="material-icons !text-[18px] rtl:-scale-x-100" aria-hidden="true">arrow_forward</span></span>
          </span>
        </a>
      }
    </div>
  `,
  styles: `
    :host { display: block; }
    .pp { display: grid; gap: 1rem; }
    @media (min-width: 768px) { .pp:not(.pp--single) { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
    .pp__card {
      position: relative;
      isolation: isolate;
      display: flex;
      min-height: 15rem;
      overflow: hidden;
      border-radius: 1.75rem;
      color: #fff;
      text-decoration: none;
      background:
        radial-gradient(70% 90% at 100% 0%, rgb(var(--rgb-lime) / 0.18), transparent 70%),
        linear-gradient(150deg, rgb(var(--rgb-night-2)), rgb(var(--rgb-night)));
    }
    .pp__card[data-kind='flash'] {
      background:
        radial-gradient(70% 90% at 100% 0%, rgb(var(--rgb-citrus) / 0.35), transparent 70%),
        linear-gradient(150deg, rgb(var(--rgb-night-2)), rgb(var(--rgb-night)));
    }
    .pp__img {
      position: absolute;
      inset: 0;
      z-index: -2;
      height: 100%;
      width: 100%;
      object-fit: cover;
      transition: transform 0.7s var(--ease-out);
    }
    .pp__card:hover .pp__img { transform: scale(1.05); }
    .pp__scrim {
      position: absolute;
      inset: 0;
      z-index: -1;
      background: linear-gradient(0deg, rgb(var(--rgb-night) / 0.9), rgb(var(--rgb-night) / 0.25) 70%);
    }
    .pp__body { display: flex; flex-direction: column; justify-content: flex-end; gap: 0.4rem; padding: 1.5rem; }
    @media (min-width: 1024px) { .pp__body { padding: 2rem; } .pp--single .pp__body { max-width: 36rem; } }
    .pp__tag {
      display: inline-flex;
      align-self: flex-start;
      align-items: center;
      gap: 0.25rem;
      border-radius: 999px;
      background: rgb(var(--rgb-lime));
      color: rgb(var(--rgb-lime-fg));
      padding: 0.25rem 0.65rem;
      font-size: 0.72rem;
      font-weight: 800;
    }
    .pp__title { font-size: var(--font-display-sm); line-height: 1.15; color: #fff; }
    .pp__meta { font-size: 0.85rem; color: rgb(var(--rgb-night-fg) / 0.8); }
    .pp__cta { display: inline-flex; align-items: center; gap: 0.3rem; margin-top: 0.4rem; font-size: 0.9rem; font-weight: 800; color: rgb(var(--rgb-lime)); }
  `,
})
export class HomePromoPairComponent {
  private readonly locale = inject(LocaleService);
  readonly promos = input<HomeHeroPromo[]>([]);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
