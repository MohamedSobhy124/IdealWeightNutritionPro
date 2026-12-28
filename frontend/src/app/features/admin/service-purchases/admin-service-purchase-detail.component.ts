import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { IwnDatePipe } from '../../../core/pipes/iwn-date.pipe';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { AdminServicePurchaseDetail } from '../../../core/models/admin-service-purchase.models';
import { AdminServicePurchaseService } from '../../../core/services/admin-service-purchase.service';
import { LocaleService } from '../../../core/services/locale.service';
import { buildServicePurchaseTimeline } from '../../../core/utils/service-timeline';
import { statusLabel } from '../../../core/utils/status-label';
import {
  statusVariant,
  UiAlertComponent,
  UiBadgeComponent,
  UiCardComponent,
  UiLoadErrorComponent,
  UiFormFieldComponent,
  UiPageHeaderComponent,
  UiSkeletonComponent,
  UiTimelineComponent,
} from '../../../shared/ui';
import { UiConfirmService } from '../../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { unconfirmedPaymentText } from '../../../core/utils/unconfirmed-payment';
import { isPaidService, SERVICE_PAYMENT_STATUSES, SERVICE_STATUSES, statusChoices } from './service-purchase-status';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    IwnDatePipe,
    IwnCurrencyPipe,
    FormsModule,
    UiPageHeaderComponent,
    UiCardComponent,
    UiAlertComponent,
    UiBadgeComponent,
    UiLoadErrorComponent,
    UiFormFieldComponent,
    UiSkeletonComponent,
    UiTimelineComponent,
  ],
  templateUrl: './admin-service-purchase-detail.component.html',
  styleUrl: './admin-service-purchase-detail.component.css',
})
export class AdminServicePurchaseDetailComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly purchasesApi = inject(AdminServicePurchaseService);
  readonly locale = inject(LocaleService);
  private readonly confirmDialog = inject(UiConfirmService);
  private readonly toast = inject(UiToastService);

  readonly purchase = signal<AdminServicePurchaseDetail | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);
  readonly saveError = signal<string | null>(null);

  paymentStatus = '';
  serviceStatus = '';
  amountPaid = 0;

  readonly purchaseTimeline = computed(() => {
    this.locale.locale();
    const current = this.purchase();
    if (!current) return [];
    return buildServicePurchaseTimeline(
      {
        status: current.serviceStatus,
        paymentStatus: current.paymentStatus,
        purchaseDate: current.purchaseDate,
      },
      (key: UiKey) => this.locale.pick(UI[key].en, UI[key].ar),
    );
  });

  /** Shown while nobody knows whether the customer paid. */
  unconfirmedText(p: AdminServicePurchaseDetail): string {
    return unconfirmedPaymentText(
      this.t('paymentUnconfirmed'), p.paymentIntentId ?? '', p.paymentUnconfirmedSince!, p.gatewayReference ?? p.id);
  }

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  labelStatus(status: string | null | undefined): string {
    return statusLabel(status, (key: UiKey) => this.locale.pick(UI[key].en, UI[key].ar));
  }

  readonly statusVariant = statusVariant;
  readonly isPaid = isPaidService;
  readonly paymentChoices = computed(() => statusChoices(SERVICE_PAYMENT_STATUSES, this.purchase()?.paymentStatus ?? ''));
  readonly serviceChoices = computed(() => statusChoices(SERVICE_STATUSES, this.purchase()?.serviceStatus ?? ''));

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    const id = Number(this.route.snapshot.paramMap.get('id'));
    if (!id) {
      this.error.set(this.t('invalidServicePurchase'));
      this.loading.set(false);
      return;
    }

    this.error.set(null);
    this.purchasesApi.get(id).subscribe({
      next: (detail) => {
        this.purchase.set(detail);
        this.paymentStatus = detail.paymentStatus;
        this.serviceStatus = detail.serviceStatus;
        this.amountPaid = detail.amountPaid;
        this.loading.set(false);
      },
      error: (err) => {
        this.error.set(apiErrorMessage(err, this.t('servicePurchaseNotFound')));
        this.loading.set(false);
      },
    });
  }

  /** For a payment that staff confirm, start from what the customer was asked to pay. */
  choosePayment(status: string): void {
    this.paymentStatus = status;
    const p = this.purchase()!;
    this.amountPaid = this.isPaid(status) && !this.isPaid(p.paymentStatus) ? p.amountRequested : p.amountPaid;
  }

  async save(): Promise<void> {
    const p = this.purchase();
    if (!p) return;
    this.saveError.set(null);
    if (this.paymentStatus !== p.paymentStatus) {
      const ok = await this.confirmDialog.ask({
        title: this.t('confirmPaymentStatus'),
        message: this.t('confirmPaymentStatusMsg')
          .replace('{from}', this.labelStatus(p.paymentStatus))
          .replace('{to}', this.labelStatus(this.paymentStatus)),
        confirmLabel: this.t('saveChanges'),
        icon: 'payments',
      });
      if (!ok) return;
    }

    this.saving.set(true);
    this.purchasesApi
      .update(p.id, {
        paymentStatus: this.paymentStatus,
        serviceStatus: this.serviceStatus,
        amountPaid: this.isPaid(this.paymentStatus) ? this.amountPaid : undefined,
      })
      .subscribe({
        next: () => {
          this.toast.success(this.t('saved'));
          this.saving.set(false);
          this.load();
        },
        error: (err) => {
          this.saveError.set(apiErrorMessage(err, this.t('actionFailed')));
          this.saving.set(false);
        },
      });
  }
}
