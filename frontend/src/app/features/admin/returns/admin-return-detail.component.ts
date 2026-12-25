import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { IwnDatePipe } from '../../../core/pipes/iwn-date.pipe';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { ReturnRequest } from '../../../core/models/return.models';
import { AuthService } from '../../../core/services/auth.service';
import { LocaleService } from '../../../core/services/locale.service';
import { ReturnService } from '../../../core/services/return.service';
import { buildReturnTimeline } from '../../../core/utils/return-timeline';
import { statusLabel } from '../../../core/utils/status-label';
import { UiConfirmService } from '../../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import {
  statusVariant,
  UiBadgeComponent,
  UiLoadErrorComponent,
  UiBadgeVariant,
  UiCardComponent,
  UiFormFieldComponent,
  UiPageHeaderComponent,
  UiOrderLineComponent,
  UiSkeletonComponent,
  UiTimelineComponent,
} from '../../../shared/ui';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { isNotFound } from '../../../core/utils/load-failure';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    IwnDatePipe,
    IwnCurrencyPipe,
    FormsModule,
    RouterLink,
    UiPageHeaderComponent,
    UiOrderLineComponent,
    UiCardComponent,
    UiBadgeComponent,
    UiFormFieldComponent,
    UiSkeletonComponent,
    UiTimelineComponent,
    UiLoadErrorComponent,
  ],
  templateUrl: './admin-return-detail.component.html',
  styleUrl: './admin-return-detail.component.css',
})
export class AdminReturnDetailComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly returnsApi = inject(ReturnService);
  private readonly auth = inject(AuthService);
  readonly locale = inject(LocaleService);
  private readonly toast = inject(UiToastService);
  private readonly confirmDialog = inject(UiConfirmService);

  /** Completing a return sends the money back, so it is for administrators. */
  readonly isAdmin = computed(() => this.auth.profile()?.roles.includes('Admin') ?? false);

  readonly item = signal<ReturnRequest | null>(null);
  readonly loading = signal(true);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly rejectOpen = signal(false);

  rejectionReason = '';
  adminNotes = '';
  refundTransactionId = '';
  refundAmount = 0;
  refundMode: 'send' | 'record' = 'send';

  readonly returnTimeline = computed(() => {
    this.locale.locale();
    const current = this.item();
    if (!current) return [];
    return buildReturnTimeline(current.status, current.requestDate, (key: UiKey) => this.locale.pick(UI[key].en, UI[key].ar));
  });

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  labelStatus(status: string | null | undefined): string {
    return statusLabel(status, (key: UiKey) => this.locale.pick(UI[key].en, UI[key].ar));
  }

  readonly statusVariant: (status: string) => UiBadgeVariant = statusVariant;

  isOpen(r: ReturnRequest): boolean {
    return r.status !== 'Completed' && r.status !== 'Rejected' && r.status !== 'Cancelled';
  }

  retry(): void {
    this.error.set(null);
    this.loading.set(true);
    this.ngOnInit();
  }

  ngOnInit(): void {
    const id = Number(this.route.snapshot.paramMap.get('id'));
    if (!id) {
      this.error.set(this.t('returnNotFound'));
      this.loading.set(false);
      return;
    }
    this.returnsApi.getAdmin(id).subscribe({
      next: (item) => {
        this.show(item);
        this.loading.set(false);
      },
      error: (err) => {
        this.error.set(this.t(isNotFound(err) ? 'returnNotFound' : 'loadRecordError'));
        this.loading.set(false);
      },
    });
  }

  approve(): void {
    this.run(() => this.returnsApi.approve(this.item()!.id, { adminNotes: this.adminNotes || undefined }));
  }

  async reject(): Promise<void> {
    if (!this.rejectionReason.trim()) {
      this.toast.error(this.t('rejectionReasonRequired'));
      return;
    }
    if (!(await this.confirmDialog.danger(this.t('reject') + ' #' + this.item()!.id + '?', this.rejectionReason.trim(), this.t('reject')))) return;
    this.run(() =>
      this.returnsApi.reject(this.item()!.id, {
        rejectionReason: this.rejectionReason.trim(),
        adminNotes: this.adminNotes || undefined,
      })
    );
  }

  receive(): void {
    this.run(() => this.returnsApi.markReceived(this.item()!.id));
  }

  /** False when the order or this return is already refunded, or it is a company order on account. */
  hasRefund(r: ReturnRequest): boolean {
    return !r.refundedAmount && (r.orderRefundableAmount ?? 0) > 0;
  }

  noRefundText(r: ReturnRequest): AdminUiKey {
    return r.refundedAmount ? 'returnAlreadyRefunded' : 'returnNoRefundDue';
  }

  completeLabel(r: ReturnRequest): string {
    if (!this.hasRefund(r)) return this.t('completeReturn');
    return this.t(this.refundMode === 'record' ? 'completeRecordRefund' : 'completeRefund');
  }

  async complete(): Promise<void> {
    const r = this.item();
    if (!r || this.busy()) return;
    const hasRefund = this.hasRefund(r);
    const recordOnly = this.refundMode === 'record';
    if (hasRefund && (!(this.refundAmount > 0) || this.refundAmount > r.orderRefundableAmount!)) {
      this.toast.error(`${this.t('refundAmountInvalid')} ${r.orderRefundableAmount!.toFixed(2)} AED`);
      return;
    }
    if (hasRefund && recordOnly && r.canSendRefund && !this.refundTransactionId.trim()) {
      this.toast.error(this.t('refundReferenceRequired'));
      return;
    }
    const ok = await this.confirmDialog.ask({
      title: `${this.completeLabel(r)} #${r.id}?`,
      message: !hasRefund
        ? this.t(this.noRefundText(r))
        : `${this.refundAmount.toFixed(2)} AED${recordOnly ? '. ' + this.t('refundRecordHint') : ''}`,
      confirmLabel: this.completeLabel(r),
      danger: true,
      icon: 'currency_exchange',
    });
    if (!ok) return;
    this.run(() =>
      this.returnsApi.complete(r.id, {
        sendRefund: hasRefund && !recordOnly,
        refundAmount: hasRefund ? this.refundAmount : undefined,
        refundTransactionId: this.refundTransactionId.trim() || undefined,
      })
    );
  }

  private show(item: ReturnRequest): void {
    this.item.set(item);
    this.refundAmount = Math.min(item.refundAmount ?? 0, item.orderRefundableAmount ?? 0);
    this.refundMode = item.canSendRefund ? 'send' : 'record';
  }

  async cancelReturn(): Promise<void> {
    if (!(await this.confirmDialog.danger(this.t('cancel') + ' #' + this.item()!.id + '?', this.t('actionCannotBeUndone'), this.t('cancel')))) return;
    this.run(() =>
      this.returnsApi.cancel(this.item()!.id, {
        reason: this.rejectionReason.trim() || undefined,
        adminNotes: this.adminNotes || undefined,
      })
    );
  }

  private run(action: () => ReturnType<ReturnService['approve']>): void {
    const current = this.item();
    if (!current) return;
    this.busy.set(true);
    action().subscribe({
      next: () => {
        this.returnsApi.getAdmin(current.id).subscribe({
          next: (item) => {
            this.show(item);
            this.busy.set(false);
            this.rejectOpen.set(false);
            this.toast.success(this.t('updated'));
          },
        });
      },
      error: (err) => {
        this.toast.error(apiErrorMessage(err, this.t('actionFailed')));
        // The return may have changed even so: a colleague was first, or only its stock failed.
        this.returnsApi.getAdmin(current.id).subscribe({
          next: (item) => {
            // Otherwise what staff typed stays.
            if (item.status !== current.status || item.refundedAmount) this.show(item);
            this.busy.set(false);
          },
          error: () => this.busy.set(false),
        });
      },
    });
  }
}
