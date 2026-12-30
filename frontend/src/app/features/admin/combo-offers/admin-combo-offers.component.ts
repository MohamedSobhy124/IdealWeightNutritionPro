import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { IwnDatePipe } from '../../../core/pipes/iwn-date.pipe';
import { AdminComboOfferListItem } from '../../../core/models/admin-combo-offer.models';
import { AdminComboOfferService } from '../../../core/services/admin-combo-offer.service';
import { CatalogueService } from '../../../core/services/catalogue.service';
import {
  UiActionMenuComponent,
  UiBadgeComponent,
  UiCellDirective,
  UiDataTableComponent,
  UiPageHeaderComponent,
  type UiTableColumn,
} from '../../../shared/ui';
import { CampaignListPage } from '../campaign-list-page';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    RouterLink,
    DecimalPipe,
    IwnCurrencyPipe,
    IwnDatePipe,
    UiPageHeaderComponent,
    UiDataTableComponent,
    UiCellDirective,
    UiBadgeComponent,
    UiActionMenuComponent,
  ],
  templateUrl: './admin-combo-offers.component.html',
  styleUrl: './admin-combo-offers.component.css',
})
export class AdminComboOffersComponent extends CampaignListPage<AdminComboOfferListItem> {
  protected readonly api = inject(AdminComboOfferService);
  protected readonly path = '/admin/combo-offers';
  protected readonly loadError = 'loadComboOffersError';
  protected readonly confirmDelete = 'confirmDeleteComboOffer';
  readonly catalogue = inject(CatalogueService);

  protected fetch() {
    return this.api.list(true);
  }

  displayName(item: AdminComboOfferListItem): string {
    return this.locale.pick(item.name, item.nameAr ?? item.name);
  }

  get cols(): UiTableColumn[] {
    return [
      {
        key: 'title', header: this.t('title'), sortable: true, mobile: 'primary', hideable: false,
        value: (row) => this.displayName(row as unknown as AdminComboOfferListItem),
        searchText: (row) => `${row['name']} ${row['nameAr'] ?? ''}`,
      },
      { key: 'comboPrice', header: this.t('comboPrice'), align: 'end' },
      { key: 'dates', header: this.t('promoDates'), hideOnMobile: true },
      { key: 'itemCount', header: this.t('items'), align: 'end' },
      { key: 'status', header: this.t('productStatus') },
      { key: 'actions', header: '', noExport: true, hideable: false, width: '3.5rem', align: 'end', mobile: 'actions' },
    ];
  }
}
