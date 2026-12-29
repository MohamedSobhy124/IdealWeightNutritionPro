import { NgTemplateOutlet, isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, PLATFORM_ID, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { IwnDatePipe } from '../../core/pipes/iwn-date.pipe';
import { Order } from '../../core/models/order.models';
import { OrderService } from '../../core/services/order.service';
import { AuthService } from '../../core/services/auth.service';
import { CartService } from '../../core/services/cart.service';
import { CheckoutDraftService, PlacedOrder, cartContents } from '../../core/services/checkout-draft.service';
import { CheckoutService } from '../../core/services/checkout.service';
import { LocaleService } from '../../core/services/locale.service';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { OrderOutcome, orderOutcome } from '../../core/utils/order-outcome';
import { canRequestReturn } from '../../core/utils/return-eligibility';
import { buildOrderTimeline } from '../../core/utils/order-timeline';
import { statusLabel } from '../../core/utils/status-label';

import { UiBadgeComponent, UiCardComponent, UiEmptyStateComponent, UiOrderLineComponent, UiPageHeaderComponent, UiSkeletonComponent, UiTimelineComponent, statusVariant, UiToastService } from '../../shared/ui';

/** How long to wait before asking the payment provider again by itself. */
const RECHECK_AFTER_MS = 4000;

/** What the top of the page says for each outcome. */
const HEADINGS: Record<OrderOutcome, { icon: string; title: UiKey; lead: UiKey | null; tone: string }> = {
  confirmed: { icon: 'check_circle', title: 'orderConfirmed', lead: 'orderPlaced', tone: 'order-success-mark' },
  awaitingPayment: { icon: 'schedule', title: 'orderAwaitingTitle', lead: 'orderAwaitingLead', tone: 'bg-warning-soft text-warning-fg' },
  paymentFailed: { icon: 'error_outline', title: 'orderFailedTitle', lead: 'orderFailedLead', tone: 'bg-danger-soft text-danger-fg' },
  cancelled: { icon: 'cancel', title: 'orderCancelledTitle', lead: 'orderCancelledLead', tone: 'bg-surface-muted text-ink-700' },
  paidAfterCancel: { icon: 'cancel', title: 'orderCancelledTitle', lead: 'orderPaidAfterCancelLead', tone: 'bg-warning-soft text-warning-fg' },
  returned: { icon: 'undo', title: 'orderReturnedTitle', lead: null, tone: 'bg-surface-muted text-ink-700' },
};

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [RouterLink, IwnDatePipe, NgTemplateOutlet, IwnCurrencyPipe, UiPageHeaderComponent, UiCardComponent, UiSkeletonComponent, UiEmptyStateComponent, UiBadgeComponent, UiTimelineComponent, UiOrderLineComponent],
  templateUrl: './order-confirmation.component.html',
  styleUrl: './order-confirmation.component.css',
})
export class OrderConfirmationComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly orders = inject(OrderService);
  private readonly checkout = inject(CheckoutService);
  private readonly cart = inject(CartService);
  private readonly draft = inject(CheckoutDraftService);
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly destroyRef = inject(DestroyRef);
  readonly auth = inject(AuthService);
  readonly locale = inject(LocaleService);
  private readonly toast = inject(UiToastService);

  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  /** True when the order exists but this visitor can't open it (no/invalid secure link, or not signed in). */
  readonly accessDenied = signal(false);
  /** The order was placed in this tab: its number is known even when its details can't be opened. */
  readonly placed = signal<PlacedOrder | null>(null);
  /** Payment state of an order that can't be opened here, as the payment check reported it. */
  private readonly checkedOutcome = signal<OrderOutcome | null>(null);
  readonly order = signal<Order | null>(null);
  /** Secure order token from the email link (or from checkout), sent with every request for this order. */
  readonly accessToken = signal<string | null>(null);
  readonly downloadingInvoice = signal(false);
  readonly checkingPayment = signal(false);
  readonly paymentNote = signal<UiKey | null>(null);
  readonly outcome = computed<OrderOutcome>(() => {
    const order = this.order();
    return order ? orderOutcome(order) : (this.checkedOutcome() ?? 'awaitingPayment');
  });
  readonly heading = computed(() => HEADINGS[this.outcome()]);
  /** The order went to an account that is not signed in here. */
  readonly inOtherAccount = computed(() => {
    const placed = this.placed();
    return !this.order() && !!placed && (placed.accountCreated || placed.accountLinked) && !this.auth.isAuthenticated();
  });
  readonly canRequestReturn = canRequestReturn;
  readonly statusVariant = statusVariant;

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  labelStatus(status: string | null | undefined): string {
    return statusLabel(status, (key) => this.t(key));
  }

  timelineItems(order: Order) {
    return buildOrderTimeline(order, (key) => this.t(key));
  }

  ngOnInit(): void {
    const id = Number(this.route.snapshot.paramMap.get('id'));
    if (!Number.isFinite(id)) {
      this.error.set(this.t('invalidOrder'));
      this.loading.set(false);
      return;
    }

    const token = this.route.snapshot.queryParamMap.get('token');
    this.accessToken.set(token);
    this.placed.set(this.draft.placed(id));

    this.orders.getOrder(id, token).subscribe({
      next: (order) => {
        this.showOrder(order);
        this.loading.set(false);
        if (this.inBrowser && this.outcome() === 'awaitingPayment') {
          const timer = setTimeout(() => this.checkPayment(), RECHECK_AFTER_MS);
          this.destroyRef.onDestroy(() => clearTimeout(timer));
        }
      },
      error: (err: { status?: number }) => {
        // 404 = no such order *or* no access; the API deliberately doesn't say which.
        if (err?.status === 404) {
          this.accessDenied.set(true);
          if (this.inOtherAccount()) {
            this.checkPayment();
            return;
          }
        } else {
          this.error.set(this.t('couldNotLoadOrder'));
        }
        this.loading.set(false);
      },
    });
  }

  /** Asks the payment provider whether the payment arrived, then shows the order as it is now. */
  checkPayment(): void {
    const id = this.order()?.id ?? this.placed()?.orderId;
    if (!id || this.checkingPayment()) return;
    this.checkingPayment.set(true);
    this.paymentNote.set(null);
    this.checkout.completePayment(id, { paymentKey: this.placed()?.paymentKey, accessToken: this.accessToken() }).subscribe({
      next: (result) => {
        const order = this.order();
        if (order) {
          this.showOrder({ ...order, orderStatus: result.orderStatus, paymentStatus: result.paymentStatus });
        } else {
          this.checkedOutcome.set(orderOutcome(result));
          this.forgetCheckout();
        }
        this.endCheck(this.outcome() === 'awaitingPayment' ? 'paymentNotFoundYet' : null);
      },
      error: () => this.endCheck('couldNotCheckPayment'),
    });
  }

  private endCheck(note: UiKey | null): void {
    this.paymentNote.set(note);
    this.checkingPayment.set(false);
    this.loading.set(false);
  }

  private showOrder(order: Order): void {
    this.order.set(order);
    this.forgetCheckout();
  }

  /** A confirmed order empties the cart, and the next checkout starts clean. */
  private forgetCheckout(): void {
    const placed = this.placed();
    if (!this.inBrowser || !placed || this.outcome() !== 'confirmed') return;
    this.draft.clear();
    this.cart.load().subscribe({
      next: (cart) => {
        if (!placed.cart) return;
        this.draft.rememberPlaced({ ...placed, cart: undefined });
        // The payment can be confirmed without this browser, and then the ordered items are still in the cart.
        if (cart.items.length && cartContents(cart.items) === placed.cart) {
          this.cart.clear().subscribe({ error: () => undefined });
        }
      },
      error: () => undefined,
    });
  }

  downloadInvoice(): void {
    const order = this.order();
    if (!order) return;
    this.downloadingInvoice.set(true);
    this.orders.downloadInvoice(order.id, this.accessToken()).subscribe({
      next: (blob) => {
        const url = URL.createObjectURL(blob);
        const anchor = document.createElement('a');
        anchor.href = url;
        anchor.download = `Invoice-${order.id}.pdf`;
        anchor.click();
        URL.revokeObjectURL(url);
        this.downloadingInvoice.set(false);
      },
      error: (error) => {
        this.toast.failure(error, this.t('invoiceFailed'));
        this.downloadingInvoice.set(false);
      },
    });
  }
}
