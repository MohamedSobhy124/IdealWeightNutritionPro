import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ServiceSubscriptionSummary } from '../../../core/models/service.models';
import { CatalogueService } from '../../../core/services/catalogue.service';
import { UiPriceComponent, UiSectionHeaderComponent } from '../../../shared/ui';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';
import { RevealOnScrollDirective } from '../../../shared/directives/reveal-on-scroll.directive';

/** Wellness services cards with real price / offer price. */
@Component({
  selector: 'app-home-services',
  standalone: true,
  imports: [RouterLink, UiPriceComponent, UiSectionHeaderComponent, RevealOnScrollDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './home-services.component.html',
  styleUrl: './home-services.component.css',
})
export class HomeServicesComponent {
  protected readonly locale = inject(LocaleService);
  protected readonly catalogue = inject(CatalogueService);
  readonly services = input<ServiceSubscriptionSummary[]>([]);

  serviceTitle(service: ServiceSubscriptionSummary): string {
    return this.locale.pick(service.title, service.titleAr);
  }

  serviceLead(service: ServiceSubscriptionSummary): string {
    return this.locale.pick(service.description ?? '', service.descriptionAr);
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
