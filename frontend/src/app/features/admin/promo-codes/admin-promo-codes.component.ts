import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IwnDatePipe } from '../../../core/pipes/iwn-date.pipe';
import { AdminPromoCodeListItem } from '../../../core/models/admin-promo.models';
import { AdminPromoService } from '../../../core/services/admin-promo.service';
import { formatIwnCurrency } from '../../../core/utils/iwn-currency';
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
  templateUrl: './admin-promo-codes.component.html',
  styleUrl: './admin-promo-codes.component.css',
})
export class AdminPromoCodesComponent extends CampaignListPage<AdminPromoCodeListItem> {
  protected readonly api = inject(AdminPromoService);
  protected readonly path = '/admin/promo-codes';
  protected readonly loadError = 'loadPromoCodesError';
  protected readonly confirmDelete = 'confirmDeletePromo';

  protected fetch() {
    return this.api.list();
  }

  displayName(item: AdminPromoCodeListItem): string {
    return item.code;
  }

  discountLabel(item: AdminPromoCodeListItem): string {
    const type = String(item.discountType);
    if (type === 'Percentage' || type === '1') {
      return `${item.discountValue}%`;
    }
    return formatIwnCurrency(item.discountValue, this.locale);
  }

  get cols(): UiTableColumn[] {
    return [
      { key: 'code', header: this.t('promoCode'), sortable: true, mobile: 'primary', hideable: false },
      { key: 'description', header: this.t('description'), sortable: true, hiddenByDefault: true },
      { key: 'discount', header: this.t('promoDiscount'), noExport: true },
      { key: 'dates', header: this.t('promoDates'), noExport: true },
      { key: 'usage', header: this.t('promoUsage'), align: 'end' },
      { key: 'status', header: this.t('productStatus') },
      { key: 'actions', header: '', noExport: true, hideable: false, width: '3.5rem', align: 'end', mobile: 'actions' },
    ];
  }
}
