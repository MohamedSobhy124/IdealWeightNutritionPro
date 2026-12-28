import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { LocaleService } from '../../core/services/locale.service';

export interface CheckoutStep {
  icon: string;
  labelKey: UiKey;
}

/** Where the customer is in the checkout, with the way back to the steps that are done. */
@Component({
  selector: 'app-checkout-steps',
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  templateUrl: './checkout-steps.component.html',
  styleUrl: './checkout-steps.component.css',
})
export class CheckoutStepsComponent {
  private readonly locale = inject(LocaleService);

  readonly steps = input.required<CheckoutStep[]>();
  readonly current = input.required<number>();
  /** "Step 2 of 4". */
  readonly counter = input.required<string>();
  readonly editLabel = input.required<string>();
  /** The earlier step the customer goes back to. */
  readonly chosen = output<number>();

  /** Fill of the line, 0-100. */
  readonly progress = computed(() => (this.current() / (this.steps().length - 1)) * 100);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
