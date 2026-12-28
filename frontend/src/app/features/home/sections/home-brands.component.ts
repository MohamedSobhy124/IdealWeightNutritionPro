import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { Brand } from '../../../core/models/catalogue.models';
import { LocaleService } from '../../../core/services/locale.service';
import { StorefrontNavService } from '../../../core/services/storefront-nav.service';

/** Every brand as a tile: its logo when there is one, else its name. */
@Component({
  selector: 'app-home-brands',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (brands().length > 1) {
      <section [attr.aria-label]="t('homeBrandsTitle')">
        <h2 class="br__title">{{ t('homeBrandsTitle') }}</h2>
        <div class="br">
          @for (brand of brands(); track brand.id) {
            <a class="br__tile" routerLink="/shop" [queryParams]="{ brandId: brand.id }">
              @if (brand.imageUrl) {
                <img [src]="nav.imageUrl(brand.imageUrl)" alt="" width="56" height="40" loading="lazy" />
              }
              {{ name(brand) }}
            </a>
          }
        </div>
      </section>
    }
  `,
  styles: `
    :host { display: block; min-width: 0; scroll-margin-top: 5rem; }
    .br__title { margin: 0 0 0.65rem; font-size: 1.25rem; font-weight: 800; line-height: 1.3; color: rgb(var(--rgb-ink-900)); }
    .br { display: grid; grid-template-columns: repeat(auto-fill, minmax(6.75rem, 1fr)); gap: 0.625rem; }
    .br__tile {
      display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 0.25rem; min-height: 4.5rem; padding: 0.5rem;
      border: 1px solid rgb(var(--rgb-ink-200)); border-radius: 0.75rem; color: rgb(var(--rgb-ink-900));
      font-size: 0.875rem; font-weight: 700; line-height: 1.3; text-align: center; text-decoration: none;
    }
    .br__tile:hover { border-color: rgb(var(--rgb-brand-solid)); color: rgb(var(--rgb-brand-700)); }
    .br__tile:focus-visible { outline: 2px solid rgb(var(--rgb-brand-500)); outline-offset: 2px; }
    .br__tile img { width: auto; height: 2.25rem; object-fit: contain; }
    @media (min-width: 1024px) {
      .br__title { font-size: 1.5rem; }
      .br { grid-template-columns: repeat(auto-fill, minmax(11rem, 1fr)); }
      .br__tile { min-height: 5rem; font-size: 1rem; }
    }
  `,
})
export class HomeBrandsComponent {
  private readonly locale = inject(LocaleService);
  protected readonly nav = inject(StorefrontNavService);
  protected readonly brands = this.nav.brands;

  protected name(brand: Brand): string {
    return this.locale.pick(brand.name, brand.nameAr || brand.name).trim();
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
