import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, PLATFORM_ID, computed, effect, inject, signal, untracked } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { ProductListItem } from '../../core/models/catalogue.models';
import { FlashSaleProductPrice } from '../../core/models/flash-sale.models';
import { AuthService } from '../../core/services/auth.service';
import { FlashSaleService } from '../../core/services/flash-sale.service';
import { WishlistService } from '../../core/services/wishlist.service';
import { ProductCardPricing, resolveProductCardPricing } from '../../core/utils/product-card-pricing';
import { CartService } from '../../core/services/cart.service';
import { CatalogueService } from '../../core/services/catalogue.service';
import { LocaleService } from '../../core/services/locale.service';
import { StorefrontNavService } from '../../core/services/storefront-nav.service';
import { PRICE_BANDS, PriceBand, priceBandLabel, priceBandParams } from '../../core/utils/price-bands';
import { productQuickAddButtonLabel, quickAddProduct } from '../../core/utils/product-quick-add';
import { ResolvedShopGoal, resolveShopGoals } from '../../core/utils/shop-goals';
import { UiLoadErrorComponent, UiProductCardComponent, UiSkeletonComponent } from '../../shared/ui';

type Priority = 'trending' | 'new' | 'price_low';

interface PriorityChoice {
  id: Priority;
  icon: string;
  titleKey: UiKey;
  leadKey: UiKey;
}

const PRIORITIES: readonly PriorityChoice[] = [
  { id: 'trending', icon: 'local_fire_department', titleKey: 'finderPriorityPopular', leadKey: 'finderPriorityPopularLead' },
  { id: 'new', icon: 'fiber_new', titleKey: 'finderPriorityNew', leadKey: 'finderPriorityNewLead' },
  { id: 'price_low', icon: 'savings', titleKey: 'finderPriorityValue', leadKey: 'finderPriorityValueLead' },
];

/**
 * Supplement finder: three quick questions (goal → real department, budget →
 * price filter, priority → sort), then in-stock products from the live
 * catalogue matching all three. No invented recommendations.
 */
@Component({
  selector: 'app-finder-page',
  standalone: true,
  imports: [RouterLink, UiLoadErrorComponent, UiProductCardComponent, UiSkeletonComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="fd container">
      <header class="fd__head">
        <span class="fd__badge" aria-hidden="true"><span class="material-icons">auto_awesome</span></span>
        <h1 class="fd__title display-title">{{ t('finderTitle') }}</h1>
        <p class="fd__lead">{{ t('finderLead') }}</p>
      </header>

      @if (step() < 3) {
        <div class="fd__card" [attr.aria-live]="'polite'">
          <div class="fd__progress" aria-hidden="true">
            @for (s of [0, 1, 2]; track s) {
              <span class="fd__dot" [class.is-on]="s <= step()"></span>
            }
          </div>
          <p class="fd__step">{{ t('finderStep').replace('{n}', '' + (step() + 1)).replace('{total}', '3') }}</p>

          @switch (step()) {
            @case (0) {
              <h2 class="fd__q">{{ t('finderQGoal') }}</h2>
              <div class="fd__grid">
                @for (g of goals(); track g.key; let i = $index) {
                  <button type="button" class="fd__opt" [attr.data-tone]="i % 4" [class.is-picked]="goal()?.key === g.key" (click)="pickGoal(g)">
                    <span class="fd__opt-icon material-icons" aria-hidden="true">{{ g.icon }}</span>
                    <span class="fd__opt-title">{{ t(g.titleKey) }}</span>
                    <span class="fd__opt-lead">{{ t(g.leadKey) }}</span>
                  </button>
                } @empty {
                  @if (nav.failed()) {
                    <ui-load-error class="col-span-full" (retry)="nav.ensureLoaded()" />
                  } @else if (nav.loaded()) {
                    <a class="ui-btn-primary col-span-full justify-self-center" routerLink="/shop">{{ t('browseShop') }}</a>
                  } @else {
                  @for (s of [1, 2, 3, 4]; track s) {
                    <ui-skeleton height="7rem" />
                  }
                  }
                }
              </div>
            }
            @case (1) {
              <h2 class="fd__q">{{ t('finderQBudget') }}</h2>
              <div class="fd__grid fd__grid--compact">
                @for (b of budgets; track $index; let i = $index) {
                  <button type="button" class="fd__opt fd__opt--row" [attr.data-tone]="i % 4" [class.is-picked]="budget() === b" (click)="pickBudget(b)">
                    <span class="fd__opt-icon material-icons" aria-hidden="true">payments</span>
                    <span class="fd__opt-title" dir="auto">{{ bandLabel(b) }}</span>
                  </button>
                }
                <button type="button" class="fd__opt fd__opt--row" data-tone="0" [class.is-picked]="budget() === null && budgetChosen()" (click)="pickBudget(null)">
                  <span class="fd__opt-icon material-icons" aria-hidden="true">all_inclusive</span>
                  <span class="fd__opt-title">{{ t('finderBudgetAny') }}</span>
                </button>
              </div>
            }
            @case (2) {
              <h2 class="fd__q">{{ t('finderQPriority') }}</h2>
              <div class="fd__grid">
                @for (p of priorities; track p.id; let i = $index) {
                  <button type="button" class="fd__opt" [attr.data-tone]="(i + 1) % 4" [class.is-picked]="priority() === p.id" (click)="pickPriority(p.id)">
                    <span class="fd__opt-icon material-icons" aria-hidden="true">{{ p.icon }}</span>
                    <span class="fd__opt-title">{{ t(p.titleKey) }}</span>
                    <span class="fd__opt-lead">{{ t(p.leadKey) }}</span>
                  </button>
                }
              </div>
            }
          }

          @if (step() > 0) {
            <button type="button" class="fd__back" (click)="back()">
              <span class="material-icons rtl:-scale-x-100" aria-hidden="true">arrow_back</span>{{ t('finderBack') }}
            </button>
          }
        </div>
      } @else {
        <div class="fd__results">
          <div class="fd__results-head">
            <div>
              <h2 class="fd__q">{{ t('finderResultsTitle') }}</h2>
              <p class="fd__summary">
                @if (goal(); as g) { <span class="fd__chip">{{ t(g.titleKey) }}</span> }
                <span class="fd__chip">{{ budget() ? bandLabel(budget()!) : t('finderBudgetAny') }}</span>
                @if (priorityChoice(); as p) { <span class="fd__chip">{{ t(p.titleKey) }}</span> }
              </p>
            </div>
            <button type="button" class="fd__restart" (click)="restart()">
              <span class="material-icons" aria-hidden="true">refresh</span>{{ t('finderRestart') }}
            </button>
          </div>

          @if (loading()) {
            <div class="fd__products">
              @for (s of [1, 2, 3, 4]; track s) { <ui-skeleton height="18rem" /> }
            </div>
          } @else if (failed()) {
            <ui-load-error (retry)="search()" />
          } @else if (results().length === 0) {
            <p class="fd__empty">{{ t('finderNoResults') }}</p>
          } @else {
            <p class="fd__summary-lead">{{ t('finderResultsLead') }}</p>
            <div class="fd__products">
              @for (p of results(); track p.id) {
                @let pricing = cardPricing(p);
                <ui-product-card
                  density="compact"
                  [alwaysShowActions]="true"
                  [title]="pick(p.title, p.titleAr)"
                  [slug]="p.slug"
                  [brand]="pick(p.brandName ?? '', p.brandNameAr) || null"
                  [imageUrl]="catalogue.resolveImageUrl(p.imageUrl)"
                  [price]="pricing.price"
                  [listPrice]="pricing.listPrice"
                  [flashSale]="pricing.isFlashSale"
                  [flashLabel]="t('flashSaleBadge')"
                  [notifyLabel]="t('stockNotifySubscribe')" [outOfStockLabel]="t('outOfStock')"
                  [inStock]="p.inStock"
                  [isNew]="p.isNew"
                  [rating]="p.averageRating ?? 0"
                  [reviewCount]="p.reviewCount ?? 0"
                  [busy]="busyId() === p.id"
                  [inWishlist]="wishlist.isInWishlist(p.id)"
                  [wishlistLabel]="t(wishlist.isInWishlist(p.id) ? 'removeFromWishlist' : 'addToWishlist')"
                  (toggleWishlist)="toggleWishlist($event, p.id)"
                  [quickAddLabel]="addLabel(p)"
                  (quickAdd)="quickAdd(p)"
                />
              }
            </div>
          }
          <a class="fd__all" routerLink="/shop" [queryParams]="shopParams()">
            {{ t('finderSeeAll') }}<span class="material-icons rtl:-scale-x-100" aria-hidden="true">arrow_forward</span>
          </a>
        </div>
      }
    </section>
  `,
  styles: `
    :host { display: block; }
    .fd { padding-block: 1.5rem 3rem; }
    .fd__head { display: flex; flex-direction: column; align-items: center; gap: 0.4rem; margin-bottom: 1.25rem; text-align: center; }
    .fd__badge {
      display: grid; place-items: center; width: 3rem; height: 3rem; border-radius: 1rem;
      background: linear-gradient(135deg, rgb(var(--rgb-violet-solid)), rgb(var(--rgb-sky-solid))); color: #fff;
      box-shadow: 0 14px 28px -14px rgb(var(--rgb-violet) / 0.9);
    }
    .fd__title { margin: 0; font-size: 1.6rem; font-weight: 800; color: rgb(var(--rgb-ink-900)); }
    .fd__lead { margin: 0; max-width: 32rem; color: rgb(var(--rgb-ink-600)); font-size: 0.9rem; }

    .fd__card {
      position: relative; max-width: 46rem; margin-inline: auto; padding: 1.25rem; border-radius: 1.5rem;
      background: rgb(var(--rgb-surface-raised)); border: 1px solid rgb(var(--rgb-ink-200) / 0.7);
      box-shadow: 0 24px 48px -36px rgb(var(--rgb-forest-deep) / 0.7);
    }
    .fd__progress { display: flex; gap: 0.35rem; margin-bottom: 0.6rem; }
    .fd__dot { flex: 1; height: 0.35rem; border-radius: 999px; background: rgb(var(--rgb-ink-200)); transition: background 0.3s ease; }
    .fd__dot.is-on { background: linear-gradient(90deg, rgb(var(--rgb-brand-500)), rgb(var(--rgb-sky))); }
    .fd__step { margin: 0; font-size: 0.75rem; font-weight: 700; color: rgb(var(--rgb-ink-500)); }
    .fd__q { margin: 0.25rem 0 1rem; font-size: 1.2rem; font-weight: 800; color: rgb(var(--rgb-ink-900)); }

    .fd__grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 0.6rem; }
    .fd__grid--compact { grid-template-columns: repeat(2, minmax(0, 1fr)); }
    .fd__opt {
      --tone: var(--rgb-sky-soft); --tone-ink: var(--rgb-sky-fg);
      display: flex; flex-direction: column; align-items: flex-start; gap: 0.3rem; padding: 0.9rem; border-radius: 1.1rem;
      border: 1.5px solid rgb(var(--tone-ink) / 0.15); background: rgb(var(--tone)); color: rgb(var(--rgb-ink-900));
      font: inherit; text-align: start; cursor: pointer; transition: transform 0.15s ease, box-shadow 0.2s ease, border-color 0.2s ease;
    }
    .fd__opt[data-tone='1'] { --tone: var(--rgb-berry-soft); --tone-ink: var(--rgb-berry-fg); }
    .fd__opt[data-tone='2'] { --tone: var(--rgb-sun-soft); --tone-ink: var(--rgb-sun-fg); }
    .fd__opt[data-tone='3'] { --tone: var(--rgb-violet-soft); --tone-ink: var(--rgb-violet-fg); }
    .fd__opt:hover { transform: translateY(-2px); box-shadow: 0 14px 24px -18px rgb(var(--tone-ink) / 0.9); }
    .fd__opt:active { transform: scale(0.98); }
    .fd__opt.is-picked { border-color: rgb(var(--tone-ink)); box-shadow: 0 0 0 3px rgb(var(--tone-ink) / 0.18); }
    .fd__opt--row { flex-direction: row; align-items: center; }
    .fd__opt-icon {
      display: grid; place-items: center; width: 2.2rem; height: 2.2rem; border-radius: 0.75rem;
      background: rgb(var(--rgb-surface-raised)); color: rgb(var(--tone-ink)); font-size: 1.25rem;
    }
    .fd__opt-title { font-size: 0.9rem; font-weight: 800; }
    .fd__opt-lead { font-size: 0.75rem; line-height: 1.4; color: rgb(var(--rgb-ink-600)); }
    .fd__back {
      display: inline-flex; align-items: center; gap: 0.25rem; margin-top: 1rem; padding: 0.4rem 0.75rem; border: 0; border-radius: 999px;
      background: rgb(var(--rgb-ink-100)); color: rgb(var(--rgb-ink-700)); font: inherit; font-size: 0.8rem; font-weight: 700; cursor: pointer;
    }
    .fd__back .material-icons { font-size: 18px; }

    .fd__results { max-width: 72rem; margin-inline: auto; }
    .fd__results-head { display: flex; flex-wrap: wrap; align-items: flex-start; justify-content: space-between; gap: 0.75rem; }
    .fd__summary { display: flex; flex-wrap: wrap; gap: 0.35rem; margin: 0; }
    .fd__chip { padding: 0.2rem 0.65rem; border-radius: 999px; background: rgb(var(--rgb-brand-50)); color: rgb(var(--rgb-brand-700)); font-size: 0.75rem; font-weight: 700; }
    .fd__summary-lead { margin: 0.75rem 0; font-size: 0.8rem; color: rgb(var(--rgb-ink-600)); }
    .fd__restart {
      display: inline-flex; align-items: center; gap: 0.3rem; padding: 0.45rem 0.9rem; border-radius: 999px; border: 1px solid rgb(var(--rgb-ink-200));
      background: rgb(var(--rgb-surface-raised)); color: rgb(var(--rgb-ink-800)); font: inherit; font-size: 0.8rem; font-weight: 700; cursor: pointer;
    }
    .fd__restart .material-icons { font-size: 18px; }
    .fd__products { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 0.75rem; margin-top: 0.75rem; }
    .fd__empty { margin: 1.5rem 0; padding: 1.25rem; border-radius: 1rem; background: rgb(var(--rgb-sun-soft)); color: rgb(var(--rgb-sun-fg)); font-weight: 600; text-align: center; }
    .fd__all {
      display: inline-flex; align-items: center; gap: 0.25rem; margin-top: 1.25rem; color: rgb(var(--rgb-brand-700));
      font-weight: 700; font-size: 0.85rem; text-decoration: none;
    }
    .fd__all:hover { text-decoration: underline; }
    @media (min-width: 640px) {
      .fd__card { padding: 1.75rem 2rem; }
      .fd__grid--compact { grid-template-columns: repeat(3, minmax(0, 1fr)); }
      .fd__products { grid-template-columns: repeat(3, minmax(0, 1fr)); }
    }
    @media (min-width: 1024px) {
      .fd__products { grid-template-columns: repeat(4, minmax(0, 1fr)); }
    }
    @media (prefers-reduced-motion: reduce) {
      .fd__opt, .fd__dot { transition: none; }
      .fd__opt:hover, .fd__opt:active { transform: none; }
    }
  `,
})
export class FinderPageComponent {
  private readonly locale = inject(LocaleService);
  protected readonly nav = inject(StorefrontNavService);
  private readonly cart = inject(CartService);
  private readonly router = inject(Router);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  protected readonly catalogue = inject(CatalogueService);

  protected readonly wishlist = inject(WishlistService);
  private readonly flashPrices = signal<FlashSaleProductPrice[]>([]);

  readonly budgets = PRICE_BANDS.filter((b) => b.max);
  readonly priorities = PRIORITIES;

  readonly goals = computed(() => resolveShopGoals(this.nav.categories()));
  readonly step = signal(0);
  readonly goal = signal<ResolvedShopGoal | null>(null);
  readonly budget = signal<PriceBand | null>(null);
  readonly budgetChosen = signal(false);
  readonly priority = signal<Priority>('trending');
  readonly priorityChoice = computed(() => PRIORITIES.find((p) => p.id === this.priority()) ?? null);

  readonly results = signal<ProductListItem[]>([]);
  readonly loading = signal(false);
  readonly failed = signal(false);
  readonly busyId = signal<number | null>(null);

  readonly shopParams = computed(() => {
    const params: Record<string, string> = { sortBy: this.priority() };
    const g = this.goal();
    if (g) params['categoryId'] = String(g.category.id);
    const b = this.budget();
    if (b) Object.assign(params, priceBandParams(b));
    return params;
  });

  constructor() {
    if (this.browser) {
      this.nav.ensureLoaded();
      inject(FlashSaleService).listProductPrices().subscribe({ next: (prices) => this.flashPrices.set(prices), error: () => undefined });
      if (inject(AuthService).isAuthenticated()) this.wishlist.loadProductIds().subscribe({ error: () => undefined });
    }
    // ?goal=strength (from the floating finder) answers question 1 for the customer.
    const wanted = inject(ActivatedRoute).snapshot.queryParamMap.get('goal');
    if (wanted) {
      const ref = effect(() => {
        const match = this.goals().find((g) => g.key === wanted);
        if (!match) return;
        untracked(() => {
          if (this.step() === 0 && !this.goal()) this.pickGoal(match);
        });
        ref.destroy();
      });
    }
  }

  pickGoal(goal: ResolvedShopGoal): void {
    this.goal.set(goal);
    this.step.set(1);
  }

  pickBudget(band: PriceBand | null): void {
    this.budget.set(band);
    this.budgetChosen.set(true);
    this.step.set(2);
  }

  pickPriority(priority: Priority): void {
    this.priority.set(priority);
    this.step.set(3);
    this.search();
  }

  back(): void {
    this.step.update((s) => Math.max(0, s - 1));
  }

  restart(): void {
    this.goal.set(null);
    this.budget.set(null);
    this.budgetChosen.set(false);
    this.results.set([]);
    this.step.set(0);
  }

  bandLabel(band: PriceBand): string {
    return priceBandLabel(band.min, band.max, (en, ar) => this.locale.pick(en, ar));
  }

  pick(en: string, ar: string | null | undefined): string {
    return this.locale.pick(en, ar || en);
  }

  addLabel(p: ProductListItem): string {
    return productQuickAddButtonLabel(p, { addToCart: this.t('addToCart'), chooseVariant: this.t('chooseVariant') });
  }

  quickAdd(p: ProductListItem): void {
    this.busyId.set(p.id);
    quickAddProduct(this.router, this.cart, p, {
      onAdded: () => this.busyId.set(null),
      onFailed: () => this.busyId.set(null),
    });
  }

  cardPricing(product: ProductListItem): ProductCardPricing {
    return resolveProductCardPricing(product, this.flashPrices());
  }

  toggleWishlist(event: Event, productId: number): void {
    event.preventDefault();
    event.stopPropagation();
    if (!this.wishlist.requireSignIn()) return;
    this.busyId.set(productId);
    this.wishlist.toggle(productId).pipe(finalize(() => this.busyId.set(null))).subscribe({ error: () => undefined });
  }

  search(): void {
    const g = this.goal();
    const b = this.budget();
    this.loading.set(true);
    this.failed.set(false);
    this.catalogue
      .listProducts({
        categoryId: g?.category.id,
        availability: 'instock',
        minPrice: b?.min ? Number(b.min) : undefined,
        maxPrice: b?.max ? Number(b.max) : undefined,
        sortBy: this.priority(),
        pageSize: 8,
      })
      .subscribe({
        next: (page) => {
          this.results.set(page.items);
          this.loading.set(false);
        },
        error: () => {
          this.results.set([]);
          this.failed.set(true);
          this.loading.set(false);
        },
      });
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
