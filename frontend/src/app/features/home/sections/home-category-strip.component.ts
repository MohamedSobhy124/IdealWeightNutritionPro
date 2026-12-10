import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';
import { priceBandLabel, priceBandParams } from '../../../core/utils/price-bands';
import { ResolvedShopGoal } from '../../../core/utils/shop-goals';

interface QuickChip {
  id: string;
  icon: string;
  label: string;
  link: string;
  params: Record<string, string> | null;
  tone: string;
}

/**
 * Quick filter chips under the banner that jump straight into a filtered
 * shop (sale, best sellers, new, price, goals). Scrolls sideways on phones.
 */
@Component({
  selector: 'app-home-category-strip',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nav class="qc" [attr.aria-label]="t('homeQuickFilters')">
      <ul class="qc__row">
        @for (chip of chips(); track chip.id) {
          <li>
            <a class="qc__chip" [routerLink]="chip.link" [queryParams]="chip.params" [attr.data-tone]="chip.tone">
              <span class="material-icons" aria-hidden="true">{{ chip.icon }}</span>{{ chip.label }}
            </a>
          </li>
        }
      </ul>
    </nav>
  `,
  styles: `
    :host { display: block; min-width: 0; }

    .qc__row {
      display: flex;
      margin: 0;
      padding: 0.15rem 0.1rem;
      list-style: none;
      overflow-x: auto;
      overscroll-behavior-x: contain;
      scrollbar-width: none;
      scroll-snap-type: x proximity;
    }
    .qc__row::-webkit-scrollbar { display: none; }

    /* ---- Quick filter chips ---- */
    .qc__row { gap: 0.45rem; }
    .qc__row > li { flex: none; scroll-snap-align: start; }
    .qc__chip {
      --tone-ink: var(--rgb-brand-600);
      display: inline-flex;
      align-items: center;
      gap: 0.3rem;
      min-height: 2.25rem;
      padding: 0.3rem 0.8rem 0.3rem 0.65rem;
      border-radius: 999px;
      border: 1px solid rgb(var(--rgb-ink-200));
      background: rgb(var(--rgb-surface-raised));
      color: rgb(var(--rgb-ink-800));
      font-size: 0.8rem;
      font-weight: 600;
      white-space: nowrap;
      text-decoration: none;
      transition: border-color 0.2s ease, background 0.2s ease, transform 0.15s ease;
    }
    :host-context([dir='rtl']) .qc__chip { padding: 0.3rem 0.65rem 0.3rem 0.8rem; }
    .qc__chip .material-icons { font-size: 16px; color: rgb(var(--tone-ink)); }
    .qc__chip[data-tone='deal'] { --tone-ink: var(--rgb-berry-fg); }
    .qc__chip[data-tone='price'] { --tone-ink: var(--rgb-sky-fg); }
    .qc__chip[data-tone='goal'] { --tone-ink: var(--rgb-violet-fg); }
    .qc__chip:hover { border-color: rgb(var(--tone-ink) / 0.5); background: rgb(var(--tone-ink) / 0.06); }
    .qc__chip:active { transform: scale(0.96); }

    @media (prefers-reduced-motion: reduce) {
      .qc__chip { transition: none; }
      .qc__chip:active { transform: none; }
    }
  `,
})
export class HomeCategoryStripComponent {
  private readonly locale = inject(LocaleService);

  readonly goals = input<ResolvedShopGoal[]>([]);

  readonly chips = computed((): QuickChip[] => {
    const pick = (en: string, ar: string) => this.locale.pick(en, ar);
    const price = (max: string): QuickChip => ({
      id: `price-${max}`,
      icon: 'payments',
      label: priceBandLabel('', max, pick),
      link: '/shop',
      params: priceBandParams({ min: '', max }),
      tone: 'price',
    });
    return [
      { id: 'sale', icon: 'local_fire_department', label: this.t('homeDealsOnSale'), link: '/offers', params: null, tone: 'deal' },
      { id: 'best', icon: 'trending_up', label: this.t('bestSellers'), link: '/shop', params: { sortBy: 'trending' }, tone: 'brand' },
      { id: 'new', icon: 'fiber_new', label: this.t('newArrivals'), link: '/shop', params: { sortBy: 'new' }, tone: 'brand' },
      price('100'),
      price('200'),
      ...this.goals().map((g) => ({
        id: `goal-${g.key}`,
        icon: g.icon,
        label: this.t(g.titleKey),
        link: '/shop',
        params: { categoryId: String(g.category.id) },
        tone: 'goal',
      })),
    ];
  });

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

}
