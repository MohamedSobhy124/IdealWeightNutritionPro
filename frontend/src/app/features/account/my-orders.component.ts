import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { catchError, concatMap, from, map, of, toArray } from 'rxjs';
import { IwnDatePipe } from '../../core/pipes/iwn-date.pipe';
import { CartService } from '../../core/services/cart.service';
import { UiToastService } from '../../shared/ui/ui-toast.service';
import { RouterLink } from '@angular/router';
import { canRequestReturn } from '../../core/utils/return-eligibility';
import { buildOrderTimeline } from '../../core/utils/order-timeline';
import { orderLineText } from '../../core/utils/order-line-name';
import { statusLabel } from '../../core/utils/status-label';
import { LocaleService } from '../../core/services/locale.service';
import { OrderService } from '../../core/services/order.service';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { OrderSummary } from '../../core/models/order.models';
import { UiBadgeComponent, UiBadgeVariant, UiEmptyStateComponent, UiLoadErrorComponent, UiPageHeaderComponent, UiSkeletonComponent, UiTimelineComponent } from '../../shared/ui';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [RouterLink, IwnDatePipe, IwnCurrencyPipe, UiBadgeComponent, UiEmptyStateComponent, UiLoadErrorComponent, UiPageHeaderComponent, UiSkeletonComponent, UiTimelineComponent],
  templateUrl: './my-orders.component.html',
  styleUrl: './my-orders.component.css',
})
export class MyOrdersComponent implements OnInit {
  private readonly ordersApi = inject(OrderService);
  readonly locale = inject(LocaleService);

  readonly orders = signal<OrderSummary[]>([]);
  readonly loading = signal(true);
  readonly failed = signal(false);
  readonly downloadingId = signal<number | null>(null);
  readonly reorderingId = signal<number | null>(null);
  private readonly cart = inject(CartService);
  private readonly toast = inject(UiToastService);

  /** Most recent delivered order placed 21+ days ago: a gentle "time to restock?" nudge. */
  readonly restock = computed(() => {
    const now = Date.now();
    for (const order of this.orders()) {
      if (order.orderStatus !== 'Delivered') continue;
      const days = Math.floor((now - new Date(order.orderDate).getTime()) / 86_400_000);
      if (days >= 21 && days <= 120) return { order, days };
      return null;
    }
    return null;
  });

  canOrderAgain(order: OrderSummary): boolean {
    return order.orderStatus === 'Delivered';
  }

  /** Re-adds every line of a past order (same variant and quantity) to the cart. */
  orderAgain(order: OrderSummary): void {
    if (this.reorderingId()) return;
    this.reorderingId.set(order.id);
    this.ordersApi.getOrder(order.id).subscribe({
      next: (detail) => {
        from(detail.items ?? [])
          .pipe(
            concatMap((line) =>
              this.cart
                .addItem(
                  {
                    productId: line.productId,
                    quantity: line.quantity,
                    productVariantId: line.comboOfferId ? undefined : (line.productVariantId ?? undefined),
                    comboOfferId: line.comboOfferId ?? undefined,
                  },
                  { silent: true },
                )
                .pipe(
                  map(() => null),
                  catchError(() => of(orderLineText(line.title, line.titleAr, line, this.locale.isArabic()))),
                ),
            ),
            toArray(),
          )
          .subscribe((results) => {
            this.reorderingId.set(null);
            this.announceReorder(order.id, results.length, results.filter((name) => name !== null));
          });
      },
      error: (error) => {
        this.reorderingId.set(null);
        this.toast.failure(error, this.t('loadFailed'));
      },
    });
  }

  private announceReorder(orderId: number, total: number, missed: string[]): void {
    const added = total - missed.length;
    if (added === 0) {
      this.toast.error(this.t('orderAgainFailed'));
      return;
    }
    const cart = { actionLabel: this.t('viewCart'), action: () => this.cart.openDrawer() };
    if (missed.length === 0) {
      this.toast.success(this.t('orderAgainDone').replace('{n}', String(added)).replace('{id}', String(orderId)), cart);
      return;
    }
    this.toast.warning(
      this.t('orderAgainPartial').replace('{n}', String(added)).replace('{names}', missed.join(this.locale.pick(', ', '، '))),
      { ...cart, duration: 10000 },
    );
  }

  readonly canRequestReturn = canRequestReturn;

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  labelStatus(status: string | null | undefined): string {
    return statusLabel(status, (key) => this.t(key));
  }

  timelineItems(order: OrderSummary) {
    return buildOrderTimeline(order, (key) => this.t(key));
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

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.ordersApi.listMyOrders().subscribe({
      next: (orders) => {
        this.orders.set(orders);
        this.loading.set(false);
      },
      error: () => {
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }

  downloadInvoice(orderId: number): void {
    this.downloadingId.set(orderId);
    this.ordersApi.downloadInvoice(orderId).subscribe({
      next: (blob) => {
        const url = URL.createObjectURL(blob);
        const anchor = document.createElement('a');
        anchor.href = url;
        anchor.download = `Invoice-${orderId}.pdf`;
        anchor.click();
        URL.revokeObjectURL(url);
        this.downloadingId.set(null);
      },
      error: (error) => {
        this.toast.failure(error, this.t('invoiceFailed'));
        this.downloadingId.set(null);
      },
    });
  }
}
