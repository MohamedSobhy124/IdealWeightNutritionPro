import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Brand } from '../../../core/models/catalogue.models';
import { CatalogueService } from '../../../core/services/catalogue.service';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';
import { RevealOnScrollDirective } from '../../../shared/directives/reveal-on-scroll.directive';

/** Brands band: logo when uploaded, styled wordmark otherwise. */
@Component({
  selector: 'app-home-brands',
  standalone: true,
  imports: [RouterLink, RevealOnScrollDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './home-brands.component.html',
  styleUrl: './home-brands.component.css',
})
export class HomeBrandsComponent {
  protected readonly locale = inject(LocaleService);
  protected readonly catalogue = inject(CatalogueService);
  readonly brands = input<Brand[]>([]);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
