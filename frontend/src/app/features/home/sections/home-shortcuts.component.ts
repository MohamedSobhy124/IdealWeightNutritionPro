import { DOCUMENT } from '@angular/common';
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
  fragment?: string;
}

/** Round shortcuts to the departments, combos, brands, services and the finder. */
@Component({
  selector: 'app-home-shortcuts',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nav class="sc" [attr.aria-label]="t('homeShortcutsLabel')">
      @for (item of items(); track item.id) {
        <a class="sc__item" [routerLink]="item.link" [queryParams]="item.params ?? null" [fragment]="item.fragment" (click)="jump(item)">
          <span class="sc__disc" aria-hidden="true">
            @if (item.image) {
              <img [src]="item.image" alt="" width="64" height="64" loading="lazy" />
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
    .sc {
      display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 0.9rem 0.2rem; padding: 0.9rem 0.25rem;
      border: 1px solid rgb(var(--rgb-ink-200)); border-radius: 0.75rem;
    }
    .sc__item {
      display: flex; flex-direction: column; align-items: center; gap: 0.4rem; min-width: 0; padding-inline: 0;
      color: rgb(var(--rgb-ink-900)); font-size: 0.75rem; font-weight: 600; line-height: 1.3; text-align: center; text-decoration: none;
      overflow-wrap: break-word; hyphens: auto;
    }
    .sc__item:hover { color: rgb(var(--rgb-brand-700)); }
    .sc__item:focus-visible { outline: 2px solid rgb(var(--rgb-brand-500)); outline-offset: 2px; border-radius: 0.5rem; }
    .sc__disc {
      display: grid; place-items: center; overflow: hidden; width: 3.9rem; height: 3.9rem; border-radius: 999px;
      background: rgb(var(--rgb-photo)); color: rgb(var(--rgb-brand-solid)); transition: transform 0.2s ease;
    }
    .sc__item:hover .sc__disc { transform: scale(1.05); }
    .sc__disc img { width: 76%; height: 76%; object-fit: contain; mix-blend-mode: multiply; }
    .sc__disc .material-icons { font-size: 1.75rem; }
    @media (min-width: 1024px) {
      .sc { grid-template-columns: repeat(auto-fit, minmax(6rem, 1fr)); padding: 1.1rem 1rem; }
      .sc__item { font-size: 0.875rem; }
      .sc__disc { width: 5rem; height: 5rem; }
      .sc__disc .material-icons { font-size: 2.1rem; }
    }
    @media (prefers-reduced-motion: reduce) { .sc__disc { transition: none; } }
  `,
})
export class HomeShortcutsComponent {
  private readonly locale = inject(LocaleService);
  private readonly document = inject(DOCUMENT);
  readonly items = input<HomeShortcut[]>([]);

  /** The router ignores a second click on the same address, so go to the section here too. */
  jump(item: HomeShortcut): void {
    if (item.fragment) this.document.getElementById(item.fragment)?.scrollIntoView();
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
