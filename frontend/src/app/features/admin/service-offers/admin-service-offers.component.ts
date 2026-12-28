import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { IwnDatePipe } from '../../../core/pipes/iwn-date.pipe';
import { AdminServiceOfferListItem } from '../../../core/models/admin-service-offer.models';
import { AdminServiceOfferService } from '../../../core/services/admin-service-offer.service';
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
  templateUrl: './admin-service-offers.component.html',
  styleUrl: './admin-service-offers.component.css',
})
export class AdminServiceOffersComponent extends CampaignListPage<AdminServiceOfferListItem> {
  protected readonly api = inject(AdminServiceOfferService);
  protected readonly path = '/admin/service-offers';
  protected readonly loadError = 'loadServiceOffersError';
  protected readonly confirmDelete = 'confirmDeleteServiceOffer';
  readonly filterServiceId = signal(Number(inject(ActivatedRoute).snapshot.queryParamMap.get('serviceSubscriptionId')) || null);

  protected fetch() {
    return this.api.list(this.filterServiceId() ?? undefined);
  }

  displayName(item: AdminServiceOfferListItem): string {
    return this.locale.pick(item.serviceTitle, item.serviceTitleAr);
  }

  clearServiceFilter(): void {
    this.filterServiceId.set(null);
    this.load();
  }

  discountLabel(item: AdminServiceOfferListItem): string {
    const type = String(item.discountType);
    if (type === 'Percentage' || type === '1') {
      return `${item.discountValue}%`;
    }
    return formatIwnCurrency(item.discountValue, this.locale);
  }

  get cols(): UiTableColumn[] {
    return [
      {
        key: 'serviceTitle',
        header: this.t('reviewService'),
        value: (row) => this.displayName(row as unknown as AdminServiceOfferListItem),
        sortable: true,
      },
      { key: 'promoCode', header: this.t('promoCode'), hideOnMobile: true },
      { key: 'discount', header: this.t('promoDiscount') },
      { key: 'dates', header: this.t('promoDates'), hideOnMobile: true },
      { key: 'status', header: this.t('productStatus') },
      { key: 'actions', header: '', noExport: true, hideable: false, width: '3.5rem', align: 'end', mobile: 'actions' },
    ];
  }
}
