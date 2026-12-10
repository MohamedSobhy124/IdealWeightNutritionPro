import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { catchError, concatMap, from, map, of, toArray } from 'rxjs';
import { CartService } from '../../core/services/cart.service';
import { UiToastService } from '../../shared/ui/ui-toast.service';
import { RouterLink } from '@angular/router';
import { canRequestReturn } from '../../core/utils/return-eligibility';
import { buildOrderTimeline } from '../../core/utils/order-timeline';
import { statusLabel } from '../../core/utils/status-label';
import { LocaleService } from '../../core/services/locale.service';
import { OrderService } from '../../core/services/order.service';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { OrderSummary } from '../../core/models/order.models';
import { UiBadgeComponent, UiBadgeVariant, UiEmptyStateComponent, UiPageHeaderComponent, UiSkeletonComponent, UiTimelineComponent } from '../../shared/ui';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [RouterLink, DatePipe, IwnCurrencyPipe, UiBadgeComponent, UiEmptyStateComponent, UiPageHeaderComponent, UiSkeletonComponent, UiTimelineComponent],
  templateUrl: './my-orders.component.html',
  styleUrl: './my-orders.component.css',
})
export class MyOrdersComponent implements OnInit {
  private readonly ordersApi = inject(OrderService);
  readonly locale = inject(LocaleService);

  readonly orders = signal<OrderSummary[]>([]);
  readonly loading = signal(true);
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
        const lines = detail.items ?? [];
        from(lines)
          .pipe(
            concatMap((line) =>
              this.cart
                .addItem(
                  { productId: line.productId, quantity: line.quantity, productVariantId: line.productVariantId ?? undefined },
                  { silent: true },
                )
                .pipe(
                  map(() => true),
                  catchError(() => of(false)),
                ),
            ),
            toArray(),
          )
          .subscribe((results) => {
            this.reorderingId.set(null);
            const added = results.filter(Boolean).length;
            const missed = results.length - added;
            if (added === 0) {
              this.toast.error(this.t('orderAgainFailed'));
              return;
            }
            const message = missed > 0
              ? this.t('orderAgainPartial').replace('{n}', String(added)).replace('{m}', String(missed))
              : this.t('orderAgainDone').replace('{n}', String(added)).replace('{id}', String(order.id));
            this.toast.success(message, { actionLabel: this.t('viewCart'), action: () => this.cart.openDrawer() });
          });
      },
      error: () => {
        this.reorderingId.set(null);
        this.toast.error(this.t('orderAgainFailed'));
      },
    });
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
    this.ordersApi.listMyOrders().subscribe({
      next: (orders) => {
        this.orders.set(orders);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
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
      error: () => this.downloadingId.set(null),
    });
  }
}
