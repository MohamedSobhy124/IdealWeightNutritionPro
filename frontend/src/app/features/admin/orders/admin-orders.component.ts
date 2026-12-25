import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Params, RouterLink } from '@angular/router';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { IwnDatePipe } from '../../../core/pipes/iwn-date.pipe';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { AdminOrderListItem, AdminOrderStatistics } from '../../../core/models/admin-order.models';
import { AdminOrderService } from '../../../core/services/admin-order.service';
import { AuthService } from '../../../core/services/auth.service';
import { LocaleService } from '../../../core/services/locale.service';
import { ListQuery } from '../../../core/utils/list-query';
import { statusLabel } from '../../../core/utils/status-label';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import {
  statusVariant,
  UiActionMenuComponent,
  UiBadgeComponent,
  UiCellDirective,
  UiDataTableComponent,
  UiPageHeaderComponent,
  type UiBadgeVariant,
  type UiMenuItem,
  type UiTableColumn,
  type UiTableFilterChip,
  type UiTableTab,
} from '../../../shared/ui';
import { PagedListPage } from '../paged-list-page';
import { apiErrorMessage } from '../../../core/utils/api-error';

/** Status tabs: API filter value ('' = all) and the statistics field that counts it. The API groups the rarer statuses. */
const STATUS_TABS: { value: string; label: AdminUiKey; stat: keyof AdminOrderStatistics }[] = [
  { value: '', label: 'filterAll', stat: 'all' },
  { value: 'ReadyToProcess', label: 'readyToProcess', stat: 'readyToProcess' },
  { value: 'Pending', label: 'filterPending', stat: 'pending' },
  { value: 'Paid', label: 'filterPaid', stat: 'approved' },
  { value: 'Processing', label: 'filterProcessing', stat: 'processing' },
  { value: 'Shipped', label: 'filterShipped', stat: 'shipped' },
  { value: 'Delivered', label: 'filterDelivered', stat: 'delivered' },
  { value: 'Cancelled', label: 'filterCancelled', stat: 'cancelled' },
  { value: 'Returned', label: 'filterReturned', stat: 'returned' },
];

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
    UiActionMenuComponent,
  ],
  templateUrl: './admin-orders.component.html',
  styleUrl: './admin-orders.component.css',
})
export class AdminOrdersComponent extends PagedListPage<AdminOrderListItem> implements OnInit {
  private readonly ordersApi = inject(AdminOrderService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(UiToastService);
  readonly locale = inject(LocaleService);

  readonly isAdmin = computed(() => this.auth.profile()?.roles.includes('Admin') ?? false);
  readonly stats = signal<AdminOrderStatistics | null>(null);
  readonly exporting = signal(false);
  readonly exportingProfits = signal(false);
  readonly filtersOpen = signal(false);

  readonly status = signal('');
  /** Applied (not draft) secondary filters. */
  readonly applied = signal({ paymentStatus: '', paymentMethod: '', dateFrom: '', dateTo: '' });

  // Draft values bound to the filter panel; copied to `applied` on Apply.
  paymentStatus = '';
  paymentMethod = '';
  dateFrom = '';
  dateTo = '';

  readonly paymentStatusOptions = [
    'Pending', 'Paid', 'Authorized', 'ApprovedForDelayedPayment', 'PartiallyRefunded', 'Refunded', 'Rejected', 'Cancelled',
  ];
  readonly paymentMethodOptions = ['COD', 'Geidea', 'Tamara', 'Tabby'];

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  statusText(status: string): string {
    return statusLabel(status, (key: UiKey) => this.locale.pick(UI[key].en, UI[key].ar));
  }

  get cols(): UiTableColumn[] {
    return [
      { key: 'id', header: this.t('orderNumber'), sortable: true, mobile: 'primary', hideable: false },
      { key: 'customerName', header: this.t('customer'), mobile: 'secondary' },
      { key: 'city', header: this.t('city'), hideOnMobile: true },
      { key: 'orderStatus', header: this.t('productStatus') },
      { key: 'paymentStatus', header: this.t('payment') },
      { key: 'orderTotal', header: this.t('totalLabel'), align: 'end', sortable: true },
    ];
  }

  readonly tabs = computed<UiTableTab[]>(() => {
    const s = this.stats();
    this.locale.isArabic();
    return STATUS_TABS.map((tab) => ({ value: tab.value, label: this.t(tab.label), count: s ? s[tab.stat] : null }));
  });

  readonly subtitle = computed(() => {
    const s = this.stats();
    if (!s) return `${this.totalCount()} ${this.t('ordersSubtitle')}`;
    return s.readyToProcess ? `${s.all} ${this.t('ordersSubtitle')} · ${s.readyToProcess} ${this.t('toProcess')}` : `${s.all} ${this.t('ordersSubtitle')}`;
  });

  readonly chips = computed<UiTableFilterChip[]>(() => {
    const a = this.applied();
    const list: UiTableFilterChip[] = [];
    if (a.paymentStatus) list.push({ key: 'paymentStatus', label: `${this.t('paymentStatus')}: ${this.statusText(a.paymentStatus)}` });
    if (a.paymentMethod) list.push({ key: 'paymentMethod', label: `${this.t('paymentMethod')}: ${a.paymentMethod}` });
    if (a.dateFrom) list.push({ key: 'dateFrom', label: `${this.t('dateFrom')}: ${a.dateFrom}` });
    if (a.dateTo) list.push({ key: 'dateTo', label: `${this.t('dateTo')}: ${a.dateTo}` });
    return list;
  });

  readonly headerMenu = computed<UiMenuItem[]>(() => [
    {
      id: 'profits',
      label: this.exportingProfits() ? this.t('exporting') : this.t('exportProductProfits'),
      icon: 'insights',
      disabled: this.exportingProfits(),
      hidden: !this.isAdmin(),
    },
  ]);

  readonly statusVariant: (status: string) => UiBadgeVariant = statusVariant;

  ngOnInit(): void {
    if (!this.auth.profile()) this.auth.loadProfile().subscribe();
    this.pageSize.set(50);
    this.restore(['id', 'orderTotal']);
    const params = this.url.params;
    const value = (key: string) => params.get(key) ?? '';
    const st = value('status');
    if (STATUS_TABS.some((x) => x.value === st)) this.status.set(st);
    this.applied.set({
      paymentStatus: value('paymentStatus'),
      paymentMethod: value('paymentMethod'),
      dateFrom: value('dateFrom'),
      dateTo: value('dateTo'),
    });
    this.loadStats();
    this.load();
  }

  loadStats(): void {
    this.ordersApi.getStatistics().subscribe({ next: (stats) => this.stats.set(stats), error: () => this.stats.set(null) });
  }

  /** The filters that are on, as the list and its export both take them. */
  private filters() {
    const a = this.applied();
    return {
      status: this.status() || undefined,
      paymentStatus: a.paymentStatus || undefined,
      paymentMethod: a.paymentMethod || undefined,
      dateFrom: a.dateFrom || undefined,
      dateTo: a.dateTo || undefined,
    };
  }

  protected fetch(query: ListQuery) {
    return this.ordersApi.listOrders({ ...this.filters(), ...query });
  }

  protected loadErrorText(): string {
    return this.t('loadOrdersError');
  }

  protected urlFilters(): Params {
    return { status: this.status(), ...this.applied() };
  }

  onTab(value: string): void {
    this.status.set(value);
    this.reload();
  }

  toggleFilters(): void {
    const a = this.applied();
    this.paymentStatus = a.paymentStatus;
    this.paymentMethod = a.paymentMethod;
    this.dateFrom = a.dateFrom;
    this.dateTo = a.dateTo;
    this.filtersOpen.update((v) => !v);
  }

  applyFilters(): void {
    this.applied.set({
      paymentStatus: this.paymentStatus,
      paymentMethod: this.paymentMethod,
      dateFrom: this.dateFrom,
      dateTo: this.dateTo,
    });
    this.filtersOpen.set(false);
    this.reload();
  }

  removeFilter(key: string): void {
    this.applied.update((a) => ({ ...a, [key]: '' }));
    this.reload();
  }

  clearFilters(): void {
    this.applied.set({ paymentStatus: '', paymentMethod: '', dateFrom: '', dateTo: '' });
    this.paymentStatus = this.paymentMethod = this.dateFrom = this.dateTo = '';
    this.reload();
  }

  onHeaderAction(id: string): void {
    if (id === 'profits') this.exportProductProfits();
  }

  exportCsv(): void {
    this.exporting.set(true);
    this.ordersApi
      .exportCsv({ ...this.filters(), search: this.search || undefined })
      .subscribe({
        next: (blob) => {
          this.download(blob, `orders-${new Date().toISOString().slice(0, 10)}.csv`);
          this.exporting.set(false);
        },
        error: () => {
          this.toast.error(this.t('exportFailed'));
          this.exporting.set(false);
        },
      });
  }

  exportProductProfits(): void {
    this.exportingProfits.set(true);
    const a = this.applied();
    this.ordersApi
      .exportProductProfits({ dateFrom: a.dateFrom || undefined, dateTo: a.dateTo || undefined })
      .subscribe({
        next: (blob) => {
          this.download(blob, `product-profits-${new Date().toISOString().slice(0, 10)}.csv`);
          this.exportingProfits.set(false);
        },
        error: () => {
          this.toast.error(this.t('exportFailed'));
          this.exportingProfits.set(false);
        },
      });
  }

  private download(blob: Blob, name: string): void {
    const url = URL.createObjectURL(blob);
    const anchor = document.createElement('a');
    anchor.href = url;
    anchor.download = name;
    anchor.click();
    URL.revokeObjectURL(url);
  }

}
