import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';
import { PriceBand, priceBandLabel, priceBandParams } from '../../../core/utils/price-bands';
import { UiSectionHeaderComponent } from '../../../shared/ui';

export interface PriceBandCount {
  band: PriceBand;
  count: number;
}

/** "Shop by price" tiles; only bands that actually contain products are shown. */
@Component({
  selector: 'app-home-price-bands',
  standalone: true,
  imports: [RouterLink, UiSectionHeaderComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (visible().length > 1) {
      <section [attr.aria-label]="t('homePriceTitle')">
        <ui-section-header [eyebrow]="t('homePriceEyebrow')" [title]="t('homePriceTitle')" [subtitle]="t('homePriceLead')" />
        <div class="pb">
          @for (item of visible(); track $index; let i = $index) {
            <a class="pb__tile group" [attr.data-tone]="i % 4" routerLink="/shop" [queryParams]="params(item.band)">
              <span class="pb__label display-title">{{ label(item.band) }}</span>
              <span class="pb__count">{{ t('homePriceCount').replace('{n}', '' + item.count) }}</span>
              <span class="pb__go material-icons rtl:-scale-x-100" aria-hidden="true">arrow_forward</span>
            </a>
          }
        </div>
      </section>
    }
  `,
  styles: `
    :host { display: block; }
    .pb { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 0.75rem; }
    @media (min-width: 1024px) { .pb { grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 1rem; } }
    .pb__tile {
      position: relative;
      display: flex;
      min-height: 7.5rem;
      flex-direction: column;
      justify-content: flex-end;
      overflow: hidden;
      border-radius: 1.4rem;
      padding: 1rem 1.1rem;
      color: #fff;
      text-decoration: none;
      background: linear-gradient(150deg, rgb(var(--rgb-night-2)), rgb(var(--rgb-night)));
      transition: transform 0.3s var(--ease-out), box-shadow 0.3s var(--ease-out);
    }
    .pb__tile::before {
      content: '';
      position: absolute;
      inset-inline-end: -2.5rem;
      top: -2.5rem;
      height: 7rem;
      width: 7rem;
      border-radius: 999px;
      background: radial-gradient(circle, rgb(var(--rgb-lime) / 0.35), transparent 70%);
    }
    .pb__tile[data-tone='1']::before { background: radial-gradient(circle, rgb(var(--rgb-brand-400) / 0.5), transparent 70%); }
    .pb__tile[data-tone='2']::before { background: radial-gradient(circle, rgb(var(--rgb-citrus) / 0.45), transparent 70%); }
    .pb__tile[data-tone='3']::before { background: radial-gradient(circle, rgb(var(--rgb-info) / 0.45), transparent 70%); }
    @media (hover: hover) { .pb__tile:hover { transform: translateY(-3px); box-shadow: var(--shadow-lift); } }
    .pb__label { position: relative; font-size: 1.35rem; line-height: 1.1; color: #fff; }
    .pb__count { position: relative; margin-top: 0.3rem; font-size: 0.78rem; font-weight: 600; color: rgb(var(--rgb-night-muted)); }
    .pb__go {
      position: absolute;
      top: 0.9rem;
      inset-inline-start: 1rem;
      font-size: 1.2rem;
      color: rgb(var(--rgb-lime));
      transition: transform 0.2s var(--ease-out);
    }
    .pb__tile:hover .pb__go { transform: translateX(3px); }
    :host-context([dir='rtl']) .pb__tile:hover .pb__go { transform: translateX(-3px) scaleX(-1); }
  `,
})
export class HomePriceBandsComponent {
  private readonly locale = inject(LocaleService);
  readonly bands = input<PriceBandCount[]>([]);

  /**
   * Bands with products. If every band reports the same count the API ignored
   * the price filter (older deployment), so the numbers would be wrong: hide.
   */
  protected readonly visible = computed(() => {
    const bands = this.bands();
    const counts = new Set(bands.map((b) => b.count));
    if (bands.length > 1 && counts.size === 1) return [];
    return bands.filter((b) => b.count > 0);
  });

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  protected label(band: PriceBand): string {
    return priceBandLabel(band.min, band.max, (en, ar) => this.locale.pick(en, ar));
  }

  protected params(band: PriceBand): Record<string, string> {
    return priceBandParams(band);
  }
}
