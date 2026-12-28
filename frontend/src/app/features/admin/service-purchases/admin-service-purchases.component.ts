import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Params, RouterLink } from '@angular/router';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { IwnDatePipe } from '../../../core/pipes/iwn-date.pipe';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import {
  AdminServicePurchaseListItem,
  AdminServicePurchaseStatistics,
} from '../../../core/models/admin-service-purchase.models';
import { AdminServicePurchaseService } from '../../../core/services/admin-service-purchase.service';
import { LocaleService } from '../../../core/services/locale.service';
import { ListQuery } from '../../../core/utils/list-query';
import { statusLabel } from '../../../core/utils/status-label';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import {
  statusVariant,
  UiBadgeComponent,
  UiCellDirective,
  UiDataTableComponent,
  UiFilterBarComponent,
  UiPageHeaderComponent,
  type UiTableColumn,
} from '../../../shared/ui';
import { PagedListPage } from '../paged-list-page';
import { SERVICE_PAYMENT_STATUSES, SERVICE_STATUSES } from './service-purchase-status';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    RouterLink,
    IwnDatePipe,
    IwnCurrencyPipe,
    FormsModule,
    UiPageHeaderComponent,
    UiDataTableComponent,
    UiCellDirective,
    UiBadgeComponent,
    UiFilterBarComponent,
    ],
  templateUrl: './admin-service-purchases.component.html',
  styleUrl: './admin-service-purchases.component.css',
})
export class AdminServicePurchasesComponent extends PagedListPage<AdminServicePurchaseListItem> implements OnInit {
  private readonly purchasesApi = inject(AdminServicePurchaseService);
  readonly locale = inject(LocaleService);

  private readonly toast = inject(UiToastService);

  readonly stats = signal<AdminServicePurchaseStatistics | null>(null);
  readonly exporting = signal(false);

  /** What stands in the filter form; it counts once Search is pressed. */
  form = { paymentStatus: '', serviceStatus: '', dateFrom: '', dateTo: '', search: '' };
  private applied = { ...this.form };

  readonly paymentStatusOptions = SERVICE_PAYMENT_STATUSES;
  readonly serviceStatusOptions = SERVICE_STATUSES;
  readonly statusVariant = statusVariant;

  statusText(status: string): string {
    return statusLabel(status, (key: UiKey) => this.locale.pick(UI[key].en, UI[key].ar));
  }

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  get cols(): UiTableColumn[] {
    return [
      { key: 'id', header: this.t('returnId'), sortable: true },
      {
        key: 'serviceTitle',
        header: this.t('reviewService'),
        value: (row) => this.locale.pick(row['serviceTitle'] as string, row['serviceTitleAr'] as string),
      },
      { key: 'customerName', header: this.t('customer') },
      { key: 'totalAmount', header: this.t('totalLabel'), sortable: true, align: 'end', hideOnMobile: true },
      { key: 'amountPaid', header: this.t('amountPaid'), align: 'end', hideOnMobile: true },
      { key: 'paymentStatus', header: this.t('paymentStatus') },
      { key: 'serviceStatus', header: this.t('serviceStatus'), hideOnMobile: true },
      { key: 'purchaseDate', header: this.t('date'), hideOnMobile: true },
      { key: 'actions', header: this.t('actions'), noExport: true },
    ];
  }

  ngOnInit(): void {
    this.pageSize.set(25);
    this.restore(['id', 'totalAmount']);
    const value = (key: string) => this.url.params.get(key) ?? '';
    this.applied = {
      paymentStatus: value('paymentStatus'),
      serviceStatus: value('serviceStatus'),
      dateFrom: value('dateFrom'),
      dateTo: value('dateTo'),
      search: this.search,
    };
    this.form = { ...this.applied };
    this.loadStats();
    this.load();
  }

  loadStats(): void {
    this.purchasesApi.getStatistics().subscribe({
      next: (stats) => this.stats.set(stats),
    });
  }

  protected fetch(query: ListQuery) {
    return this.purchasesApi.list({ ...this.applied, ...query });
  }

  protected loadErrorText(): string {
    return this.t('loadServicePurchasesError');
  }

  protected urlFilters(): Params {
    const { paymentStatus, serviceStatus, dateFrom, dateTo } = this.applied;
    return { paymentStatus, serviceStatus, dateFrom, dateTo };
  }

  applyFilters(): void {
    this.applied = { ...this.form };
    this.search = this.applied.search;
    this.reload();
  }

  clearFilters(): void {
    this.form = { paymentStatus: '', serviceStatus: '', dateFrom: '', dateTo: '', search: '' };
    this.applyFilters();
  }

  exportCsv(): void {
    this.exporting.set(true);
    this.purchasesApi
      .exportCsv(this.applied)
      .subscribe({
        next: (blob) => {
          const url = URL.createObjectURL(blob);
          const anchor = document.createElement('a');
          anchor.href = url;
          anchor.download = `service-purchases-${new Date().toISOString().slice(0, 10)}.csv`;
          anchor.click();
          URL.revokeObjectURL(url);
          this.exporting.set(false);
        },
        error: (err) => {
          this.toast.failure(err, this.t('exportFailed'));
          this.exporting.set(false);
        },
      });
  }
}
