import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { IwnDatePipe } from '../../core/pipes/iwn-date.pipe';

export interface UiTimelineItem {
  title: string;
  subtitle?: string | null;
  date?: string | null;
  active?: boolean;
  completed?: boolean;
  /** Material icon shown in the step circle when the step is not done yet. */
  icon?: string | null;
}

@Component({
  selector: 'ui-timeline',
  standalone: true,
  imports: [IwnDatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (layout() === 'compact') {
      <div>
        <ol class="ui-timeline--compact" [attr.aria-label]="ariaLabel()">
          @for (item of items(); track $index; let last = $last) {
            <li class="ui-timeline--compact__step" [attr.aria-current]="item.active ? 'step' : null">
              <span
                class="ui-timeline--compact__dot"
                [class.is-done]="item.completed && !item.active"
                [class.is-active]="item.active"
                aria-hidden="true"
              ></span>
              @if (!last) {
                <span class="ui-timeline--compact__line" [class.is-done]="!!item.completed" aria-hidden="true"></span>
              }
              <span class="sr-only">{{ item.title }}</span>
            </li>
          }
        </ol>
        @if (focusItem(); as current) {
          <p class="ui-timeline--compact__caption">{{ current.title }}</p>
        }
      </div>
    } @else {
    <ol class="space-y-0" [attr.aria-label]="ariaLabel()">
      @for (item of items(); track $index; let last = $last) {
        <li class="relative flex gap-4 pb-6" [class.pb-0]="last">
          @if (!last) {
            <span class="absolute start-[15px] top-8 h-[calc(100%-1rem)] w-0.5 bg-ink-200" aria-hidden="true"></span>
          }
          <span
            class="relative z-10 flex h-8 w-8 shrink-0 items-center justify-center rounded-full text-sm font-bold transition-transform"
            [class.bg-brand-solid]="item.active || item.completed"
            [class.text-white]="item.active || item.completed"
            [class.bg-ink-100]="!item.active && !item.completed"
            [class.text-ink-500]="!item.active && !item.completed"
            [class.ui-timeline-pulse]="item.active"
          >
            @if (item.completed && !item.active) {
              <span class="material-icons !text-[18px]">check</span>
            } @else if (item.icon) {
              <span class="material-icons !text-[17px]" aria-hidden="true">{{ item.icon }}</span>
            } @else {
              {{ $index + 1 }}
            }
          </span>
          <div class="min-w-0 flex-1 pt-0.5">
            <p class="font-semibold text-ink-900" [class.text-brand-600]="item.active">{{ item.title }}</p>
            @if (item.subtitle) {
              <p class="mt-0.5 text-sm text-ink-500">{{ item.subtitle }}</p>
            }
            @if (item.date) {
              <p class="mt-0.5 text-xs text-ink-600">{{ item.date | iwnDate: 'dateTime' }}</p>
            }
          </div>
        </li>
      }
    </ol>
    }
  `,
})
export class UiTimelineComponent {
  readonly items = input.required<UiTimelineItem[]>();
  readonly ariaLabel = input('Timeline');
  /** `compact` is a single row of dots plus the current step name, for list cards. */
  readonly layout = input<'vertical' | 'compact'>('vertical');

  protected readonly focusItem = computed(() => {
    const items = this.items();
    return items.find((item) => item.active) ?? [...items].reverse().find((item) => item.completed) ?? items[0] ?? null;
  });
}
