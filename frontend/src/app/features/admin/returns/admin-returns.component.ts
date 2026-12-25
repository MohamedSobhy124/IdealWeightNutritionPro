import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { IwnDatePipe } from '../../../core/pipes/iwn-date.pipe';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { statusLabel } from '../../../core/utils/status-label';
import { ReturnListItem } from '../../../core/models/return.models';
import { AuthService } from '../../../core/services/auth.service';
import { LocaleService } from '../../../core/services/locale.service';
import { ReturnService } from '../../../core/services/return.service';
import { LatestRequest, ListUrl } from '../../../core/utils/list-query';
import {
  statusVariant,
  UiPageHeaderComponent,
  UiDataTableComponent,
  UiCellDirective,
  UiBadgeComponent,
  type UiBadgeVariant,
  type UiTableColumn,
  type UiTableTab,
} from '../../../shared/ui';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    RouterLink,
    IwnDatePipe,
    IwnCurrencyPipe,
    UiPageHeaderComponent,
    UiDataTableComponent,
    UiCellDirective,
    UiBadgeComponent,
    ],
  templateUrl: './admin-returns.component.html',
  styleUrl: './admin-returns.component.css',
})
export class AdminReturnsComponent implements OnInit {
  private readonly returnsApi = inject(ReturnService);
  private readonly url = new ListUrl();
  private readonly latest = new LatestRequest();
  private readonly auth = inject(AuthService);
  readonly locale = inject(LocaleService);

  /** The list holds customer emails, so only administrators can take it out as a file. */
  readonly isAdmin = computed(() => this.auth.profile()?.roles.includes('Admin') ?? false);
  readonly items = signal<ReturnListItem[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly status = signal('all');

  readonly tabs = computed<UiTableTab[]>(() => [
    { value: 'all', label: this.t('filterAll') },
    { value: 'Pending', label: this.t('filterPending') },
    { value: 'Approved', label: this.t('filterApproved') },
    { value: 'Processing', label: this.t('filterProcessing') },
    { value: 'Completed', label: this.t('filterCompleted') },
    { value: 'Rejected', label: this.t('filterRejected') },
  ]);

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  get cols(): UiTableColumn[] {
    return [
      { key: 'id', header: this.t('returnId'), sortable: true, mobile: 'primary', hideable: false },
      { key: 'orderId', header: this.t('orderNumber'), sortable: true },
      { key: 'status', header: this.t('productStatus') },
      { key: 'customerEmail', header: this.t('customer'), mobile: 'secondary' },
      { key: 'refundAmount', header: this.t('refundCol'), align: 'end' },
      { key: 'requestDate', header: this.t('date'), sortable: true },
    ];
  }

  readonly statusVariant: (status: string) => UiBadgeVariant = statusVariant;

  statusText(status: string): string {
    return statusLabel(status, (key: UiKey) => this.locale.pick(UI[key].en, UI[key].ar));
  }

  onTab(value: string): void {
    this.status.set(value);
    this.url.write({ status: value === 'all' ? null : value }, 1, null);
    this.load();
  }

  ngOnInit(): void {
    const status = this.url.params.get('status');
    if (this.tabs().some((tab) => tab.value === status)) this.status.set(status!);
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.latest.run(this.returnsApi.listAdmin(this.status()), {
      next: (items) => {
        this.items.set(items);
        this.loading.set(false);
      },
      error: () => {
        this.error.set(this.t('loadReturnsError'));
        this.loading.set(false);
      },
    });
  }
}
