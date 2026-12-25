import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { Order, OrderLine, OrderLineInfo } from '../../core/models/order.models';
import { AuthService } from '../../core/services/auth.service';
import { LocaleService } from '../../core/services/locale.service';
import { OrderService } from '../../core/services/order.service';
import { ReturnService } from '../../core/services/return.service';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { canRequestReturn } from '../../core/utils/return-eligibility';
import { isNotFound } from '../../core/utils/load-failure';
import { returnConditionLabel, statusLabel } from '../../core/utils/status-label';
import {
  UiBadgeComponent,
  UiEmptyStateComponent,
  UiFormFieldComponent,
  UiLoadErrorComponent,
  UiOrderLineComponent,
  UiPageHeaderComponent,
  UiSkeletonComponent,
  statusVariant,
} from '../../shared/ui';
import { apiErrorMessage } from '../../core/utils/api-error';
import { orderLineName } from '../../core/utils/order-line-name';

type ReturnStepId = 'reason' | 'items' | 'review';

interface ReturnLineRow {
  orderDetailId: number;
  title: string;
  titleAr?: string | null;
  /** Variant, or combo name and contents. */
  info: OrderLineInfo;
  unitPrice: number;
  /** Promo discount on the whole line. */
  promoDiscount: number;
  maxQuantity: number;
  quantity: number;
  itemReason: string;
  itemCondition: string;
}

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [ReactiveFormsModule, FormsModule, RouterLink, IwnCurrencyPipe, UiPageHeaderComponent, UiSkeletonComponent, UiEmptyStateComponent, UiLoadErrorComponent, UiFormFieldComponent, UiBadgeComponent, UiOrderLineComponent],
  templateUrl: './request-return.component.html',
  styleUrl: './request-return.component.css',
})
export class RequestReturnComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder);
  private readonly orders = inject(OrderService);
  private readonly returns = inject(ReturnService);
  readonly auth = inject(AuthService);
  readonly locale = inject(LocaleService);

  readonly loading = signal(true);
  readonly submitting = signal(false);
  readonly error = signal<string | null>(null);
  readonly failed = signal(false);
  readonly order = signal<Order | null>(null);
  private orderId = 0;
  readonly lines = signal<ReturnLineRow[]>([]);
  /** Guests: secure order token from the order email link (identifies and authorises the order). */
  readonly accessToken = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    reason: ['', [Validators.required, Validators.maxLength(500)]],
    additionalNotes: ['', Validators.maxLength(1000)],
  });

  readonly conditions = ['Unopened', 'Opened', 'Damaged', 'Defective'] as const;
  readonly canRequestReturn = canRequestReturn;
  readonly statusVariant = statusVariant;
  readonly step = signal(0);
  /** Set when Continue is pressed on a step that is still incomplete. */
  readonly attempted = signal(false);

  readonly returnSteps = computed(() => {
    this.locale.locale();
    const steps: { id: ReturnStepId; label: string; icon: string }[] = [];
    steps.push(
      { id: 'reason', label: this.t('returnStepReason'), icon: 'edit_note' },
      { id: 'items', label: this.t('returnStepItems'), icon: 'inventory_2' },
      { id: 'review', label: this.t('returnStepReview'), icon: 'fact_check' },
    );
    return steps;
  });

  readonly currentKind = computed(() => this.returnSteps()[this.step()]?.id ?? 'reason');
  readonly onReview = computed(() => this.currentKind() === 'review');
  readonly progress = computed(() => ((this.step() + 1) / this.returnSteps().length) * 100);

  readonly quickReasonKeys: UiKey[] = [
    'returnReasonWrongItem',
    'returnReasonDamaged',
    'returnReasonExpired',
    'returnReasonNotAsDescribed',
    'returnReasonChangedMind',
  ];
  /** Mirrors the reason control so chip state and the counter update under OnPush. */
  readonly reasonText = signal('');

  readonly selected = computed(() => this.lines().filter((l) => l.quantity > 0));
  /** Same rounding as the API: whole fils for each line. */
  readonly promoDiscount = computed(() =>
    this.selected().reduce((sum, l) => sum + Math.round((l.promoDiscount * l.quantity * 100) / l.maxQuantity) / 100, 0)
  );
  readonly estimatedRefund = computed(
    () => this.selected().reduce((sum, l) => sum + l.unitPrice * l.quantity, 0) - this.promoDiscount()
  );

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  labelStatus(status: string | null | undefined): string {
    return statusLabel(status, (key) => this.t(key));
  }

  format(key: UiKey, values: Record<string, string | number>): string {
    return Object.entries(values).reduce((text, [k, v]) => text.replace(`{${k}}`, String(v)), this.t(key));
  }

  ngOnInit(): void {
    this.form.controls.reason.valueChanges.subscribe((value) => this.reasonText.set(value));

    const orderId = Number(this.route.snapshot.paramMap.get('orderId'));
    if (!Number.isFinite(orderId) || orderId <= 0) {
      this.error.set(this.t('invalidOrder'));
      this.loading.set(false);
      return;
    }

    const token = this.route.snapshot.queryParamMap.get('token');
    this.accessToken.set(token);
    this.orderId = orderId;
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.orders.getOrder(this.orderId, this.accessToken()).subscribe({
      next: (order) => {
        this.order.set(order);
        this.initLines(order.items);
        if (!canRequestReturn(order)) {
          this.error.set(this.t('returnNotEligible'));
        }
        this.loading.set(false);
      },
      error: (error) => {
        if (isNotFound(error)) this.error.set(this.t('couldNotLoadOrder'));
        else this.failed.set(true);
        this.loading.set(false);
      },
    });
  }

  private initLines(items: OrderLine[]): void {
    const rows: ReturnLineRow[] = [];
    for (const item of items) {
      if (!item.orderDetailId) continue;
      rows.push({
        orderDetailId: item.orderDetailId,
        title: item.title,
        titleAr: item.titleAr,
        info: item,
        unitPrice: item.unitPrice,
        promoDiscount: item.promoDiscount ?? 0,
        maxQuantity: item.quantity,
        quantity: 0,
        itemReason: '',
        itemCondition: '',
      });
    }
    this.lines.set(rows);
  }

  lineName(line: ReturnLineRow): string {
    return orderLineName(line.title, line.titleAr, line.info, this.locale.isArabic());
  }

  selectedCount(): number {
    return this.selected().length;
  }

  private patchLine(id: number, patch: Partial<ReturnLineRow>): void {
    this.lines.update((rows) => rows.map((row) => (row.orderDetailId === id ? { ...row, ...patch } : row)));
  }

  toggleLine(line: ReturnLineRow): void {
    this.patchLine(line.orderDetailId, line.quantity > 0 ? { quantity: 0 } : { quantity: line.maxQuantity });
  }

  changeQuantity(line: ReturnLineRow, delta: number): void {
    const quantity = Math.min(line.maxQuantity, Math.max(1, line.quantity + delta));
    this.patchLine(line.orderDetailId, { quantity });
  }

  setCondition(line: ReturnLineRow, value: string): void {
    this.patchLine(line.orderDetailId, { itemCondition: line.itemCondition === value ? '' : value });
  }

  setItemReason(line: ReturnLineRow, value: string): void {
    this.patchLine(line.orderDetailId, { itemReason: value });
  }

  selectAll(): void {
    this.lines.update((rows) => rows.map((row) => ({ ...row, quantity: row.quantity || row.maxQuantity })));
  }

  clearSelection(): void {
    this.lines.update((rows) => rows.map((row) => ({ ...row, quantity: 0 })));
  }

  pickReason(key: UiKey): void {
    const label = this.t(key);
    const control = this.form.controls.reason;
    control.setValue(control.value.trim() === label ? '' : label);
    control.markAsDirty();
  }

  isReasonPicked(key: UiKey): boolean {
    return this.reasonText().trim() === this.t(key);
  }

  goToStep(id: ReturnStepId): void {
    const index = this.returnSteps().findIndex((s) => s.id === id);
    if (index >= 0 && index <= this.step()) {
      this.attempted.set(false);
      this.step.set(index);
    }
  }

  conditionLabel(value: string): string {
    return returnConditionLabel(value, (key) => this.t(key));
  }

  reasonError(): string | null {
    if (!this.attempted() || this.currentKind() !== 'reason') return null;
    const control = this.form.controls.reason;
    if (control.hasError('required')) return this.t('fieldRequired');
    return control.hasError('maxlength') ? this.t('returnReasonTooLong') : null;
  }

  itemsError(): string | null {
    if (!this.attempted() || this.currentKind() !== 'items' || this.selectedCount() > 0) return null;
    return this.t('returnSelectItems');
  }

  nextStep(): void {
    if (!this.stepValid()) {
      this.attempted.set(true);
      return;
    }
    this.attempted.set(false);
    this.step.update((value) => Math.min(value + 1, this.returnSteps().length - 1));
    this.scrollToTop();
  }

  prevStep(): void {
    this.attempted.set(false);
    this.step.update((value) => Math.max(value - 1, 0));
    this.scrollToTop();
  }

  private scrollToTop(): void {
    if (typeof window !== 'undefined' && window.scrollY > 200) window.scrollTo({ top: 0, behavior: 'smooth' });
  }

  private stepValid(): boolean {
    switch (this.currentKind()) {
      case 'reason':
        return this.form.controls.reason.valid;
      case 'items':
        return this.selectedCount() > 0;
      default:
        return true;
    }
  }

  submit(): void {
    if (!this.onReview()) {
      this.nextStep();
      return;
    }
    if (this.form.invalid || !this.order() || this.submitting()) return;
    if (!canRequestReturn(this.order()!)) {
      this.error.set(this.t('returnNotEligible'));
      return;
    }

    if (this.form.invalid) {
      const steps = this.returnSteps();
      const reasonIndex = steps.findIndex((step) => step.id === 'reason');
      if (reasonIndex >= 0 && this.form.controls.reason.invalid) this.step.set(reasonIndex);
      this.attempted.set(true);
      return;
    }

    const selected = this.selected();
    if (selected.length === 0) {
      const itemsIndex = this.returnSteps().findIndex((step) => step.id === 'items');
      if (itemsIndex >= 0) this.step.set(itemsIndex);
      this.attempted.set(true);
      return;
    }

    this.submitting.set(true);
    this.error.set(null);

    const { reason, additionalNotes } = this.form.getRawValue();
    const token = this.accessToken();
    const orderId = this.order()!.id;

    this.returns
      .create({
        orderId,
        reason: reason.trim(),
        additionalNotes: additionalNotes.trim() || undefined,
        accessToken: token,
        items: selected.map((l) => ({
          orderDetailId: l.orderDetailId,
          quantity: l.quantity,
          itemReason: l.itemReason.trim() || undefined,
          itemCondition: l.itemCondition || undefined,
        })),
      })
      .subscribe({
        next: (created) => {
          void this.router.navigate(['/returns', created.id], {
            queryParams: token ? { token } : {},
          });
        },
        error: (err) => {
          this.error.set(apiErrorMessage(err, this.t('returnSubmitFailed')));
          this.submitting.set(false);
        },
      });
  }
}
