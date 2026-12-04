import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Category } from '../../../core/models/catalogue.models';
import { ResolvedShopGoal } from '../../../core/utils/shop-goals';
import { UiSectionHeaderComponent } from '../../../shared/ui';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';
import { RevealOnScrollDirective } from '../../../shared/directives/reveal-on-scroll.directive';

/** Shop by goal: goals resolved to real categories by the parent. */
@Component({
  selector: 'app-home-goals',
  standalone: true,
  imports: [RouterLink, UiSectionHeaderComponent, RevealOnScrollDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './home-goals.component.html',
  styleUrl: './home-goals.component.css',
})
export class HomeGoalsComponent {
  protected readonly locale = inject(LocaleService);
  readonly goals = input<ResolvedShopGoal[]>([]);

  categoryName(c: Category): string {
    return this.locale.pick(c.name, c.nameAr || c.name);
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
