import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'ui-section-header',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div [class]="compact() ? 'sh--compact mb-3 flex items-center justify-between gap-4' : 'mb-6 flex items-end justify-between gap-4'">
      <div class="min-w-0">
        @if (eyebrow() && !compact()) {
          <p class="eyebrow mb-2">{{ eyebrow() }}</p>
        }
        <h2 [class]="compact() ? 'section-title display-title m-0 text-ink-900 text-[1.0625rem] sm:text-[1.375rem]' : 'section-title display-title m-0 text-ink-900 text-xl sm:text-2xl lg:text-[1.75rem]'">
          @if (icon()) {
            <span class="material-icons section-title__icon" aria-hidden="true">{{ icon() }}</span>
          }
          {{ title() }}
        </h2>
        @if (subtitle()) {
          <p [class]="compact() ? 'mt-1 hidden max-w-xl text-sm leading-relaxed text-ink-600 sm:block' : 'mt-1.5 max-w-xl text-sm leading-relaxed text-ink-600'">{{ subtitle() }}</p>
        }
      </div>
      @if (viewAllLink()) {
        <a
          [routerLink]="viewAllLink()!"
          [queryParams]="viewAllQueryParams()"
          class="sh__all group inline-flex min-h-11 shrink-0 items-center no-underline gap-1 text-sm font-semibold text-brand-700 hover:text-brand-800"
        >
          {{ viewAllLabel() }}
          <span class="material-icons !text-[18px] transition-transform group-hover:translate-x-0.5 rtl:rotate-180 rtl:group-hover:-translate-x-0.5" aria-hidden="true">arrow_forward</span>
        </a>
      }
    </div>
  `,
  styles: `
    .section-title__icon {
      font-size: 1.25em;
      color: rgb(var(--rgb-brand-600));
    }
  `,
})
export class UiSectionHeaderComponent {
  readonly title = input.required<string>();
  readonly subtitle = input<string | null>(null);
  readonly eyebrow = input<string | null>(null);
  readonly viewAllLink = input<string | null>(null);
  readonly viewAllQueryParams = input<Record<string, string> | null>(null);
  readonly viewAllLabel = input('View all');
  /** Smaller title with an inline bar and a pill link; hides eyebrow and (on mobile) subtitle. */
  readonly compact = input(false);
  /** Optional Material icon before the title. */
  readonly icon = input<string | null>(null);
}
