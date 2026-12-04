import { ChangeDetectionStrategy, Component, inject, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../core/i18n/ui-text';
import { Category } from '../core/models/catalogue.models';
import { LocaleService } from '../core/services/locale.service';
import { StorefrontNavService } from '../core/services/storefront-nav.service';
import { categoryIcon } from '../core/utils/category-icon';

/**
 * Desktop "Shop all" mega menu: real categories (image or icon), discovery
 * links to existing routes / sort orders, real brands, and an offers tile.
 */
@Component({
  selector: 'app-mega-menu',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="mega container grid grid-cols-12 gap-8 py-7" (click)="onClick($event)">
      <section class="col-span-6" [attr.aria-label]="t('megaShopByCategory')">
        <p class="mega__heading">{{ t('megaShopByCategory') }}</p>
        <ul class="m-0 grid list-none grid-cols-2 gap-2.5 p-0">
          @for (c of nav.categories(); track c.id) {
            <li>
              <a class="mega__cat group" routerLink="/shop" [queryParams]="{ categoryId: c.id }">
                <span class="mega__cat-media">
                  @if (c.imageUrl) {
                    <img [src]="nav.imageUrl(c.imageUrl)" alt="" width="56" height="56" loading="lazy" class="h-full w-full object-cover" />
                  } @else {
                    <span class="material-icons !text-[24px]" aria-hidden="true">{{ icon(c) }}</span>
                  }
                </span>
                <span class="min-w-0 flex-1 truncate font-semibold">{{ name(c) }}</span>
                <span class="material-icons mega__chev !text-[18px] rtl:-scale-x-100" aria-hidden="true">chevron_right</span>
              </a>
            </li>
          }
          <li>
            <a class="mega__cat mega__cat--all group" routerLink="/shop">
              <span class="mega__cat-media"><span class="material-icons !text-[24px]" aria-hidden="true">grid_view</span></span>
              <span class="min-w-0 flex-1 truncate font-semibold">{{ t('megaAllProducts') }}</span>
              <span class="material-icons mega__chev !text-[18px] rtl:-scale-x-100" aria-hidden="true">arrow_forward</span>
            </a>
          </li>
        </ul>
      </section>

      <section class="col-span-3 grid content-start gap-6">
        <div>
          <p class="mega__heading">{{ t('megaDiscover') }}</p>
          <ul class="m-0 grid list-none gap-0.5 p-0">
            <li><a class="mega__link" routerLink="/shop" [queryParams]="{ sortBy: 'trending' }"><span class="material-icons" aria-hidden="true">trending_up</span>{{ t('bestSellers') }}</a></li>
            <li><a class="mega__link" routerLink="/shop" [queryParams]="{ sortBy: 'new' }"><span class="material-icons" aria-hidden="true">new_releases</span>{{ t('newArrivals') }}</a></li>
            <li><a class="mega__link" routerLink="/flash-sales"><span class="material-icons" aria-hidden="true">bolt</span>{{ t('flashSales') }}</a></li>
            <li><a class="mega__link" routerLink="/combos"><span class="material-icons" aria-hidden="true">redeem</span>{{ t('combos') }}</a></li>
          </ul>
        </div>
        @if (nav.brands().length) {
          <div>
            <p class="mega__heading">{{ t('megaShopByBrand') }}</p>
            <ul class="m-0 flex list-none flex-wrap gap-1.5 p-0">
              @for (b of nav.brands(); track b.id) {
                <li><a class="mega__brand" routerLink="/shop" [queryParams]="{ brandId: b.id }">{{ locale.pick(b.name, b.nameAr || b.name) }}</a></li>
              }
            </ul>
          </div>
        }
      </section>

      <a class="mega__promo group col-span-3" routerLink="/offers">
        <span class="mega__promo-tag"><span class="material-icons !text-[14px]" aria-hidden="true">local_offer</span>{{ t('navOffers') }}</span>
        <span class="display-title mt-auto block text-2xl text-white">{{ t('megaOffersTitle') }}</span>
        <span class="mt-2 block text-sm leading-relaxed text-night-muted">{{ t('megaOffersLead') }}</span>
        <span class="mt-5 inline-flex items-center gap-1.5 text-sm font-bold text-lime">
          {{ t('megaSeeOffers') }}
          <span class="material-icons !text-[18px] transition-transform group-hover:translate-x-1 rtl:-scale-x-100 rtl:group-hover:-translate-x-1" aria-hidden="true">arrow_forward</span>
        </span>
      </a>
    </div>
  `,
  styles: `
    :host {
      display: block;
      background: rgb(var(--rgb-surface));
      border-top: 1px solid rgb(var(--rgb-ink-200) / 0.7);
      box-shadow: 0 30px 60px -30px rgb(10 28 22 / 0.35);
      animation: mega-in 0.22s var(--ease-out) both;
    }
    .mega__heading {
      margin: 0 0 0.75rem;
      font-size: 0.7rem;
      font-weight: 800;
      letter-spacing: 0.1em;
      text-transform: uppercase;
      color: rgb(var(--rgb-ink-400));
    }
    :host-context([dir='rtl']) .mega__heading { letter-spacing: 0; font-size: 0.8rem; }
    .mega__cat {
      display: flex; align-items: center; gap: 0.85rem;
      padding: 0.55rem 0.75rem 0.55rem 0.55rem;
      border-radius: 1rem;
      border: 1px solid rgb(var(--rgb-ink-200) / 0.7);
      color: rgb(var(--rgb-ink-900));
      font-size: 0.92rem;
      text-decoration: none;
      transition: border-color 0.15s ease, background-color 0.15s ease, transform 0.2s var(--ease-out);
    }
    :host-context([dir='rtl']) .mega__cat { padding: 0.55rem 0.55rem 0.55rem 0.75rem; }
    .mega__cat:hover { border-color: rgb(var(--rgb-brand-200)); background: rgb(var(--rgb-brand-50) / 0.6); }
    .mega__cat-media {
      display: flex; height: 3.25rem; width: 3.25rem; flex-shrink: 0;
      align-items: center; justify-content: center; overflow: hidden;
      border-radius: 0.8rem;
      background: rgb(var(--rgb-brand-50));
      color: rgb(var(--rgb-brand-700));
    }
    .mega__cat--all .mega__cat-media { background: rgb(var(--rgb-night)); color: rgb(var(--rgb-lime)); }
    .mega__chev { color: rgb(var(--rgb-ink-300)); transition: transform 0.2s var(--ease-out), color 0.15s ease; }
    .mega__cat:hover .mega__chev { color: rgb(var(--rgb-brand-600)); transform: translateX(3px); }
    :host-context([dir='rtl']) .mega__cat:hover .mega__chev { transform: translateX(-3px) scaleX(-1); }
    .mega__link {
      display: flex; align-items: center; gap: 0.6rem;
      padding: 0.5rem 0.6rem; border-radius: 0.7rem;
      font-size: 0.9rem; font-weight: 600; color: rgb(var(--rgb-ink-700)); text-decoration: none;
    }
    .mega__link .material-icons { font-size: 19px; color: rgb(var(--rgb-brand-600)); }
    .mega__link:hover { background: rgb(var(--rgb-ink-50)); color: rgb(var(--rgb-brand-700)); }
    .mega__brand {
      display: inline-flex; padding: 0.35rem 0.75rem; border-radius: 999px;
      border: 1px solid rgb(var(--rgb-ink-200)); font-size: 0.8rem; font-weight: 600;
      color: rgb(var(--rgb-ink-700)); text-decoration: none;
      transition: border-color 0.15s ease, color 0.15s ease, background-color 0.15s ease;
    }
    .mega__brand:hover { border-color: rgb(var(--rgb-brand-300)); color: rgb(var(--rgb-brand-700)); background: rgb(var(--rgb-brand-50)); }
    .mega__promo {
      position: relative; display: flex; min-height: 15rem; flex-direction: column; overflow: hidden;
      padding: 1.5rem; border-radius: 1.5rem; text-decoration: none;
      background:
        radial-gradient(90% 70% at 100% 0%, rgb(var(--rgb-lime) / 0.22), transparent 60%),
        linear-gradient(160deg, rgb(var(--rgb-night-2)), rgb(var(--rgb-night)));
    }
    .mega__promo-tag {
      display: inline-flex; align-self: flex-start; align-items: center; gap: 0.3rem;
      padding: 0.25rem 0.6rem; border-radius: 999px;
      background: rgb(var(--rgb-lime)); color: rgb(var(--rgb-lime-fg));
      font-size: 0.72rem; font-weight: 800;
    }
    @keyframes mega-in { from { opacity: 0; transform: translateY(-6px); } }
  `,
})
export class CustomerMegaMenuComponent {
  protected readonly nav = inject(StorefrontNavService);
  protected readonly locale = inject(LocaleService);
  /** Emitted when a link inside is followed, so the host can close the panel. */
  readonly navigate = output<void>();

  protected t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  protected name(c: Category): string {
    return this.locale.pick(c.name, c.nameAr || c.name);
  }

  protected icon(c: Category): string {
    return categoryIcon(c);
  }

  protected onClick(event: MouseEvent): void {
    if ((event.target as HTMLElement | null)?.closest('a')) this.navigate.emit();
  }
}
