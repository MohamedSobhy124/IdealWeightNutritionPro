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
          class="sh__all group inline-flex shrink-0 items-center gap-1 text-sm font-semibold text-brand-700 hover:text-brand-800"
        >
          {{ viewAllLabel() }}
          <span class="material-icons !text-[18px] transition-transform group-hover:translate-x-0.5 rtl:rotate-180 rtl:group-hover:-translate-x-0.5" aria-hidden="true">arrow_forward</span>
        </a>
      }
    </div>
  `,
  styles: `
    .section-title::before {
      content: '';
      display: block;
      width: 2.5rem;
      height: 0.25rem;
      margin-bottom: 0.55rem;
      border-radius: 999px;
      background: var(--grad-spark);
      box-shadow: 0 4px 10px -4px rgb(var(--rgb-lime) / 0.8);
    }
    /* Compact: a short bar beside the title instead of above it, "See all" as a pill. */
    .sh--compact .section-title {
      display: flex;
      align-items: center;
      gap: 0.5rem;
      line-height: 1.25;
    }
    .sh--compact .section-title::before {
      width: 0.3rem;
      height: 1.15em;
      margin: 0;
      flex: none;
      background: var(--grad-brand);
      box-shadow: none;
    }
    .section-title__icon {
      font-size: 1.25em;
      color: rgb(var(--rgb-brand-600));
    }
    .sh--compact .sh__all {
      min-height: 2rem;
      padding: 0.25rem 0.8rem;
      border-radius: 999px;
      font-size: 0.8125rem;
      background: rgb(var(--rgb-brand-500) / 0.1);
    }
    .sh--compact .sh__all .material-icons { font-size: 16px !important; }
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
