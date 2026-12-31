import { ChangeDetectionStrategy, Component, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { finalize } from 'rxjs';
import { AdminFlashSaleItem } from '../../../core/models/admin-flash-sale.models';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { AdminFlashSaleService } from '../../../core/services/admin-flash-sale.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { UiCardComponent, UiSpinnerComponent } from '../../../shared/ui';
import { OfferItems } from '../offer-items';
import { OfferProductPickerComponent } from '../offer-product-picker.component';

interface FlashItemEdit {
  price: number | null;
  quantity: number | null;
}

/** Percent off, whole; null when the price is no lower. */
export function percentOff(normal: number | null | undefined, price: number | null): number | null {
  if (!normal || price == null || price <= 0 || price >= normal) return null;
  return Math.round((1 - price / normal) * 100);
}

const validPrice = (price: number | null): price is number => price != null && price > 0;
const validQuantity = (quantity: number | null): quantity is number => quantity != null && Number.isInteger(quantity) && quantity >= 1;

/** The products of a flash sale: find one, price it where it stands, and change those already in. */
@Component({
  selector: 'admin-flash-sale-products',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, IwnCurrencyPipe, OfferProductPickerComponent, UiCardComponent, UiSpinnerComponent],
  templateUrl: './admin-flash-sale-products.component.html',
  styleUrl: '../offer-products.css',
})
export class AdminFlashSaleProductsComponent extends OfferItems<AdminFlashSaleItem, FlashItemEdit> {
  private readonly flashApi = inject(AdminFlashSaleService);

  readonly picker = viewChild.required(OfferProductPickerComponent);
  readonly discounts = [10, 15, 20, 25, 30, 50];

  readonly percent = signal<number | null>(null);
  readonly price = signal<number | null>(null);
  readonly quantity = signal<number | null>(10);
  readonly adding = signal(false);
  readonly addError = signal<string | null>(null);

  readonly saving = computed(() => {
    const price = this.price();
    const normal = this.picker().normalPrice();
    return price && price > 0 && price < normal ? normal - price : 0;
  });
  readonly notCheaper = computed(() => !!this.picker().normalPrice() && (this.price() ?? 0) >= this.picker().normalPrice());

  protected readonly invalidText = 'flashSaleItemRequired';
  protected readonly removeQuestion = 'flashSaleRemoveConfirm';

  setPercent(percent: number | null): void {
    this.percent.set(percent);
    this.applyPercent();
  }

  setPrice(price: number | null): void {
    this.price.set(price);
    this.percent.set(percentOff(this.picker().normalPrice(), price));
    this.addError.set(null);
  }

  /** The discount stays from one product to the next, so a whole range at 20% needs no typing. */
  applyPercent(): void {
    const percent = this.percent();
    const normal = this.picker().normalPrice();
    this.addError.set(null);
    this.price.set(percent && percent > 0 && percent < 100 && normal ? Math.round(normal * (100 - percent)) / 100 : null);
  }

  add(): void {
    const product = this.picker().product();
    const price = this.price();
    const quantity = this.quantity();
    if (!product || this.adding()) return;
    if (!validPrice(price) || !validQuantity(quantity)) {
      this.addError.set(this.t(this.invalidText));
      return;
    }
    this.adding.set(true);
    this.addError.set(null);
    this.flashApi
      .addItem(this.offerId(), { ...product, flashSalePrice: price, flashSaleQuantity: quantity })
      .pipe(finalize(() => this.adding.set(false)))
      .subscribe({
        next: (item) => {
          this.items.update((list) => [...list, item]);
          this.toast.success(this.t('flashSaleItemAdded'));
          this.picker().added(product, true);
        },
        error: (err) => this.addError.set(apiErrorMessage(err, this.t('actionFailed'))),
      });
  }

  off(item: AdminFlashSaleItem): number | null {
    return percentOff(item.normalPrice, this.edit(item).price);
  }

  itemNotCheaper(item: AdminFlashSaleItem): boolean {
    return !!item.normalPrice && (this.edit(item).price ?? 0) >= item.normalPrice;
  }

  protected saved(item: AdminFlashSaleItem): FlashItemEdit {
    return { price: item.flashSalePrice, quantity: item.flashSaleQuantity };
  }

  /** Only a changed field counts: a sold-out product has quantity 0 and may still get a new price. */
  isValid(item: AdminFlashSaleItem): boolean {
    const { price, quantity } = this.edit(item);
    return (price === item.flashSalePrice || validPrice(price)) && (quantity === item.flashSaleQuantity || validQuantity(quantity));
  }

  protected sendEdit(item: AdminFlashSaleItem, { price, quantity }: FlashItemEdit) {
    return this.flashApi.updateItem(item.id, {
      ...(price !== item.flashSalePrice && { flashSalePrice: price! }),
      ...(quantity !== item.flashSaleQuantity && { flashSaleQuantity: quantity! }),
    });
  }

  protected sendRemoval(item: AdminFlashSaleItem) {
    return this.flashApi.removeItem(item.id);
  }
}
