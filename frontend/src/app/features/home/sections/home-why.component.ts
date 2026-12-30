import { ChangeDetectionStrategy, Component, input } from '@angular/core';

export interface HomeWhyPoint {
  icon: string;
  title: string;
  lead: string;
}

/** Reasons to shop here, each with its own coloured icon. */
@Component({
  selector: 'app-home-why',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section [attr.aria-label]="heading()">
      <h2 class="wy__heading display-title">
        <span class="wy__heading-icon" aria-hidden="true"><span class="material-icons">thumb_up</span></span>
        {{ heading() }}
      </h2>
      <ul class="wy">
        @for (point of points(); track point.title) {
          <li class="wy__card">
            <span class="wy__icon" aria-hidden="true"><span class="material-icons">{{ point.icon }}</span></span>
            <div class="wy__text">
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
    .wy__heading { display: flex; align-items: center; gap: 0.5rem; margin: 0 0 0.65rem; color: rgb(var(--rgb-ink-900)); font-size: 1.0625rem; font-weight: 800; line-height: 1.25; }
    .wy__heading-icon { display: grid; flex: none; place-items: center; width: 1.9rem; height: 1.9rem; border-radius: 0.65rem; background: var(--grad-brand); color: #fff; }
    .wy__heading-icon .material-icons { font-size: 1.1rem; }
    .wy { display: grid; gap: 0.5rem; margin: 0; padding: 0; list-style: none; }
    .wy__card {
      --wy-bg: var(--rgb-brand-100); --wy-fg: var(--rgb-brand-700);
      display: flex; align-items: center; gap: 0.75rem; padding: 0.7rem 0.8rem; border: 1px solid rgb(var(--rgb-ink-200)); border-radius: 1rem; background: rgb(var(--rgb-surface-raised));
    }
    .wy__card:nth-child(2) { --wy-bg: var(--rgb-sky-soft); --wy-fg: var(--rgb-sky-fg); }
    .wy__card:nth-child(3) { --wy-bg: var(--rgb-citrus-soft); --wy-fg: var(--rgb-citrus-fg); }
    .wy__card:nth-child(4) { --wy-bg: var(--rgb-violet-soft); --wy-fg: var(--rgb-violet-fg); }
    .wy__icon { display: grid; flex: none; place-items: center; width: 2.75rem; height: 2.75rem; border-radius: 0.85rem; background: rgb(var(--wy-bg)); color: rgb(var(--wy-fg)); }
    .wy__icon .material-icons { font-size: 1.55rem; }
    .wy__text { min-width: 0; }
    .wy__title { margin: 0; color: rgb(var(--rgb-ink-900)); font-size: 0.9375rem; font-weight: 800; line-height: 1.35; }
    .wy__lead { margin: 0.1rem 0 0; color: rgb(var(--rgb-ink-600)); font-size: 0.8125rem; line-height: 1.5; }
    @media (min-width: 640px) {
      .wy__heading { font-size: 1.375rem; }
      .wy__heading-icon { width: 2.25rem; height: 2.25rem; }
      .wy { grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 0.75rem; }
      .wy__card { padding: 1rem; }
    }
    @media (min-width: 1024px) {
      .wy { grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 1rem; }
      .wy__card { flex-direction: column; align-items: flex-start; gap: 0.9rem; padding: 1.35rem; border-radius: 1.25rem; }
      .wy__icon { width: 4rem; height: 4rem; border-radius: 1.1rem; }
      .wy__icon .material-icons { font-size: 2.2rem; }
      .wy__title { font-size: 1.125rem; }
      .wy__lead { margin-top: 0.3rem; font-size: 0.9375rem; }
    }
  `,
})
export class HomeWhyComponent {
  readonly heading = input.required<string>();
  readonly points = input<HomeWhyPoint[]>([]);
}
