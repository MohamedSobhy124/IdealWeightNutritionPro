import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { UI } from '../../core/i18n/ui-text';
import { OrderLineContent, OrderLineInfo } from '../../core/models/order.models';
import { LocaleService } from '../../core/services/locale.service';
import { orderLineName } from '../../core/utils/order-line-name';

/** What was bought on one order line: the product and its variant, or the combo and what is in it. */
@Component({
  selector: 'ui-order-line',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  // Only spans, so it can also sit inside a button.
  template: `
    <span class="block"><bdi>{{ name() }}</bdi><ng-content /></span>
    @if (variant(); as v) {
      <span class="mt-0.5 block text-xs font-normal text-ink-500"><bdi>{{ v }}</bdi></span>
    }
    @if (line().comboName && line().contents?.length) {
      <span class="mt-1 block text-xs font-normal text-ink-500">{{ contentsLabel() ?? defaultLabel() }}</span>
      @for (item of line().contents; track $index) {
        <span class="mt-0.5 block ps-3 text-xs font-normal text-ink-700">
          {{ item.quantity }} × <bdi>{{ titleOf(item) }}</bdi>&ngsp;
          @if (variantOf(item); as v) {
            <span class="text-ink-500">(<bdi>{{ v }}</bdi>)</span>
          }
        </span>
      }
    }
  `,
  host: { class: 'block min-w-0' },
})
export class UiOrderLineComponent {
  private readonly locale = inject(LocaleService);

  readonly title = input.required<string>();
  readonly titleAr = input<string | null | undefined>(null);
  readonly line = input.required<OrderLineInfo>();
  /** Replaces the text above the combo's contents. */
  readonly contentsLabel = input<string | null>(null);

  protected readonly name = computed(() => orderLineName(this.title(), this.titleAr(), this.line(), this.locale.isArabic()));
  protected readonly variant = computed(() => (this.line().comboName ? null : this.variantOf(this.line())));
  protected readonly defaultLabel = computed(() => (this.locale.isArabic() ? UI.comboContains.ar : UI.comboContains.en));

  protected titleOf(item: OrderLineContent): string {
    return this.locale.pick(item.title, item.titleAr);
  }

  protected variantOf(item: OrderLineInfo | OrderLineContent): string | null {
    return (this.locale.isArabic() ? item.variantNameAr : item.variantName) || item.variantName || null;
  }
}
