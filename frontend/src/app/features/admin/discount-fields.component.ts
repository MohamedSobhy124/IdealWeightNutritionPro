import { ChangeDetectionStrategy, Component, inject, model } from '@angular/core';
import { ControlContainer, FormsModule, NgForm } from '@angular/forms';
import { ADMIN_UI, AdminUiKey } from '../../core/i18n/admin-ui-text';
import { LocaleService } from '../../core/services/locale.service';
import { UiFormFieldComponent } from '../../shared/ui';

export type DiscountType = 'Percentage' | 'FixedAmount';

/** Percent or amount, and how much. The fields belong to the form around it. */
@Component({
  selector: 'admin-discount-fields',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, UiFormFieldComponent],
  viewProviders: [{ provide: ControlContainer, useExisting: NgForm }],
  template: `
    <div class="grid grid-cols-1 gap-4 sm:grid-cols-2">
      <div role="group" [attr.aria-label]="t('promoDiscountType')">
        <p class="ui-label m-0">{{ t('promoDiscountType') }}</p>
        <div class="flex flex-wrap gap-2">
          @for (kind of kinds; track kind.type) {
            <button type="button" class="admin-chip" [attr.aria-pressed]="type() === kind.type" (click)="setType(kind.type)">{{ t(kind.label) }}</button>
          }
        </div>
      </div>
      <ui-form-field [label]="t(type() === 'Percentage' ? 'discountPercentValue' : 'discountAmountValue')" [required]="true">
        <input
          class="ui-input"
          type="number"
          inputmode="decimal"
          min="0"
          step="0.01"
          [attr.max]="type() === 'Percentage' ? 100 : null"
          [(ngModel)]="value"
          name="discountValue"
          required
        />
      </ui-form-field>
    </div>
    @if (type() === 'Percentage') {
      <div class="mt-3 flex flex-wrap gap-2" role="group" [attr.aria-label]="t('discount')">
        @for (percent of percents; track percent) {
          <button type="button" class="admin-chip" [attr.aria-pressed]="value() === percent" (click)="setValue(percent)"><bdi>{{ percent }}%</bdi></button>
        }
      </div>
    }
  `,
})
export class DiscountFieldsComponent {
  private readonly locale = inject(LocaleService);
  private readonly form = inject(NgForm);

  readonly type = model.required<DiscountType>();
  readonly value = model.required<number>();

  readonly kinds: { type: DiscountType; label: AdminUiKey }[] = [
    { type: 'Percentage', label: 'discountPercentage' },
    { type: 'FixedAmount', label: 'discountFixed' },
  ];
  readonly percents = [5, 10, 15, 20, 25, 30, 50];

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  setType(type: DiscountType): void {
    this.type.set(type);
    this.form.form.markAsDirty();
  }

  setValue(value: number): void {
    this.value.set(value);
    this.form.form.markAsDirty();
  }
}
