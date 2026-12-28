import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UI, UiKey } from '../../../core/i18n/ui-text';
import { LocaleService } from '../../../core/services/locale.service';

export interface HomePromoTile {
  id: string;
  title: string;
  lead: string;
  tone: 'deal' | 'soft' | 'dark';
  /** Product picture; without one the icon shows. */
  image?: string | null;
  icon: string;
  link?: unknown[];
  params?: Record<string, string>;
  /** Address outside the shop (WhatsApp). */
  href?: string;
}

/** Four small promotions beside the banner (under it on phones). */
@Component({
  selector: 'app-home-promos',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nav class="hp" [attr.aria-label]="t('homePromosLabel')">
      @for (tile of tiles(); track tile.id) {
        @if (tile.href) {
          <a class="hp__tile" [attr.data-tone]="tile.tone" [href]="tile.href" target="_blank" rel="noopener noreferrer">
            <span class="hp__text"><strong>{{ tile.title }}</strong><span>{{ tile.lead }}</span></span>
            <span class="material-icons hp__icon" aria-hidden="true">{{ tile.icon }}</span>
          </a>
        } @else {
          <a class="hp__tile" [attr.data-tone]="tile.tone" [routerLink]="tile.link" [queryParams]="tile.params ?? null">
            <span class="hp__text"><strong>{{ tile.title }}</strong><span>{{ tile.lead }}</span></span>
            @if (tile.image) {
              <img class="hp__img" [src]="tile.image" alt="" width="120" height="120" />
            } @else {
              <span class="material-icons hp__icon" aria-hidden="true">{{ tile.icon }}</span>
            }
          </a>
        }
      }
    </nav>
  `,
  styles: `
    :host { display: block; min-width: 0; }
    .hp { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 0.5rem; height: 100%; }
    .hp__tile {
      position: relative; display: block; min-height: 6.75rem; overflow: hidden; padding: 0.7rem 0.8rem; border-radius: 0.75rem;
      text-decoration: none; transition: filter 0.15s ease;
    }
    .hp__tile:hover { filter: brightness(0.96); }
    .hp__tile:focus-visible { outline: 2px solid rgb(var(--rgb-brand-500)); outline-offset: 2px; }
    .hp__tile[data-tone='deal'] { background: rgb(var(--rgb-deal)); color: rgb(var(--rgb-deal-fg)); }
    /* Always light, also in dark mode: the product photo on it is white. */
    .hp__tile[data-tone='soft'] { background: rgb(var(--rgb-photo)); color: rgb(var(--rgb-deal-fg)); }
    .hp__tile[data-tone='dark'] { background: rgb(var(--rgb-night-2)); color: #fff; }
    .hp__text { position: relative; z-index: 1; display: block; max-width: 72%; font-size: 0.8125rem; line-height: 1.4; }
    .hp__text strong { display: block; font-size: 0.95rem; font-weight: 800; line-height: 1.3; }
    .hp__img { position: absolute; bottom: 0.4rem; inset-inline-end: 0.4rem; width: 4rem; height: 4rem; object-fit: contain; mix-blend-mode: multiply; }
    .hp__icon {
      position: absolute; bottom: 0.6rem; inset-inline-end: 0.7rem; display: grid; place-items: center; width: 2.75rem; height: 2.75rem;
      border-radius: 0.9rem; background: rgb(var(--rgb-brand-solid)); color: rgb(var(--rgb-deal)); font-size: 1.6rem;
    }
    @media (min-width: 1024px) {
      .hp__tile { padding: 0.9rem 1rem; }
      .hp__text { max-width: 100%; }
      .hp__text strong { font-size: 1.05rem; }
      .hp__img { width: 5.75rem; height: 5.75rem; }
      .hp__icon { width: 3.75rem; height: 3.75rem; border-radius: 1.15rem; font-size: 2.2rem; }
    }
  `,
})
export class HomePromosComponent {
  private readonly locale = inject(LocaleService);
  readonly tiles = input<HomePromoTile[]>([]);

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
