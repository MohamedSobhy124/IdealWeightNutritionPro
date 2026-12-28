import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { CartItem } from '../../core/models/cart.models';
import { ShippingQuoteResponse } from '../../core/models/checkout.models';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { CatalogueService } from '../../core/services/catalogue.service';
import { LocaleService } from '../../core/services/locale.service';
import { cartPriceChange } from '../../core/utils/cart-price-change';
import { formatIwnCurrency } from '../../core/utils/iwn-currency';
import { chosenOption } from '../../core/utils/order-line-name';

/** What is ordered and what it costs: beside the form on a wide screen, inside it on a phone. */
@Component({
  selector: 'app-checkout-summary',
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [IwnCurrencyPipe],
  templateUrl: './checkout-summary.component.html',
  styleUrl: './checkout-summary.component.css',
})
export class CheckoutSummaryComponent {
  private readonly locale = inject(LocaleService);
  readonly catalogue = inject(CatalogueService);

  readonly items = input.required<CartItem[]>();
  /** The totals with delivery, once the city is known. */
  readonly quote = input.required<ShippingQuoteResponse | null>();
  /** Subtotal and discount of the cart, shown until there is a quote. */
  readonly subtotal = input.required<number>();
  readonly discount = input.required<number>();
  readonly promoCode = input.required<string | null>();
  readonly total = input.required<number>();
  readonly totalLabel = input.required<string>();
  /** In place of the delivery charge while there is none. */
  readonly shippingPending = input.required<string>();

  readonly discountNow = computed(() => this.quote()?.discount ?? this.discount());

  /** 0–100: how close the subtotal is to the free-delivery threshold. */
  readonly freeDeliveryProgress = computed(() => {
    const q = this.quote();
    const threshold = q?.freeDeliveryThreshold ?? 0;
    if (!q?.freeDeliveryAvailable || threshold <= 0) return 100;
    return Math.min(100, Math.max(0, Math.round((q.subtotal / threshold) * 100)));
  });

  readonly freeDeliveryRemainingText = computed(() =>
    this.t('freeDeliveryRemaining').replace(
      '{amount}',
      formatIwnCurrency(this.quote()?.amountRemainingForFreeDelivery ?? 0, this.locale),
    ),
  );

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  itemTitle(item: CartItem): string {
    return this.locale.pick(item.title, item.titleAr);
  }

  option(item: CartItem): string | null {
    return chosenOption(item, this.locale.isArabic());
  }

  priceChange(item: CartItem): string {
    return cartPriceChange(item, this.locale);
  }
}
