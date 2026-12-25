import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IwnDatePipe } from '../../core/pipes/iwn-date.pipe';
import { CatalogueService } from '../../core/services/catalogue.service';
import { ComboOfferService } from '../../core/services/combo-offer.service';
import { LocaleService } from '../../core/services/locale.service';
import { SeoService } from '../../core/services/seo.service';
import { itemListSchema } from '../../core/seo/structured-data';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { ComboOfferSummary } from '../../core/models/combo-offer.models';
import { FlashSaleCountdownComponent } from './flash-sale-countdown.component';

import { UiBadgeComponent, UiEmptyStateComponent, UiLoadErrorComponent, UiPageHeaderComponent, UiSkeletonComponent } from '../../shared/ui';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [RouterLink, IwnDatePipe, DecimalPipe, IwnCurrencyPipe, FlashSaleCountdownComponent, UiPageHeaderComponent, UiSkeletonComponent, UiEmptyStateComponent, UiLoadErrorComponent, UiBadgeComponent],
  templateUrl: './combo-offer-list.component.html',
  styleUrl: './combo-offer-list.component.css',
})
export class ComboOfferListComponent implements OnInit {
  readonly catalogue = inject(CatalogueService);
  private readonly combosApi = inject(ComboOfferService);
  readonly locale = inject(LocaleService);
  private readonly seo = inject(SeoService);

  readonly combos = signal<ComboOfferSummary[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  comboName(combo: ComboOfferSummary): string {
    return this.locale.pick(combo.name, combo.nameAr ?? '');
  }

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.combosApi.listActive().subscribe({
      next: (combos) => {
        this.combos.set(combos);
        this.loading.set(false);
        this.seo.setStructuredData(
          'combo-list',
          itemListSchema(
            this.t('comboOffers'),
            combos.map((combo) => ({
              name: this.comboName(combo),
              url: this.seo.localizedUrl(`/combos/${combo.id}`),
              image: this.seo.absoluteImageUrl(combo.imageUrl),
            }))
          )
        );
      },
      error: () => {
        this.error.set(this.t('combosLoadError'));
        this.loading.set(false);
      },
    });
  }
}
