import { ChangeDetectionStrategy, Component, input } from '@angular/core';

export interface HomeWhyPoint {
  icon: string;
  title: string;
  lead: string;
}

/** Reasons to shop here, each with a large icon. */
@Component({
  selector: 'app-home-why',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section [attr.aria-label]="heading()">
      <h2 class="home-title display-title">{{ heading() }}</h2>
      <ul class="wy">
        @for (point of points(); track point.title) {
          <li class="wy__card">
            <span class="wy__icon" aria-hidden="true"><span class="material-icons">{{ point.icon }}</span></span>
            <div>
              <h3 class="wy__title">{{ point.title }}</h3>
              <p class="wy__lead">{{ point.lead }}</p>
            </div>
          </li>
        }
      </ul>
    </section>
  `,
  styles: `
    :host { display: block; min-width: 0; }
    .wy { display: grid; gap: 0.75rem; margin: 1rem 0 0; padding: 0; list-style: none; }
    .wy__card { display: flex; align-items: center; gap: 1rem; padding: 1rem; border: 1px solid rgb(var(--rgb-ink-200)); border-radius: 1rem; background: rgb(var(--rgb-surface-raised)); }
    .wy__icon { display: grid; flex: none; place-items: center; width: 3.75rem; height: 3.75rem; border-radius: 1.1rem; background: rgb(var(--rgb-brand-solid)); color: rgb(var(--rgb-deal)); }
    .wy__card:nth-child(even) .wy__icon { background: rgb(var(--rgb-deal)); color: rgb(var(--rgb-deal-fg)); }
    .wy__icon .material-icons { font-size: 2.1rem; }
    .wy__title { margin: 0; color: rgb(var(--rgb-ink-900)); font-size: 1.0625rem; font-weight: 800; line-height: 1.35; }
    .wy__lead { margin: 0.25rem 0 0; color: rgb(var(--rgb-ink-700)); font-size: 0.875rem; line-height: 1.55; }
    @media (min-width: 640px) { .wy { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
    @media (min-width: 1024px) {
      .wy { grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 1rem; }
      .wy__card { flex-direction: column; align-items: flex-start; padding: 1.5rem; }
      .wy__icon { width: 4.5rem; height: 4.5rem; }
      .wy__icon .material-icons { font-size: 2.5rem; }
      .wy__title { font-size: 1.2rem; }
      .wy__lead { font-size: 0.9375rem; }
    }
  `,
})
export class HomeWhyComponent {
  readonly heading = input.required<string>();
  readonly points = input<HomeWhyPoint[]>([]);
}
