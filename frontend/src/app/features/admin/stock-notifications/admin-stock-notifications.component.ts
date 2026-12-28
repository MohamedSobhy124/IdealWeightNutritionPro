import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { Params, RouterLink } from '@angular/router';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import {
  AdminStockNotificationListItem,
  AdminStockNotificationService,
} from '../../../core/services/admin-stock-notification.service';
import { AuthService } from '../../../core/services/auth.service';
import { LocaleService } from '../../../core/services/locale.service';
import { IwnDatePipe } from '../../../core/pipes/iwn-date.pipe';
import { ListQuery } from '../../../core/utils/list-query';
import { UiConfirmService } from '../../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import {
  UiBadgeComponent,
  UiCellDirective,
  UiDataTableComponent,
  UiActionMenuComponent,
  UiPageHeaderComponent,
  type UiMenuItem,
  type UiTableColumn,
  type UiTableTab,
} from '../../../shared/ui';
import { PagedListPage } from '../paged-list-page';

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
  templateUrl: './admin-stock-notifications.component.html',
  styleUrl: './admin-stock-notifications.component.css',
})
export class AdminStockNotificationsComponent extends PagedListPage<AdminStockNotificationListItem> implements OnInit {
  private readonly api = inject(AdminStockNotificationService);
  private readonly auth = inject(AuthService);
  readonly locale = inject(LocaleService);
  private readonly confirmDialog = inject(UiConfirmService);
  private readonly toast = inject(UiToastService);

  /** The product pages are for administrators. */
  readonly isAdmin = computed(() => this.auth.profile()?.roles.includes('Admin') ?? false);
  /** waiting = active and not yet notified; active = all active; all = everything. */
  readonly view = signal<'waiting' | 'active' | 'all'>('waiting');
  readonly deactivatingId = signal<number | null>(null);

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  title(item: AdminStockNotificationListItem): string {
    return this.locale.pick(item.productTitle, item.productTitleAr);
  }

  readonly tabs = computed<UiTableTab[]>(() => {
    this.locale.isArabic();
    return [
      { value: 'waiting', label: this.t('waiting') },
      { value: 'active', label: this.t('activeOnly') },
      { value: 'all', label: this.t('filterAll') },
    ];
  });

  rowMenu(item: AdminStockNotificationListItem): UiMenuItem[] {
    return [
      { id: 'product', label: this.t('productLabel'), icon: 'inventory_2', link: ['/admin/products', item.productId], hidden: !this.isAdmin() },
      { id: 'deactivate', label: this.t('deactivate'), icon: 'notifications_off', danger: true, dividerBefore: this.isAdmin(), hidden: !item.isActive },
    ];
  }

  onRowAction(id: string, item: AdminStockNotificationListItem): void {
    if (id === 'deactivate') void this.deactivate(item);
  }

  onTab(value: string): void {
    this.view.set(value === 'all' || value === 'active' ? value : 'waiting');
    this.reload();
  }

  get cols(): UiTableColumn[] {
    return [
      { key: 'product', header: this.t('productLabel'), mobile: 'primary', hideable: false },
      { key: 'email', header: this.t('email'), mobile: 'secondary' },
      { key: 'phoneNumber', header: this.t('phone'), hideOnMobile: true },
      { key: 'createdDate', header: this.t('date'), hideOnMobile: true },
      { key: 'status', header: this.t('productStatus') },
      { key: 'actions', header: '', noExport: true, hideable: false, width: '3.5rem', align: 'end', mobile: 'actions' },
    ];
  }

  ngOnInit(): void {
    this.pageSize.set(25);
    this.restore([]);
    const view = this.url.params.get('view');
    if (view === 'active' || view === 'all') this.view.set(view);
    this.load();
  }

  protected fetch(query: ListQuery) {
    return this.api.list({
      activeOnly: this.view() !== 'all',
      pendingOnly: this.view() === 'waiting',
      search: query.search || undefined,
      page: query.page,
      pageSize: query.pageSize,
    });
  }

  protected loadErrorText(): string {
    return this.t('loadStockNotificationsError');
  }

  protected urlFilters(): Params {
    return { view: this.view() === 'waiting' ? null : this.view() };
  }

  async deactivate(item: AdminStockNotificationListItem): Promise<void> {
    const confirmed = await this.confirmDialog.ask({
      title: this.t('confirmDeactivateStockNotification'),
      message: `${item.email} · ${this.title(item)}`,
      confirmLabel: this.t('deactivate'),
      danger: true,
      icon: 'notifications_off',
    });
    if (!confirmed) return;

    this.deactivatingId.set(item.id);
    this.api.deactivate(item.id).subscribe({
      next: (res) => {
        this.toast.success(res.message);
        this.deactivatingId.set(null);
        this.load();
      },
      error: (err) => {
        this.toast.failure(err, this.t('deactivateStockNotificationError'));
        this.deactivatingId.set(null);
      },
    });
  }
}
