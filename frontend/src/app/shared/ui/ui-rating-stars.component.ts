import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * Five-star rating display. Renders nothing meaningful for `rating <= 0` —
 * callers should only mount it when real review data exists.
 */
@Component({
  selector: 'ui-rating-stars',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    class: 'inline-flex items-center gap-1 align-middle',
    role: 'img',
    '[attr.aria-label]': 'ariaLabel()',
  },
  template: `
    <span class="relative inline-flex leading-none" aria-hidden="true">
      <span class="flex text-ink-200">
        @for (s of stars; track s) {
          <span class="material-icons" [style.font-size.px]="size()">star</span>
        }
      </span>
      <span class="absolute inset-y-0 start-0 flex overflow-hidden text-amber-500" [style.width.%]="fill()">
        @for (s of stars; track s) {
          <span class="material-icons shrink-0" [style.font-size.px]="size()">star</span>
        }
      </span>
    </span>
    @if (showValue()) {
      <span class="text-xs font-bold tabular-nums text-ink-800">{{ rating().toFixed(1) }}</span>
    }
    @if (count() > 0) {
      <span class="text-xs tabular-nums text-ink-500">({{ count() }})</span>
    }
  `,
})
export class UiRatingStarsComponent {
  readonly rating = input.required<number>();
  readonly count = input(0);
  readonly size = input(14);
  readonly showValue = input(false);
  /** Accessible label, e.g. "4.5 out of 5". Defaults to an English phrase. */
  readonly label = input<string | null>(null);

  protected readonly stars = [1, 2, 3, 4, 5];
  protected readonly fill = computed(() => Math.max(0, Math.min(100, (this.rating() / 5) * 100)));
  protected readonly ariaLabel = computed(
    () => this.label() ?? `${this.rating().toFixed(1)} / 5`,
  );
}
