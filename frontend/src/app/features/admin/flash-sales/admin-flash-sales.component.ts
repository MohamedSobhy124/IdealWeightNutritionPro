import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IwnDatePipe } from '../../../core/pipes/iwn-date.pipe';
import { AdminFlashSaleListItem } from '../../../core/models/admin-flash-sale.models';
import { AdminFlashSaleService } from '../../../core/services/admin-flash-sale.service';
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
    IwnDatePipe,
    UiPageHeaderComponent,
    UiDataTableComponent,
    UiCellDirective,
    UiBadgeComponent,
    UiActionMenuComponent,
  ],
  templateUrl: './admin-flash-sales.component.html',
  styleUrl: './admin-flash-sales.component.css',
})
export class AdminFlashSalesComponent extends CampaignListPage<AdminFlashSaleListItem> {
  protected readonly api = inject(AdminFlashSaleService);
  protected readonly path = '/admin/flash-sales';
  protected readonly loadError = 'loadFlashSalesError';
  protected readonly confirmDelete = 'confirmDeleteFlashSale';
  readonly catalogue = inject(CatalogueService);

  protected fetch() {
    return this.api.list(true);
  }

  displayName(item: AdminFlashSaleListItem): string {
    return this.locale.pick(item.name, item.nameAr ?? item.name);
  }

  get cols(): UiTableColumn[] {
    return [
      {
        key: 'title', header: this.t('title'), sortable: true, mobile: 'primary', hideable: false,
        value: (row) => this.displayName(row as unknown as AdminFlashSaleListItem),
        searchText: (row) => `${row['name']} ${row['nameAr'] ?? ''}`,
      },
      { key: 'dates', header: this.t('promoDates'), hideOnMobile: true },
      { key: 'itemCount', header: this.t('items'), align: 'end' },
      { key: 'status', header: this.t('productStatus') },
      { key: 'actions', header: '', noExport: true, hideable: false, width: '3.5rem', align: 'end', mobile: 'actions' },
    ];
  }
}
