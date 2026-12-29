import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { IwnDatePipe } from '../../../core/pipes/iwn-date.pipe';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { AdminOrderAction, AdminOrderAuditLog, AdminOrderDetail, AdminOrderRefund, UpdateOrderDetailsRequest } from '../../../core/models/admin-order.models';
import { AdminOrderService } from '../../../core/services/admin-order.service';
import { AuthService } from '../../../core/services/auth.service';
import { LocaleService } from '../../../core/services/locale.service';
import { ReturnService } from '../../../core/services/return.service';
import { orderOutcome } from '../../../core/utils/order-outcome';
import { buildOrderTimeline } from '../../../core/utils/order-timeline';
import { statusLabel } from '../../../core/utils/status-label';
import { UiConfirmService } from '../../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import {
  statusVariant,
  UiActionMenuComponent,
  UiAlertComponent,
  UiBadgeComponent,
  UiBadgeVariant,
  UiCardComponent,
  UiLoadErrorComponent,
  UiFormFieldComponent,
  UiPageHeaderComponent,
  UiOrderLineComponent,
  UiSkeletonComponent,
  UiTimelineComponent,
  type UiMenuItem,
  type UiTimelineItem,
} from '../../../shared/ui';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { formatIwnCurrency } from '../../../core/utils/iwn-currency';
import { unconfirmedPaymentText } from '../../../core/utils/unconfirmed-payment';
import { translateApiMessageToArabic } from '../../../core/i18n/api-messages';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    IwnDatePipe,
    IwnCurrencyPipe,
    FormsModule,
    UiPageHeaderComponent,
    UiOrderLineComponent,
    UiCardComponent,
    UiBadgeComponent,
    UiFormFieldComponent,
    UiLoadErrorComponent,
    UiSkeletonComponent,
    UiTimelineComponent,
    UiActionMenuComponent,
    UiAlertComponent,
  ],
  templateUrl: './admin-order-detail.component.html',
  styleUrl: './admin-order-detail.component.css',
})
export class AdminOrderDetailComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly ordersApi = inject(AdminOrderService);
  private readonly returnsApi = inject(ReturnService);
  private readonly auth = inject(AuthService);
  readonly locale = inject(LocaleService);
  private readonly toast = inject(UiToastService);
  private readonly confirmDialog = inject(UiConfirmService);

  /** Employees change quantities; prices and refunds are for administrators (the API refuses them too). */
  readonly isAdmin = computed(() => this.auth.profile()?.roles.includes('Admin') ?? false);

  readonly order = signal<AdminOrderDetail | null>(null);
  readonly auditLogs = signal<AdminOrderAuditLog[]>([]);
  readonly loadingAudit = signal(false);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);
  readonly shipOpen = signal(false);
  readonly editingLines = signal(false);
  readonly activityTab = signal<'timeline' | 'audit'>('timeline');

  carrier = '';
  trackingNumber = '';
  refundAmount = 0;
  refundReason = '';
  refundMode: 'send' | 'record' = 'send';
  refundReference = '';
  refundRestock = false;
  checkReference = '';
  private refundKey = '';
  forceReason = '';

  readonly editingDetails = signal(false);
  readonly downloadingInvoice = signal(false);
  detailsForm: UpdateOrderDetailsRequest = { name: '', phoneNumber: '', streetAddress: '', city: '' };
  readonly lineEdits = signal<Record<number, { quantity: number; unitPrice: number }>>({});

  readonly orderTimeline = computed(() => {
    this.locale.locale();
    const current = this.order();
    if (!current) return [];
    return buildOrderTimeline(current, (key: UiKey) => this.locale.pick(UI[key].en, UI[key].ar));
  });

  readonly auditTimelineItems = computed<UiTimelineItem[]>(() =>
    this.auditLogs().map((entry) => {
      const details: string[] = [];
      if (entry.actionDetails) details.push(entry.actionDetails);
      if (entry.performedByUserEmail || entry.performedByUserId) {
        details.push(
          `${this.t('auditPerformedBy')}: ${entry.performedByUserEmail ?? entry.performedByUserId}`
        );
      }
      if (entry.oldOrderStatus || entry.newOrderStatus) {
        details.push(
          `${this.t('auditStatusChange')}: ${this.labelStatus(entry.oldOrderStatus) || '—'} → ${this.labelStatus(entry.newOrderStatus) || '—'}`
        );
      }
      if (entry.oldPaymentStatus || entry.newPaymentStatus) {
        details.push(
          `${this.t('auditPaymentChange')}: ${this.labelStatus(entry.oldPaymentStatus) || '—'} → ${this.labelStatus(entry.newPaymentStatus) || '—'}`
        );
      }
      return {
        title: this.locale.pick(entry.action, translateApiMessageToArabic(entry.action) ?? entry.action),
        subtitle: details.join(' · ') || null,
        date: entry.actionDate,
        completed: true,
      };
    })
  );

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  labelStatus(status: string | null | undefined): string {
    return statusLabel(status, (key: UiKey) => this.locale.pick(UI[key].en, UI[key].ar));
  }

  readonly statusVariant: (status: string) => UiBadgeVariant = statusVariant;

  retry(): void {
    this.error.set(null);
    this.loading.set(true);
    this.ngOnInit();
  }

  ngOnInit(): void {
    const id = Number(this.route.snapshot.paramMap.get('id'));
    if (!id) {
      this.error.set(this.t('invalidOrderId'));
      this.loading.set(false);
      return;
    }

    this.load(id);
  }

  can(o: AdminOrderDetail, action: AdminOrderAction): boolean {
    return o.allowedActions.includes(action);
  }

  canEditDetails(o: AdminOrderDetail): boolean {
    return o.orderStatus !== 'Cancelled';
  }

  startEditDetails(): void {
    const o = this.order();
    if (!o) return;
    this.detailsForm = {
      name: o.name,
      phoneNumber: o.phoneNumber,
      streetAddress: o.streetAddress,
      city: o.city,
      area: o.area ?? '',
      carrier: o.carrier ?? '',
      trackingNumber: o.trackingNumber ?? '',
    };
    this.editingDetails.set(true);
  }

  cancelEditDetails(): void {
    this.editingDetails.set(false);
  }

  saveDetails(): void {
    const o = this.order();
    if (!o) return;

    const f = this.detailsForm;
    if (!f.name?.trim() || !f.phoneNumber?.trim() || !f.streetAddress?.trim() || !f.city?.trim()) {
      this.toast.error(this.t('orderDetailsRequired'));
      return;
    }

    this.busy.set(true);
    this.ordersApi.updateDetails(o.id, f).subscribe({
      next: (res) => {
        this.toast.success(res.message);
        this.editingDetails.set(false);
        this.busy.set(false);
        this.load(o.id);
      },
      error: (err) => {
        this.toast.error(apiErrorMessage(err, this.t('actionFailed')));
        this.busy.set(false);
      },
    });
  }

  downloadInvoice(): void {
    const o = this.order();
    if (!o || this.downloadingInvoice()) return;
    this.downloadingInvoice.set(true);
    this.ordersApi.downloadInvoice(o.id).subscribe({
      next: (blob) => {
        const url = URL.createObjectURL(blob);
        const anchor = document.createElement('a');
        anchor.href = url;
        anchor.download = `Invoice-${o.id}.pdf`;
        anchor.click();
        URL.revokeObjectURL(url);
        this.downloadingInvoice.set(false);
      },
      error: () => {
        this.toast.error(this.t('actionFailed'));
        this.downloadingInvoice.set(false);
      },
    });
  }

  readonly outcome = orderOutcome;

  canRecheckPayment(o: AdminOrderDetail): boolean {
    return o.paymentMethod === 'Geidea' || o.paymentMethod === 'Tamara' || o.paymentMethod === 'Tabby';
  }

  /** A refund whose result the payment provider did not confirm. */
  refundToCheck(o: AdminOrderDetail): AdminOrderRefund | undefined {
    return o.refunds.find((r) => r.status === 'NeedsCheck');
  }

  /** Stock comes back only once the whole order is refunded. */
  offersRestock(o: AdminOrderDetail): boolean {
    return o.askRestock && this.refundAmount >= o.refundableAmount;
  }

  refundStateLabel(status: AdminOrderRefund['status']): string {
    return this.t(`refundState${status}`);
  }

  refundStateVariant(status: AdminOrderRefund['status']): UiBadgeVariant {
    return ({ Processing: 'info', NeedsCheck: 'warning', Succeeded: 'success', Failed: 'neutral' } as const)[status];
  }

  async refundOrder(): Promise<void> {
    const o = this.order();
    if (!o || this.busy()) return;
    if (!(this.refundAmount > 0) || this.refundAmount > o.refundableAmount) {
      this.toast.error(`${this.t('refundAmountInvalid')} ${o.refundableAmount.toFixed(2)} AED`);
      return;
    }
    const recordOnly = this.refundMode === 'record';
    if (recordOnly && o.canSendRefund && !this.refundReference.trim()) {
      this.toast.error(this.t('refundReferenceRequired'));
      return;
    }
    const ok = await this.confirmDialog.ask({
      title: this.t('confirmRefund'),
      message: `#${o.id} · ${this.refundAmount.toFixed(2)} AED${recordOnly ? '. ' + this.t('refundRecordHint') : ''}`,
      confirmLabel: this.t(recordOnly ? 'recordRefund' : 'processRefund'),
      danger: true,
      icon: 'currency_exchange',
    });
    if (!ok) return;
    this.busy.set(true);
    this.returnsApi
      .refundOrder(o.id, {
        refundAmount: this.refundAmount,
        reason: this.refundReason.trim() || undefined,
        recordOnly,
        reference: this.refundReference.trim() || undefined,
        restock: this.offersRestock(o) && this.refundRestock,
        requestKey: this.refundKey,
      })
      .subscribe(this.afterRefund(o.id, recordOnly ? 'refundRecorded' : 'refundSent'));
  }

  async resolveRefund(refund: AdminOrderRefund, wasSent: boolean): Promise<void> {
    const o = this.order();
    if (!o || this.busy()) return;
    const ok = await this.confirmDialog.ask({
      title: this.t(wasSent ? 'confirmRefundSent' : 'confirmRefundNotSent'),
      message: `#${o.id} · ${refund.amount.toFixed(2)} AED`,
      confirmLabel: this.t(wasSent ? 'refundWasSent' : 'refundWasNotSent'),
      danger: true,
      icon: 'currency_exchange',
    });
    if (!ok) return;
    this.busy.set(true);
    this.returnsApi
      .resolveRefund(o.id, refund.id, { wasSent, reference: this.checkReference.trim() || undefined })
      .subscribe(this.afterRefund(o.id, 'updated'));
  }

  /** The order is loaded again after an error too: a refund may now wait for a check. */
  private afterRefund(orderId: number, doneKey: AdminUiKey) {
    return {
      next: () => {
        this.toast.success(this.t(doneKey));
        this.busy.set(false);
        this.load(orderId);
      },
      error: (err: unknown) => {
        this.toast.error(apiErrorMessage(err, this.t('refundFailed')));
        this.busy.set(false);
        this.load(orderId);
      },
    };
  }

  async runAction(
    action:
      | 'processing'
      | 'ship'
      | 'deliver'
      | 'deliverUnpaid'
      | 'collectCash'
      | 'cancel'
      | 'recheckPayment'
      | 'forceComplete'
      | 'forceCancel',
  ): Promise<void> {
    const o = this.order();
    if (!o) return;
    if (action === 'forceCancel' && !this.forceReason.trim()) {
      this.toast.error(this.t('forceReasonRequired'));
      return;
    }
    if (!(await this.confirmIfNeeded(action, o))) return;

    this.busy.set(true);

    const done = {
      next: (res: { message: string }) => {
        this.toast.success(res.message);
        this.shipOpen.set(false);
        this.load(o.id);
        this.busy.set(false);
      },
      error: (err: { error?: { errors?: string[] } }) => {
        this.toast.error(apiErrorMessage(err, this.t('actionFailed')));
        this.busy.set(false);
      },
    };

    switch (action) {
      case 'processing':
        this.ordersApi.startProcessing(o.id).subscribe(done);
        break;
      case 'ship':
        if (!this.carrier.trim() || !this.trackingNumber.trim()) {
          this.toast.error(this.t('carrierTrackingRequired'));
          this.busy.set(false);
          return;
        }
        this.ordersApi
          .shipOrder(o.id, { carrier: this.carrier.trim(), trackingNumber: this.trackingNumber.trim() })
          .subscribe(done);
        break;
      case 'deliver':
        this.ordersApi.markDelivered(o.id).subscribe(done);
        break;
      case 'deliverUnpaid':
        this.ordersApi.markDelivered(o.id, false).subscribe(done);
        break;
      case 'collectCash':
        this.ordersApi.collectCash(o.id).subscribe(done);
        break;
      case 'cancel':
        this.ordersApi.cancelOrder(o.id).subscribe(done);
        break;
      case 'recheckPayment':
        this.ordersApi.recheckPayment(o.id).subscribe(done);
        break;
      case 'forceComplete':
        this.ordersApi.forceComplete(o.id, { reason: this.forceReason.trim() || undefined }).subscribe(done);
        break;
      case 'forceCancel':
        this.ordersApi.forceCancel(o.id, { reason: this.forceReason.trim() || undefined }).subscribe(done);
        break;
    }
  }

  /** Asks before actions that are hard to undo or that notify the customer. */
  private confirmIfNeeded(action: string, o: AdminOrderDetail): Promise<boolean> {
    switch (action) {
      case 'cancel':
        return this.confirmDialog.ask({
          title: this.t('confirmCancelOrder'),
          message: `#${o.id} · ${o.name}. ${this.t('confirmCancelOrderMsg')}`,
          confirmLabel: this.t('cancelOrder'),
          cancelLabel: this.t('keepOrder'),
          danger: true,
          icon: 'cancel',
        });
      case 'deliver':
        return this.confirmDialog.ask({
          title: this.t('confirmMarkDelivered'),
          message: `#${o.id} · ${o.name}` + (this.awaitsCash(o) ? `. ${this.cashText(o)}` : ''),
          confirmLabel: this.t('markDelivered'),
          icon: 'task_alt',
        });
      case 'deliverUnpaid':
        return this.confirmDialog.ask({
          title: this.t('markDeliveredUnpaid'),
          message: `#${o.id} · ${o.name}. ${this.t('confirmDeliverUnpaid')}`,
          confirmLabel: this.t('markDelivered'),
          icon: 'task_alt',
        });
      case 'collectCash':
        return this.confirmDialog.ask({
          title: this.t('confirmCashCollected'),
          message: `#${o.id} · ${o.name}. ${this.cashText(o)}`,
          confirmLabel: this.t('cashCollected'),
          icon: 'payments',
        });
      case 'forceComplete':
        return this.confirmDialog.ask({
          title: this.t('confirmForceComplete'),
          message: this.t('forceCompleteHint'),
          confirmLabel: this.t('forceComplete'),
          danger: true,
          icon: 'warning_amber',
        });
      case 'forceCancel':
        return this.confirmDialog.ask({
          title: this.t('confirmForceCancel'),
          message: this.t('forceCancelHint'),
          confirmLabel: this.t('forceCancel'),
          cancelLabel: this.t('keepOrder'),
          danger: true,
          icon: 'warning_amber',
        });
      default:
        return Promise.resolve(true);
    }
  }

  // ---- Header: next step + overflow menu --------------------------------
  /** The one action the order normally needs next, shown as the header's primary button. */
  nextStep(o: AdminOrderDetail): { action: 'processing' | 'ship' | 'deliver' | 'collectCash'; label: string; icon: string } | null {
    if (this.can(o, 'startProcessing')) return { action: 'processing', label: this.t('startProcessing'), icon: 'inventory' };
    if (this.can(o, 'ship')) return { action: 'ship', label: this.t('markShipped'), icon: 'local_shipping' };
    if (this.can(o, 'deliver')) return { action: 'deliver', label: this.t('markDelivered'), icon: 'task_alt' };
    if (this.can(o, 'collectCash')) return { action: 'collectCash', label: this.t('cashCollected'), icon: 'payments' };
    return null;
  }

  /** Cash on delivery that is still to be collected. */
  private awaitsCash(o: AdminOrderDetail): boolean {
    return this.can(o, 'collectCash');
  }

  private cashText(o: AdminOrderDetail): string {
    return this.t('confirmDeliverCash').replace('{amount}', formatIwnCurrency(o.orderTotal, this.locale));
  }

  /** Shown while nobody knows whether the customer paid. */
  unconfirmedText(o: AdminOrderDetail): string {
    return unconfirmedPaymentText(this.t('paymentUnconfirmed'), o.paymentMethod ?? '', o.paymentUnconfirmedSince!, o.id);
  }

  runNextStep(o: AdminOrderDetail): void {
    const step = this.nextStep(o);
    if (!step) return;
    if (step.action === 'ship') this.shipOpen.set(true);
    else void this.runAction(step.action);
  }

  headerMenu(o: AdminOrderDetail): UiMenuItem[] {
    const next = this.nextStep(o)?.action;
    return [
      { id: 'ship', label: this.t('markShipped'), icon: 'local_shipping', hidden: !this.can(o, 'ship') || next === 'ship' },
      { id: 'deliverUnpaid', label: this.t('markDeliveredUnpaid'), icon: 'money_off', hidden: !this.can(o, 'deliver') || !this.awaitsCash(o) },
      { id: 'collectCash', label: this.t('cashCollected'), icon: 'payments', hidden: !this.awaitsCash(o) || next === 'collectCash' },
      { id: 'recheck', label: this.t('recheckPayment'), icon: 'refresh', hidden: !this.canRecheckPayment(o) },
      { id: 'edit', label: this.t('orderEditDetails'), icon: 'edit_location_alt', hidden: !this.canEditDetails(o) },
      { id: 'cancel', label: this.t('cancelOrder'), icon: 'cancel', danger: true, dividerBefore: true, hidden: !this.can(o, 'cancel') },
    ];
  }

  onHeaderAction(id: string): void {
    if (id === 'ship') this.shipOpen.set(true);
    if (id === 'deliverUnpaid') void this.runAction('deliverUnpaid');
    if (id === 'collectCash') void this.runAction('collectCash');
    if (id === 'recheck') void this.runAction('recheckPayment');
    if (id === 'edit') this.startEditDetails();
    if (id === 'cancel') void this.runAction('cancel');
  }

  /** Progress bar: 0 placed, 1 processing, 2 shipped, 3 delivered. */
  progressIndex(o: AdminOrderDetail): number {
    switch (o.orderStatus) {
      case 'Delivered':
        return 3;
      case 'Shipped':
      case 'OutForDelivery':
        return 2;
      case 'Processing':
      case 'PreparingShipping':
      case 'Preparing Shiping':
        return 1;
      default:
        return 0;
    }
  }

  readonly steps = computed(() => {
    this.locale.isArabic();
    return [this.t('stepPlaced'), this.t('stepProcessing'), this.t('stepShipped'), this.t('stepDelivered')];
  });

  copy(text: string | null | undefined): void {
    if (!text || typeof navigator === 'undefined' || !navigator.clipboard) return;
    void navigator.clipboard.writeText(text).then(() => this.toast.success(this.t('copied')));
  }

  lineEditFor(orderDetailId?: number): { quantity: number; unitPrice: number } | null {
    if (!orderDetailId) return null;
    return this.lineEdits()[orderDetailId] ?? null;
  }

  updateLineItem(orderDetailId?: number): void {
    const o = this.order();
    if (!o || !orderDetailId) return;
    const edit = this.lineEdits()[orderDetailId];
    if (!edit || edit.quantity <= 0 || edit.unitPrice < 0) return;

    this.busy.set(true);
    this.ordersApi
      .updateLineItem(o.id, { orderDetailId, quantity: edit.quantity, unitPrice: edit.unitPrice })
      .subscribe({
        next: (res) => {
          this.toast.success(res.message);
          this.load(o.id);
          this.busy.set(false);
        },
        error: (err) => {
          this.toast.error(apiErrorMessage(err, this.t('actionFailed')));
          this.busy.set(false);
        },
      });
  }

  private load(id: number): void {
    this.ordersApi.getOrder(id).subscribe({
      next: (order) => {
        this.order.set(order);
        this.carrier = order.carrier ?? '';
        this.trackingNumber = order.trackingNumber ?? '';
        this.refundAmount = order.refundableAmount;
        this.refundMode = order.canSendRefund ? 'send' : 'record';
        this.refundReason = this.refundReference = this.checkReference = '';
        this.refundRestock = false;
        this.refundKey = `${Date.now()}-${Math.random().toString(36).slice(2)}`;
        this.lineEdits.set(
          order.items.reduce<Record<number, { quantity: number; unitPrice: number }>>((acc, item) => {
            if (item.orderDetailId) {
              acc[item.orderDetailId] = { quantity: item.quantity, unitPrice: item.unitPrice };
            }
            return acc;
          }, {})
        );
        this.loading.set(false);
        this.loadAuditLog(id);
      },
      error: (err) => {
        this.error.set(apiErrorMessage(err, this.t('couldNotLoadOrder')));
        this.loading.set(false);
      },
    });
  }

  private loadAuditLog(orderId: number): void {
    this.loadingAudit.set(true);
    this.ordersApi.getAuditLog(orderId).subscribe({
      next: (logs) => {
        this.auditLogs.set(logs);
        this.loadingAudit.set(false);
      },
      error: () => {
        this.auditLogs.set([]);
        this.loadingAudit.set(false);
      },
    });
  }
}
