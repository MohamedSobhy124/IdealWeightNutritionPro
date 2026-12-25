import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CatalogueService } from '../../core/services/catalogue.service';
import { FlashSaleService } from '../../core/services/flash-sale.service';
import { LocaleService } from '../../core/services/locale.service';
import { SeoService } from '../../core/services/seo.service';
import { itemListSchema } from '../../core/seo/structured-data';
import { FlashSaleCountdownComponent } from './flash-sale-countdown.component';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { FlashSaleSummary } from '../../core/models/flash-sale.models';

import { UiBadgeComponent, UiEmptyStateComponent, UiLoadErrorComponent, UiPageHeaderComponent, UiSkeletonComponent } from '../../shared/ui';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [RouterLink, FlashSaleCountdownComponent, UiPageHeaderComponent, UiSkeletonComponent, UiEmptyStateComponent, UiLoadErrorComponent, UiBadgeComponent],
  templateUrl: './flash-sale-list.component.html',
  styleUrl: './flash-sale-list.component.css',
})
export class FlashSaleListComponent implements OnInit {
  readonly catalogue = inject(CatalogueService);
  private readonly flashSales = inject(FlashSaleService);
  readonly locale = inject(LocaleService);
  private readonly seo = inject(SeoService);

  readonly sales = signal<FlashSaleSummary[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  saleName(sale: FlashSaleSummary): string {
    return this.locale.pick(sale.name, sale.nameAr ?? '');
  }

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.flashSales.listActive().subscribe({
      next: (sales) => {
        this.sales.set(sales);
        this.loading.set(false);
        this.seo.setStructuredData(
          'flash-sale-list',
          itemListSchema(
            this.t('flashSales'),
            sales.map((sale) => ({
              name: this.saleName(sale),
              url: this.seo.localizedUrl(`/flash-sales/${sale.id}`),
              image: this.seo.absoluteImageUrl(sale.imageUrl),
            }))
          )
        );
      },
      error: () => {
        this.error.set(this.t('flashSalesLoadError'));
        this.loading.set(false);
      },
    });
  }
}
