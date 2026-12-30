import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  HostListener,
  computed,
  inject,
  input,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { Subject, forkJoin, of } from 'rxjs';
import { catchError, debounceTime, distinctUntilChanged, map, switchMap, tap } from 'rxjs/operators';
import { UI, UiKey } from '../core/i18n/ui-text';
import { ProductListItem } from '../core/models/catalogue.models';
import { FlashSaleProductPrice } from '../core/models/flash-sale.models';
import { IwnCurrencyPipe } from '../core/pipes/iwn-currency.pipe';
import { CatalogueService } from '../core/services/catalogue.service';
import { FlashSaleService } from '../core/services/flash-sale.service';
import { LocaleService } from '../core/services/locale.service';
import { StorefrontNavService } from '../core/services/storefront-nav.service';
import { hasSearchWords } from '../core/utils/search-text';
import { categoryIcon } from '../core/utils/category-icon';
import { withFlashPrices } from '../core/utils/product-card-pricing';
import { CustomerShellState } from './customer-shell.state';

interface Suggestion {
  kind: 'product' | 'category' | 'brand' | 'all';
  label: string;
  sub?: string;
  icon?: string;
  image?: string;
  price?: number;
  listPrice?: number;
  commands: unknown[];
  queryParams?: Record<string, string | number>;
}

let nextId = 0;

/**
 * Header search box with live suggestions (ARIA combobox). Products come from
 * the existing `/products?search=` endpoint; categories and brands are matched
 * client-side from the cached nav lists. Enter without a highlighted option
 * falls back to the full shop search, exactly like before.
 */
@Component({
  selector: 'app-search-suggest',
  standalone: true,
  imports: [IwnCurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <form class="relative" role="search" (submit)="$event.preventDefault(); submit()">
      <span class="search-suggest__icon material-icons pointer-events-none absolute start-3.5 top-1/2 z-[1] -translate-y-1/2 !text-[20px]" aria-hidden="true">search</span>
      <input
        #box
        type="search"
        class="search-suggest__input ui-input ps-11 pe-4"
        [placeholder]="t('searchProductsNav')"
        [value]="shell.headerSearch()"
        (input)="onInput($any($event.target).value)"
        (focus)="onFocus()"
        (keydown)="onKey($event)"
        [attr.aria-label]="t('searchProductsNav')"
        role="combobox"
        aria-autocomplete="list"
        [attr.aria-expanded]="open()"
        [attr.aria-controls]="listId"
        [attr.aria-activedescendant]="active() >= 0 ? listId + '-' + active() : null"
        autocomplete="off"
        enterkeyhint="search"
        name="q"
      />

      @if (open()) {
        <div class="search-suggest__panel absolute inset-x-0 top-[calc(100%+0.5rem)] z-50 overflow-hidden rounded-2xl" [class.search-suggest__panel--inline]="inline()">
          @if (loading() && options().length <= 1) {
            <p class="m-0 flex items-center gap-2 px-4 py-4 text-sm text-ink-500">
              <span class="material-icons animate-spin !text-[18px]" aria-hidden="true">autorenew</span>{{ t('searchSuggestLoading') }}
            </p>
          }
          <ul [id]="listId" role="listbox" class="m-0 max-h-[min(70vh,28rem)] list-none overflow-y-auto p-1.5" [attr.aria-label]="t('searchProductsNav')">
            @for (opt of options(); track $index; let i = $index) {
              @if (i === 0 || options()[i - 1].kind !== opt.kind) {
                @if (opt.kind !== 'all') {
                  <li role="presentation" class="px-3 pb-1 pt-2.5 text-[0.68rem] font-bold uppercase tracking-wider text-ink-400">{{ groupLabel(opt.kind) }}</li>
                } @else {
                  <li role="presentation" class="mx-2 my-1 h-px bg-ink-200/70"></li>
                }
              }
              <li
                [id]="listId + '-' + i"
                role="option"
                [attr.aria-selected]="active() === i"
                class="search-suggest__opt flex cursor-pointer items-center gap-3 rounded-xl px-3 py-2"
                [class.search-suggest__opt--active]="active() === i"
                (mousedown)="$event.preventDefault()"
                (click)="choose(opt)"
                (mouseenter)="active.set(i)"
              >
                @if (opt.kind === 'product') {
                  <span class="relative h-11 w-11 shrink-0 overflow-hidden rounded-lg bg-stage">
                    @if (opt.image) {
                      <img [src]="opt.image" alt="" width="44" height="44" loading="lazy" class="h-full w-full object-contain p-1" />
                    }
                  </span>
                } @else {
                  <span class="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-brand-50 text-brand-700">
                    <span class="material-icons !text-[19px]" aria-hidden="true">{{ opt.icon }}</span>
                  </span>
                }
                <span class="min-w-0 flex-1">
                  <span class="block truncate text-sm font-semibold text-ink-900">{{ opt.label }}</span>
                  @if (opt.sub) {
                    <span class="block truncate text-xs text-ink-500">{{ opt.sub }}</span>
                  }
                </span>
                @if (opt.price !== undefined) {
                  <span class="shrink-0 text-end text-sm font-bold tabular-nums" [class.text-citrus]="(opt.listPrice ?? 0) > opt.price" [class.text-ink-900]="(opt.listPrice ?? 0) <= opt.price">
                    {{ opt.price | iwnCurrency }}
                  </span>
                }
              </li>
            }
          </ul>
          @if (!loading() && products().length === 0 && options().length <= 1) {
            <p class="m-0 px-4 pb-4 text-sm text-ink-500">{{ t('searchSuggestNone') }}</p>
          }
        </div>
      }
    </form>
  `,
  styles: `
    .search-suggest__input {
      /* Explicit so the global .ui-input padding can't push text under the icon. */
      padding-inline-start: 2.85rem;
      padding-inline-end: 1rem;
      border-radius: 999px;
      min-height: 2.75rem;
      background: rgb(var(--rgb-ink-50));
      border-color: transparent;
      transition: background-color 0.15s ease, border-color 0.15s ease, box-shadow 0.15s ease;
    }
    .search-suggest__icon { color: rgb(var(--rgb-ink-500)); line-height: 1; }
    form:focus-within .search-suggest__icon { color: rgb(var(--rgb-brand-600)); }
    .search-suggest__input:hover { border-color: rgb(var(--rgb-ink-200)); }
    .search-suggest__input:focus {
      background: rgb(var(--rgb-surface));
      border-color: rgb(var(--rgb-brand-400));
      box-shadow: var(--focus-ring);
    }
    .search-suggest__panel {
      background: rgb(var(--rgb-surface-raised));
      border: 1px solid rgb(var(--rgb-ink-200) / 0.8);
      box-shadow: var(--shadow-overlay);
      animation: suggest-in 0.18s var(--ease-out) both;
    }
    .search-suggest__panel--inline {
      position: static;
      margin-top: 0.75rem;
      box-shadow: none;
    }
    .search-suggest__opt { transition: background-color 0.1s ease; }
    .search-suggest__opt--active { background: rgb(var(--rgb-brand-50)); }
    @keyframes suggest-in { from { opacity: 0; transform: translateY(-4px); } }
  `,
})
export class CustomerSearchSuggestComponent {
  /** Render the panel in normal flow (mobile search sheet) instead of floating. */
  readonly inline = input(false);

  protected readonly shell = inject(CustomerShellState);
  private readonly catalogue = inject(CatalogueService);
  private readonly flashSales = inject(FlashSaleService);
  private readonly nav = inject(StorefrontNavService);
  private readonly locale = inject(LocaleService);
  private readonly router = inject(Router);
  private readonly host = inject(ElementRef<HTMLElement>);
  private readonly box = viewChild<ElementRef<HTMLInputElement>>('box');

  protected readonly listId = `search-suggest-${nextId++}`;
  protected readonly focused = signal(false);
  protected readonly loading = signal(false);
  protected readonly products = signal<ProductListItem[]>([]);
  /** The API found no product with every searched word. */
  private readonly closest = signal(false);
  private readonly flashPrices = signal<FlashSaleProductPrice[]>([]);
  protected readonly active = signal(-1);
  private readonly query$ = new Subject<string>();

  private readonly term = computed(() => this.shell.headerSearch().trim());

  protected readonly options = computed<Suggestion[]>(() => {
    const q = this.term();
    if (q.length < 2) return [];
    const pick = (en: string, ar: string) => this.locale.pick(en, ar || en);

    const categories: Suggestion[] = this.nav
      .categories()
      .filter((c) => hasSearchWords(`${c.name} ${c.nameAr}`, q))
      .slice(0, 3)
      .map((c) => ({ kind: 'category', label: pick(c.name, c.nameAr), icon: categoryIcon(c), commands: ['/shop'], queryParams: { categoryId: c.id } }));

    const brands: Suggestion[] = this.nav
      .brands()
      .filter((b) => hasSearchWords(`${b.name} ${b.nameAr}`, q))
      .slice(0, 3)
      .map((b) => ({ kind: 'brand', label: pick(b.name, b.nameAr), icon: 'verified', commands: ['/shop'], queryParams: { brandId: b.id } }));

    const products: Suggestion[] = withFlashPrices(this.products(), this.flashPrices()).map((p) => ({
      kind: 'product',
      label: pick(p.title, p.titleAr),
      sub: this.productGroup(p),
      image: p.imageUrl ? this.catalogue.resolveImageUrl(p.imageUrl, 44) : '',
      price: p.price,
      listPrice: p.listPrice,
      commands: ['/product', p.slug],
    }));

    return [
      ...products,
      ...categories,
      ...brands,
      { kind: 'all', label: this.t('searchSuggestSeeAll').replace('{q}', q), icon: 'manage_search', commands: ['/shop'], queryParams: { search: q } },
    ];
  });

  /** The brand, or the category of a product without one. */
  private productGroup(p: ProductListItem): string | undefined {
    if (p.brandName) return this.locale.pick(p.brandName, p.brandNameAr);
    const category = this.nav.categories().find((c) => c.id === p.categoryId);
    return category ? this.locale.pick(category.name, category.nameAr) : p.categoryName;
  }

  protected readonly open = computed(() => this.focused() && this.term().length >= 2);

  constructor() {
    this.nav.ensureLoaded();
    this.query$
      .pipe(
        map((q) => q.trim()),
        debounceTime(250),
        distinctUntilChanged(),
        tap((q) => this.loading.set(q.length >= 2)),
        switchMap((q) =>
          q.length < 2
            ? of([] as ProductListItem[])
            : forkJoin([
                this.catalogue.listProducts({ search: q, pageSize: 6 }).pipe(
                  tap((r) => this.closest.set(!!r.closestMatches)),
                  map((r) => r.items ?? []),
                  catchError(() => of([] as ProductListItem[])),
                ),
                this.flashSales.listProductPrices().pipe(catchError(() => of([] as FlashSaleProductPrice[]))),
              ]).pipe(
                tap(([, flashPrices]) => this.flashPrices.set(flashPrices)),
                map(([items]) => items),
              ),
        ),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((items) => {
        this.products.set(items);
        this.loading.set(false);
        this.active.set(-1);
      });
  }

  protected t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  protected groupLabel(kind: Suggestion['kind']): string {
    return kind === 'product'
      ? this.t(this.closest() ? 'searchSuggestClosest' : 'searchSuggestProducts')
      : kind === 'category'
        ? this.t('searchSuggestCategories')
        : this.t('searchSuggestBrands');
  }

  protected onInput(value: string): void {
    this.shell.headerSearch.set(value);
    this.focused.set(true);
    this.query$.next(value);
  }

  protected onFocus(): void {
    this.focused.set(true);
    if (this.term().length >= 2) this.query$.next(this.term());
  }

  protected onKey(event: KeyboardEvent): void {
    const count = this.options().length;
    if (event.key === 'ArrowDown' && count) {
      event.preventDefault();
      this.focused.set(true);
      this.active.update((i) => (i + 1) % count);
    } else if (event.key === 'ArrowUp' && count) {
      event.preventDefault();
      this.active.update((i) => (i <= 0 ? count - 1 : i - 1));
    } else if (event.key === 'Escape') {
      if (this.open()) {
        event.stopPropagation();
        this.focused.set(false);
      }
    }
  }

  protected submit(): void {
    const opt = this.active() >= 0 ? this.options()[this.active()] : null;
    if (opt) {
      this.choose(opt);
      return;
    }
    this.focused.set(false);
    this.box()?.nativeElement.blur();
    this.shell.submitSearch();
  }

  protected choose(opt: Suggestion): void {
    this.focused.set(false);
    this.active.set(-1);
    this.box()?.nativeElement.blur();
    if (opt.kind !== 'all') this.shell.headerSearch.set('');
    this.shell.closeOverlays();
    void this.router.navigate(opt.commands as string[], { queryParams: opt.queryParams });
  }

  focus(): void {
    this.box()?.nativeElement.focus();
  }

  @HostListener('document:pointerdown', ['$event'])
  protected onOutside(event: PointerEvent): void {
    if (!this.host.nativeElement.contains(event.target as Node)) this.focused.set(false);
  }
}
