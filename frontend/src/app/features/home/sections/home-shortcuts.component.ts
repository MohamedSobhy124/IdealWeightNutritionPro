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
    <h2 class="home-title display-title">{{ t('homeShortcutsLabel') }}</h2>
    <nav class="sc" [attr.aria-label]="t('homeShortcutsLabel')">
      @for (item of items(); track item.id) {
        <a class="sc__item" [routerLink]="item.link" [queryParams]="item.params ?? null">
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
    .sc { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 1rem 0.4rem; margin-top: 1rem; }
    .sc__item {
      display: flex; flex-direction: column; align-items: center; gap: 0.5rem; min-width: 0;
      color: rgb(var(--rgb-ink-900)); font-size: 0.8125rem; font-weight: 700; line-height: 1.3; text-align: center; text-decoration: none;
      overflow-wrap: break-word; hyphens: auto;
    }
    .sc__item:hover { color: rgb(var(--rgb-brand-700)); }
    .sc__item:focus-visible { outline: 2px solid rgb(var(--rgb-brand-500)); outline-offset: 2px; border-radius: 0.75rem; }
    /* Light tiles with dark icons, also in dark mode: product photos are white. */
    .sc__disc {
      display: grid; place-items: center; overflow: hidden; width: 100%; max-width: 5.25rem; aspect-ratio: 1; border-radius: 1.35rem;
      background: rgb(190 226 207); color: rgb(var(--rgb-deal-fg)); transition: transform 0.2s ease;
    }
    .sc__item:nth-child(3n + 2) .sc__disc { background: rgb(var(--rgb-deal)); }
    .sc__item:nth-child(3n) .sc__disc { background: rgb(var(--rgb-photo)); }
    .sc__item:has(.material-icons):nth-child(3n) .sc__disc { background: rgb(var(--rgb-brand-solid)); color: rgb(var(--rgb-deal)); }
    .sc__item:hover .sc__disc { transform: translateY(-3px); }
    .sc__disc img { width: 82%; height: 82%; object-fit: contain; mix-blend-mode: multiply; }
    .sc__disc .material-icons { font-size: 2.35rem; }
    @media (max-width: 359.98px) { .sc__item { font-size: 0.6875rem; } }
    @media (min-width: 1024px) {
      .sc { grid-template-columns: repeat(auto-fit, minmax(6.5rem, 1fr)); gap: 1rem; margin-top: 1.25rem; }
      .sc__item { gap: 0.7rem; font-size: 1rem; }
      .sc__disc { max-width: 8.5rem; border-radius: 2rem; }
      .sc__disc .material-icons { font-size: 3.5rem; }
    }
    @media (prefers-reduced-motion: reduce) { .sc__disc { transition: none; } }
  `,
})
export class HomeShortcutsComponent {
  private readonly locale = inject(LocaleService);
  readonly items = input<HomeShortcut[]>([]);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
