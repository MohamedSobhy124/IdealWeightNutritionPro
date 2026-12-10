import { NgTemplateOutlet, isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, PLATFORM_ID, TemplateRef, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { of } from 'rxjs';
import { catchError, map } from 'rxjs/operators';
import { Category, ProductListItem } from '../../../core/models/catalogue.models';
import { ResolvedShopGoal } from '../../../core/utils/shop-goals';
import { UiProductRailComponent, UiSkeletonComponent } from '../../../shared/ui';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';
import { CatalogueService } from '../../../core/services/catalogue.service';

/**
 * Shop by goal: pick a goal (resolved to a real category by the parent) and
 * its in-stock products load into a rail below, using the home page's own
 * product-card template so cards look identical everywhere on the page.
 */
@Component({
  selector: 'app-home-goals',
  standalone: true,
  imports: [RouterLink, NgTemplateOutlet, UiProductRailComponent, UiSkeletonComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './home-goals.component.html',
  styleUrl: './home-goals.component.css',
})
export class HomeGoalsComponent {
  protected readonly locale = inject(LocaleService);
  private readonly catalogue = inject(CatalogueService);
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  readonly goals = input<ResolvedShopGoal[]>([]);
  readonly cardTemplate = input<TemplateRef<{ $implicit: ProductListItem }> | null>(null);

  protected readonly tones = ['sky', 'berry', 'sun', 'violet'];
  protected readonly selected = signal<ResolvedShopGoal | null>(null);
  protected readonly loadingKey = signal<string | null>(null);
  /** Products per goal key, so switching back is instant. */
  private readonly cache = signal<Record<string, ProductListItem[]>>({});

  constructor() {
    // Preselect the first goal in the browser (SSR keeps the page lean).
    effect(() => {
      const goals = this.goals();
      if (!this.isBrowser || this.selected() || goals.length < 2) return;
      this.select(goals[0]);
    });
  }

  protected select(goal: ResolvedShopGoal): void {
    this.selected.set(goal);
    if (this.cache()[goal.key] || this.loadingKey() === goal.key) return;
    this.loadingKey.set(goal.key);
    this.catalogue
      .listProducts({ categoryId: goal.category.id, availability: 'instock', sortBy: 'trending', page: 1, pageSize: 12 })
      .pipe(
        map((res) => res.items ?? []),
        catchError(() => of([] as ProductListItem[])),
      )
      .subscribe((items) => {
        this.cache.update((c) => ({ ...c, [goal.key]: items }));
        if (this.loadingKey() === goal.key) this.loadingKey.set(null);
      });
  }

  /** Arrow keys move between goals (mirrored in RTL). */
  protected onKey(event: KeyboardEvent): void {
    const goals = this.goals();
    const index = goals.findIndex((g) => g.key === this.selected()?.key);
    const rtl = (event.target as HTMLElement).closest('[dir="rtl"]') !== null;
    let next: number;
    if (event.key === 'ArrowRight') next = index + (rtl ? -1 : 1);
    else if (event.key === 'ArrowLeft') next = index + (rtl ? 1 : -1);
    else return;
    event.preventDefault();
    next = (next + goals.length) % goals.length;
    this.select(goals[next]);
    const list = (event.target as HTMLElement).parentElement;
    queueMicrotask(() => (list?.children[next] as HTMLElement | undefined)?.focus());
  }

  protected productsFor(key: string): ProductListItem[] {
    return this.cache()[key] ?? [];
  }

  categoryName(c: Category): string {
    return this.locale.pick(c.name, c.nameAr || c.name);
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
