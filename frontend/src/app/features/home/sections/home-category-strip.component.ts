import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { Category } from '../../../core/models/catalogue.models';
import { CatalogueService } from '../../../core/services/catalogue.service';
import { LocaleService } from '../../../core/services/locale.service';
import { categoryIcon } from '../../../core/utils/category-icon';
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
 * App-style opener under the banner: a row of round category icons, then a
 * row of quick filter chips that jump straight into a filtered shop.
 * Both rows scroll sideways on phones.
 */
@Component({
  selector: 'app-home-category-strip',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nav class="cs" [attr.aria-label]="t('homeCategoriesTitle')">
      <ul class="cs__row">
        @if (loading()) {
          @for (i of [1, 2, 3, 4, 5]; track i) {
            <li class="cs__item" aria-hidden="true"><span class="cs__icon cs__icon--ghost"></span><span class="cs__ghost-label"></span></li>
          }
        } @else {
          @for (c of categories(); track c.id; let i = $index) {
            <li class="cs__item">
              <a class="cs__link" routerLink="/shop" [queryParams]="{ categoryId: c.id }" [attr.data-tone]="tones[i % tones.length]">
                <span class="cs__icon" aria-hidden="true">
                  @if (c.imageUrl) {
                    <img [src]="catalogue.resolveImageUrl(c.imageUrl)" alt="" width="64" height="64" loading="lazy" />
                  } @else {
                    <span class="material-icons">{{ icon(c) }}</span>
                  }
                </span>
                <span class="cs__label">{{ name(c) }}</span>
              </a>
            </li>
          }
          <li class="cs__item">
            <a class="cs__link" routerLink="/offers" data-tone="deal">
              <span class="cs__icon" aria-hidden="true"><span class="material-icons">local_offer</span></span>
              <span class="cs__label">{{ t('navOffers') }}</span>
            </a>
          </li>
          <li class="cs__item">
            <a class="cs__link" routerLink="/shop" data-tone="all">
              <span class="cs__icon" aria-hidden="true"><span class="material-icons">grid_view</span></span>
              <span class="cs__label">{{ t('homeIntroAllProducts') }}</span>
            </a>
          </li>
        }
      </ul>
    </nav>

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
    :host { display: flex; flex-direction: column; gap: 0.85rem; min-width: 0; }

    .cs__row, .qc__row {
      display: flex;
      margin: 0;
      padding: 0.15rem 0.1rem;
      list-style: none;
      overflow-x: auto;
      overscroll-behavior-x: contain;
      scrollbar-width: none;
      scroll-snap-type: x proximity;
    }
    .cs__row::-webkit-scrollbar, .qc__row::-webkit-scrollbar { display: none; }

    /* ---- Category icons ---- */
    .cs__row { gap: 0.35rem; }
    .cs__item { flex: 0 0 4.6rem; scroll-snap-align: start; }
    .cs__link {
      --tone: var(--rgb-brand-50);
      --tone-ink: var(--rgb-brand-600);
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: 0.4rem;
      padding: 0.1rem 0;
      text-decoration: none;
      color: rgb(var(--rgb-ink-800));
    }
    .cs__link[data-tone='1'] { --tone: var(--rgb-sky-soft); --tone-ink: var(--rgb-sky-fg); }
    .cs__link[data-tone='2'] { --tone: var(--rgb-berry-soft); --tone-ink: var(--rgb-berry-fg); }
    .cs__link[data-tone='3'] { --tone: var(--rgb-sun-soft); --tone-ink: var(--rgb-sun-fg); }
    .cs__link[data-tone='4'] { --tone: var(--rgb-violet-soft); --tone-ink: var(--rgb-violet-fg); }
    .cs__icon {
      position: relative;
      display: grid;
      place-items: center;
      width: 3.6rem;
      height: 3.6rem;
      border-radius: 1.15rem;
      background: rgb(var(--tone));
      color: rgb(var(--tone-ink));
      overflow: hidden;
      box-shadow: inset 0 0 0 1px rgb(var(--tone-ink) / 0.12);
      transition: transform 0.2s ease, box-shadow 0.2s ease;
    }
    .cs__icon img { width: 100%; height: 100%; object-fit: cover; }
    .cs__icon .material-icons { font-size: 1.6rem; }
    .cs__link[data-tone='deal'] .cs__icon { background: var(--grad-warm); color: #fff; box-shadow: 0 8px 16px -10px rgb(var(--rgb-berry) / 0.9); }
    .cs__link[data-tone='all'] .cs__icon { background: var(--grad-brand); color: #fff; }
    .cs__label {
      max-width: 100%;
      font-size: 0.72rem;
      font-weight: 600;
      line-height: 1.2;
      text-align: center;
      display: -webkit-box;
      -webkit-line-clamp: 2;
      -webkit-box-orient: vertical;
      overflow: hidden;
    }
    @media (hover: hover) {
      .cs__link:hover .cs__icon { transform: translateY(-3px); box-shadow: 0 12px 20px -12px rgb(var(--tone-ink) / 0.7); }
    }
    .cs__link:active .cs__icon { transform: scale(0.94); }
    .cs__icon--ghost { background: rgb(var(--rgb-ink-100)); box-shadow: none; }
    .cs__ghost-label { display: block; width: 70%; height: 0.6rem; margin: 0.45rem auto 0; border-radius: 999px; background: rgb(var(--rgb-ink-100)); }

    @media (min-width: 1024px) {
      .cs__row { justify-content: space-between; gap: 0.75rem; overflow: visible; }
      .cs__item { flex: 1 1 0; max-width: 7.5rem; }
      .cs__icon { width: 4.5rem; height: 4.5rem; border-radius: 1.4rem; }
      .cs__icon .material-icons { font-size: 2rem; }
      .cs__label { font-size: 0.8125rem; }
    }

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
      .cs__icon, .qc__chip { transition: none; }
      .cs__link:hover .cs__icon, .cs__link:active .cs__icon, .qc__chip:active { transform: none; }
    }
  `,
})
export class HomeCategoryStripComponent {
  readonly catalogue = inject(CatalogueService);
  private readonly locale = inject(LocaleService);

  readonly categories = input<Category[]>([]);
  readonly goals = input<ResolvedShopGoal[]>([]);
  readonly loading = input(false);

  readonly tones = ['0', '1', '2', '3', '4'];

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

  name(c: Category): string {
    return this.locale.pick(c.name, c.nameAr || c.name);
  }

  icon(c: Category): string {
    return categoryIcon(c);
  }
}
