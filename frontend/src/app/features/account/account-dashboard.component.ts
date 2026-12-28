import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { IwnDatePipe } from '../../core/pipes/iwn-date.pipe';
import { AuthService } from '../../core/services/auth.service';
import { LocaleService } from '../../core/services/locale.service';
import { OrderService } from '../../core/services/order.service';
import { ServiceSubscriptionService } from '../../core/services/service-subscription.service';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { statusLabel } from '../../core/utils/status-label';
import { OrderSummary } from '../../core/models/order.models';
import { ServicePurchaseSummary } from '../../core/models/service-purchase.models';
import {
  UiBadgeComponent,
  UiBadgeVariant,
  UiCardComponent,
  UiConfirmService,
  UiFormFieldComponent,
  UiLoadErrorComponent,
  UiPageHeaderComponent,
  UiPasswordFieldComponent,
  UiSkeletonComponent,
  UiToastService,
} from '../../shared/ui';
import { apiErrorMessage } from '../../core/utils/api-error';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [RouterLink, UiLoadErrorComponent, IwnDatePipe, FormsModule, IwnCurrencyPipe, UiCardComponent, UiBadgeComponent, UiFormFieldComponent, UiPageHeaderComponent, UiSkeletonComponent, UiPasswordFieldComponent],
  templateUrl: './account-dashboard.component.html',
  styleUrl: './account-dashboard.component.css',
})
export class AccountDashboardComponent implements OnInit {
  readonly auth = inject(AuthService);
  readonly locale = inject(LocaleService);
  private readonly ordersApi = inject(OrderService);
  private readonly servicesApi = inject(ServiceSubscriptionService);
  private readonly confirmDialog = inject(UiConfirmService);
  private readonly toast = inject(UiToastService);

  readonly orders = signal<OrderSummary[]>([]);
  readonly ordersLoading = signal(true);
  readonly ordersFailed = signal(false);
  readonly subscriptions = signal<ServicePurchaseSummary[]>([]);
  readonly subscriptionsLoading = signal(true);
  readonly subscriptionsFailed = signal(false);
  readonly actionMessage = signal<string | null>(null);
  readonly actionError = signal(false);
  readonly busy = signal(false);
  /** Set when Change password is pressed before both fields are filled. */
  readonly passwordAttempted = signal(false);
  currentPassword = '';
  newPassword = '';

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  statusVariant(status: string | null | undefined): UiBadgeVariant {
    const s = (status ?? '').toLowerCase();
    if (['delivered', 'paid', 'approved', 'active', 'completed'].includes(s)) return 'success';
    if (['cancelled', 'canceled', 'failed', 'rejected', 'refunded'].includes(s)) return 'danger';
    if (s === 'shipped') return 'info';
    if (s === 'processing') return 'brand';
    if (s === 'pending') return 'warning';
    return 'neutral';
  }

  displaySubscriptionTitle(sub: ServicePurchaseSummary): string {
    return this.locale.pick(sub.serviceTitle, sub.serviceTitleAr);
  }

  labelStatus(status: string | null | undefined): string {
    return statusLabel(status, (key) => this.t(key));
  }

  currentPasswordError(): string | null {
    return this.passwordAttempted() && !this.currentPassword ? this.t('fieldRequired') : null;
  }

  newPasswordError(): string | null {
    return this.passwordAttempted() && !this.newPassword ? this.t('fieldRequired') : null;
  }

  ngOnInit(): void {
    if (this.auth.isAuthenticated() && !this.auth.profile()) {
      this.auth.loadProfile().subscribe();
    }

    this.loadOrders();
    this.loadSubscriptions();
  }

  loadOrders(): void {
    this.ordersLoading.set(true);
    this.ordersFailed.set(false);
    this.ordersApi.listMyOrders().subscribe({
      next: (orders) => {
        this.orders.set(orders.slice(0, 5));
        this.ordersLoading.set(false);
      },
      error: () => {
        this.ordersFailed.set(true);
        this.ordersLoading.set(false);
      },
    });
  }

  loadSubscriptions(): void {
    this.subscriptionsLoading.set(true);
    this.subscriptionsFailed.set(false);
    this.servicesApi.listMyPurchases().subscribe({
      next: (subs) => {
        this.subscriptions.set(subs.slice(0, 5));
        this.subscriptionsLoading.set(false);
      },
      error: () => {
        this.subscriptionsFailed.set(true);
        this.subscriptionsLoading.set(false);
      },
    });
  }

  changePassword(): void {
    if (!this.currentPassword || !this.newPassword) {
      this.passwordAttempted.set(true);
      return;
    }
    this.passwordAttempted.set(false);
    this.busy.set(true);
    this.auth.changePassword({ currentPassword: this.currentPassword, newPassword: this.newPassword }).subscribe({
      next: (res) => {
        this.actionMessage.set(res.message);
        this.actionError.set(false);
        this.currentPassword = '';
        this.newPassword = '';
        this.busy.set(false);
      },
      error: (err) => {
        this.actionMessage.set(apiErrorMessage(err, this.t('actionFailedGeneric')));
        this.actionError.set(true);
        this.busy.set(false);
      },
    });
  }

  exportPersonalData(): void {
    this.busy.set(true);
    this.auth.exportPersonalData().subscribe({
      next: (res) => {
        const blob = new Blob([res.json], { type: 'application/json' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = 'personal-data.json';
        a.click();
        URL.revokeObjectURL(url);
        this.toast.success(this.t('personalDataExported'));
        this.busy.set(false);
      },
      error: () => {
        this.toast.error(this.t('personalDataExportFailed'));
        this.busy.set(false);
      },
    });
  }

  async deleteAccount(): Promise<void> {
    const confirmed = await this.confirmDialog.ask({
      title: this.t('deleteAccountTitle'),
      message: this.t('deleteAccountMessage'),
      confirmLabel: this.t('deleteAccountAction'),
      requireText: this.t('deleteAccountConfirmWord'),
      danger: true,
      icon: 'person_remove',
    });
    if (!confirmed) return;
    this.busy.set(true);
    this.auth.deletePersonalData().subscribe({
      next: () => {
        this.auth.logout();
      },
      error: (err) => {
        this.toast.error(apiErrorMessage(err, this.t('deleteAccountFailed')));
        this.busy.set(false);
      },
    });
  }
}
