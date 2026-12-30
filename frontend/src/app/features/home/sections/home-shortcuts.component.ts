import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';

export interface HomeShortcut {
  id: string;
  label: string;
  icon: string;
  image?: string | null;
  link: unknown[];
  params?: Record<string, string>;
}

/** Large shortcuts to the departments, combos, offers, services and the finder. */
@Component({
  selector: 'app-home-shortcuts',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 class="sc__heading display-title">
      <span class="sc__heading-icon" aria-hidden="true"><span class="material-icons">grid_view</span></span>
      {{ t('homeShortcutsLabel') }}
    </h2>
    <nav class="sc" [attr.aria-label]="t('homeShortcutsLabel')">
      @for (item of items(); track item.id) {
        <a class="sc__item" [class.sc__item--icon]="!item.image" [routerLink]="item.link" [queryParams]="item.params ?? null">
          <span class="sc__disc" aria-hidden="true">
            @if (item.image) {
              <img [src]="item.image" alt="" width="112" height="112" loading="lazy" />
            } @else {
              <span class="material-icons">{{ item.icon }}</span>
            }
          </span>
          {{ item.label }}
        </a>
      }
    </nav>
  `,
  styles: `
    :host { display: block; min-width: 0; }
    .sc__heading { display: flex; align-items: center; gap: 0.5rem; margin: 0 0 0.75rem; color: rgb(var(--rgb-ink-900)); font-size: 1.0625rem; font-weight: 800; line-height: 1.25; }
    .sc__heading-icon { display: grid; flex: none; place-items: center; width: 1.9rem; height: 1.9rem; border-radius: 0.65rem; background: var(--grad-brand); color: #fff; }
    .sc__heading-icon .material-icons { font-size: 1.1rem; }
    .sc { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 0.875rem 0.4rem; }
    .sc__item {
      display: flex; flex-direction: column; align-items: center; gap: 0.45rem; min-width: 0;
      color: rgb(var(--rgb-ink-900)); font-size: 0.8125rem; font-weight: 700; line-height: 1.3; text-align: center; text-decoration: none;
      overflow-wrap: break-word; hyphens: auto;
    }
    .sc__item:hover { color: rgb(var(--rgb-brand-700)); }
    .sc__item:focus-visible { outline: 2px solid rgb(var(--rgb-brand-500)); outline-offset: 2px; border-radius: 0.75rem; }
    /* Photo tiles stay light in dark mode too: the product photos are white. */
    .sc__disc {
      display: grid; place-items: center; overflow: hidden; width: 100%; max-width: 5rem; aspect-ratio: 1; border-radius: 1.35rem;
      background: rgb(205 236 222); color: #fff; transition: transform 0.2s ease;
    }
    .sc__item:nth-child(4n + 2) .sc__disc { background: rgb(255 226 206); }
    .sc__item:nth-child(4n + 3) .sc__disc { background: rgb(208 236 242); }
    .sc__item:nth-child(4n) .sc__disc { background: rgb(226 219 252); }
    .sc__item--icon:nth-child(n) .sc__disc { background: var(--grad-berry); }
    .sc__item--icon:nth-child(4n + 2) .sc__disc { background: var(--grad-warm); }
    .sc__item--icon:nth-child(4n + 3) .sc__disc { background: linear-gradient(135deg, rgb(var(--rgb-sky-solid)), rgb(var(--rgb-violet-solid))); }
    .sc__item--icon:nth-child(4n) .sc__disc { background: var(--grad-brand); }
    .sc__disc img { width: 82%; height: 82%; object-fit: contain; mix-blend-mode: multiply; }
    .sc__disc .material-icons { font-size: 2.25rem; }
    @media (hover: hover) { .sc__item:hover .sc__disc { transform: translateY(-3px); } }
    @media (max-width: 384.98px) { .sc__item { font-size: 0.6875rem; } }
    @media (min-width: 640px) {
      .sc__heading { font-size: 1.375rem; }
      .sc__heading-icon { width: 2.25rem; height: 2.25rem; }
    }
    @media (min-width: 1024px) {
      .sc { grid-template-columns: repeat(auto-fit, minmax(6.5rem, 1fr)); gap: 1rem; }
      .sc__item { gap: 0.6rem; font-size: 0.9375rem; }
      .sc__disc { max-width: 7.5rem; border-radius: 1.75rem; }
      .sc__disc .material-icons { font-size: 3.25rem; }
    }
    @media (prefers-reduced-motion: reduce) { .sc__disc { transition: none; } .sc__item:hover .sc__disc { transform: none; } }
  `,
})
export class HomeShortcutsComponent {
  private readonly locale = inject(LocaleService);
  readonly items = input<HomeShortcut[]>([]);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
