import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LocaleService } from '../core/services/locale.service';
import { StorefrontThemeService } from '../core/services/storefront-theme.service';

/** Slim seasonal greeting above the header, shown while an admin has a season switched on. */
@Component({
  selector: 'app-season-ribbon',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.dismissed]': 'dismissed()' },
  template: `
    @if (theme.active(); as s) {
      @if (!dismissed()) {
        <div class="sr" [attr.data-season]="s.id" role="note">
          <span class="sr__sparkles" aria-hidden="true"></span>
          <a class="sr__link" routerLink="/offers">
            <span class="material-icons sr__icon" aria-hidden="true">{{ s.icon }}</span>
            <span class="sr__text">{{ locale.pick(s.greeting.en, s.greeting.ar) }}</span>
          </a>
          <button type="button" class="sr__close" (click)="dismissed.set(true)" [attr.aria-label]="locale.pick('Close', 'إغلاق')">
            <span class="material-icons" aria-hidden="true">close</span>
          </button>
        </div>
      }
    }
  `,
  styles: `
    :host { display: block; }
    :host-context([data-season]):not(.dismissed) { min-height: 2.1rem; }
    .sr {
      --sr-bg: linear-gradient(90deg, #1e1b4b, #4c1d95 50%, #1e1b4b);
      --sr-fg: #fef3c7;
      position: relative; display: flex; align-items: center; justify-content: center; gap: 0.5rem;
      min-height: 2.1rem; padding: 0.3rem 2.5rem; overflow: hidden; background: var(--sr-bg); color: var(--sr-fg);
      font-size: 0.78rem; font-weight: 700; text-align: center;
    }
    .sr[data-season='eid'] { --sr-bg: linear-gradient(90deg, #065f46, #0f766e 50%, #065f46); --sr-fg: #fef9c3; }
    .sr[data-season='national-day'] { --sr-bg: linear-gradient(90deg, #00732f 0 25%, #ffffff 25% 50%, #111 50% 75%, #c8102e 75%); --sr-fg: #fff; }
    .sr[data-season='national-day'] .sr__link { padding: 0.15rem 0.75rem; border-radius: 999px; background: rgb(0 0 0 / 0.55); }
    .sr[data-season='summer'] { --sr-bg: linear-gradient(90deg, #f97316, #facc15 50%, #f97316); --sr-fg: #431407; }
    .sr[data-season='new-year'] { --sr-bg: linear-gradient(90deg, #0f172a, #1e3a8a 50%, #0f172a); --sr-fg: #fde68a; }
    .sr[data-season='white-friday'] { --sr-bg: linear-gradient(90deg, #111827, #374151 50%, #111827); --sr-fg: #fff; }
    .sr__link { position: relative; z-index: 1; display: inline-flex; align-items: center; gap: 0.4rem; color: inherit; text-decoration: none; }
    .sr__link:hover .sr__text { text-decoration: underline; }
    .sr__icon { font-size: 18px; }
    .sr__sparkles {
      position: absolute; inset: 0; pointer-events: none; opacity: 0.55;
      background-image: radial-gradient(circle, rgb(255 255 255 / 0.9) 1px, transparent 1.5px), radial-gradient(circle, rgb(255 255 255 / 0.6) 1px, transparent 1.5px);
      background-size: 46px 46px, 73px 73px; background-position: 0 0, 20px 12px;
      animation: sr-twinkle 6s linear infinite;
    }
    .sr[data-season='summer'] .sr__sparkles, .sr[data-season='national-day'] .sr__sparkles { display: none; }
    .sr__close {
      position: absolute; inset-inline-end: 0.35rem; top: 50%; z-index: 1; transform: translateY(-50%);
      display: grid; place-items: center; width: 1.75rem; height: 1.75rem; border: 0; border-radius: 999px;
      background: rgb(0 0 0 / 0.2); color: inherit; cursor: pointer;
    }
    .sr[data-season='national-day'] .sr__close { background: rgb(0 0 0 / 0.55); }
    .sr__close .material-icons { font-size: 16px; }
    @keyframes sr-twinkle { to { background-position: 46px 0, -53px 12px; } }
    @media (prefers-reduced-motion: reduce) { .sr__sparkles { animation: none; } }
  `,
})
export class SeasonRibbonComponent {
  readonly theme = inject(StorefrontThemeService);
  readonly locale = inject(LocaleService);
  readonly dismissed = signal(false);
}
