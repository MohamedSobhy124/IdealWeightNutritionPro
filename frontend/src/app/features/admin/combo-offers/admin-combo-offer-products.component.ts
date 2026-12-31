import { ChangeDetectionStrategy, Component, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { finalize } from 'rxjs';
import { AdminComboOfferItem } from '../../../core/models/admin-combo-offer.models';
import { IwnCurrencyPipe } from '../../../core/pipes/iwn-currency.pipe';
import { AdminComboOfferService } from '../../../core/services/admin-combo-offer.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { UiCardComponent, UiSpinnerComponent } from '../../../shared/ui';
import { OfferItems } from '../offer-items';
import { OfferProductPickerComponent } from '../offer-product-picker.component';

interface ComboItemEdit {
  quantity: number | null;
  displayOrder: number | null;
  isRequired: boolean;
}

const wholeFrom = (least: number, value: number | null): value is number => value != null && Number.isInteger(value) && value >= least;

/** The products of a combo: find one, say how many, and change those already in. */
@Component({
  selector: 'admin-combo-offer-products',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, IwnCurrencyPipe, OfferProductPickerComponent, UiCardComponent, UiSpinnerComponent],
  templateUrl: './admin-combo-offer-products.component.html',
  styleUrl: '../offer-products.css',
  host: { style: '--op-fields: 13rem' },
})
export class AdminComboOfferProductsComponent extends OfferItems<AdminComboOfferItem, ComboItemEdit> {
  private readonly comboApi = inject(AdminComboOfferService);

  readonly picker = viewChild.required(OfferProductPickerComponent);
  readonly quantity = signal<number | null>(1);
  readonly required = signal(true);
  readonly adding = signal(false);
  readonly addError = signal<string | null>(null);

  /** What the products cost today without the combo, with the quantities as they are typed now. */
  readonly boughtSeparately = computed(() =>
    this.items().reduce((sum, item) => sum + (item.normalPrice ?? 0) * (this.edit(item).quantity ?? 0), 0),
  );

  protected readonly invalidText = 'comboItemFieldsRequired';
  protected readonly removeQuestion = 'comboRemoveConfirm';

  add(): void {
    const product = this.picker().product();
    const quantity = this.quantity();
    if (!product || this.adding()) return;
    if (!wholeFrom(1, quantity)) {
      this.addError.set(this.t(this.invalidText));
      return;
    }
    this.adding.set(true);
    this.addError.set(null);
    this.comboApi
      .addItem(this.offerId(), { ...product, quantity, isRequired: this.required() })
      .pipe(finalize(() => this.adding.set(false)))
      .subscribe({
        next: (item) => {
          this.items.update((list) => [...list, item]);
          this.toast.success(this.t('comboItemAdded'));
          this.picker().added(product, false);
          this.quantity.set(1);
          this.required.set(true);
        },
        error: (err) => this.addError.set(apiErrorMessage(err, this.t('actionFailed'))),
      });
  }

  /** Orders can be equal; the list keeps those as they were. */
  readonly sorted = computed(() => [...this.items()].sort((a, b) => a.displayOrder - b.displayOrder));

  protected saved({ quantity, displayOrder, isRequired }: AdminComboOfferItem): ComboItemEdit {
    return { quantity, displayOrder, isRequired };
  }

  isValid(item: AdminComboOfferItem): boolean {
    const { quantity, displayOrder } = this.edit(item);
    return wholeFrom(1, quantity) && wholeFrom(0, displayOrder);
  }

  protected sendEdit(item: AdminComboOfferItem, { quantity, displayOrder, isRequired }: ComboItemEdit) {
    return this.comboApi.updateItem(this.offerId(), item.id, { quantity: quantity!, displayOrder: displayOrder!, isRequired });
  }

  protected sendRemoval(item: AdminComboOfferItem) {
    return this.comboApi.removeItem(item.id);
  }
}
