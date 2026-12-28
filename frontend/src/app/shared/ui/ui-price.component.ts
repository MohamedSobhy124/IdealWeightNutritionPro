import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';

/**
 * Price block: current price, struck list price and a derived discount %.
 * The discount is computed from real `price`/`listPrice` — never passed in.
 */
@Component({
  selector: 'ui-price',
  standalone: true,
  imports: [IwnCurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'inline-flex flex-wrap items-baseline gap-x-2 gap-y-0.5 tabular-nums' },
  template: `
    <span
      class="font-extrabold tracking-tight"
      [class]="sizeClass()"
      [class.text-deal-red]="onSale()"
      [class.text-ink-900]="!onSale()"
    >{{ price() | iwnCurrency }}</span>
    @if (onSale()) {
      <span class="text-xs font-medium text-ink-500 line-through" [class.!text-sm]="size() === 'lg'">{{ listPrice() | iwnCurrency }}</span>
      @if (showPercent()) {
        <span class="rounded-full bg-citrus-soft px-2 py-0.5 text-[0.7rem] font-bold text-citrus-fg" dir="ltr">-{{ percent() }}%</span>
      }
    }
  `,
})
export class UiPriceComponent {
  readonly price = input.required<number>();
  readonly listPrice = input<number | null | undefined>(0);
  readonly size = input<'sm' | 'md' | 'lg'>('md');
  readonly showPercent = input(false);

  protected readonly onSale = computed(() => (this.listPrice() ?? 0) > this.price());
  protected readonly percent = computed(() => {
    const list = this.listPrice() ?? 0;
    return list > this.price() ? Math.round(((list - this.price()) / list) * 100) : 0;
  });
  protected readonly sizeClass = computed(() =>
    this.size() === 'lg' ? 'text-2xl sm:text-[1.75rem]' : this.size() === 'sm' ? 'text-sm' : 'text-[1.05rem]',
  );
}
