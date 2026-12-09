import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Brand } from '../../../core/models/catalogue.models';
import { CatalogueService } from '../../../core/services/catalogue.service';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';
import { RevealOnScrollDirective } from '../../../shared/directives/reveal-on-scroll.directive';

/**
 * Brands band: two auto-scrolling logo rows (opposite directions) that pause
 * on hover/focus. Reduced motion shows one static wrapped row instead.
 */
@Component({
  selector: 'app-home-brands',
  standalone: true,
  imports: [RouterLink, NgTemplateOutlet, RevealOnScrollDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './home-brands.component.html',
  styleUrl: './home-brands.component.css',
})
export class HomeBrandsComponent {
  protected readonly locale = inject(LocaleService);
  protected readonly catalogue = inject(CatalogueService);
  readonly brands = input<Brand[]>([]);

  /** Two rows, each repeated to at least 8 tiles so the loop fills wide screens. */
  protected readonly rows = computed(() => {
    const all = this.brands();
    if (all.length === 0) return [];
    const half = Math.ceil(all.length / 2);
    const split = all.length >= 6 ? [all.slice(0, half), all.slice(half)] : [all, [...all].reverse()];
    return split.map((row) => {
      const filled: Brand[] = [];
      while (filled.length < 8) filled.push(...row);
      return filled;
    });
  });

  protected name(brand: Brand): string {
    return this.locale.pick(brand.name, brand.nameAr || brand.name);
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
