import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  HostListener,
  PLATFORM_ID,
  computed,
  inject,
  signal,
} from '@angular/core';
import { Router } from '@angular/router';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { LocaleService } from '../../core/services/locale.service';
import { StorefrontNavService } from '../../core/services/storefront-nav.service';
import { resolveShopGoals } from '../../core/utils/shop-goals';

const DISMISS_KEY = 'iwn.finderLauncher.dismissed';

/**
 * Floating "find your supplement" assistant. It glides in once the customer starts
 * browsing, shows its label briefly and then settles into a glowing orb. Tapping it
 * opens the first quiz question right there; picking a goal continues on /finder.
 */
@Component({
  selector: 'app-finder-launcher',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (visible()) {
      <div class="fl" [class.is-open]="open()">
        @if (open()) {
          <div class="fl__pop" role="dialog" aria-modal="false" [attr.aria-label]="t('finderTitle')">
            <div class="fl__pop-head">
              <span class="fl__spark" aria-hidden="true"><span class="material-icons">auto_awesome</span></span>
              <div class="fl__pop-copy">
                <p class="fl__pop-title">{{ t('finderTitle') }}</p>
                <p class="fl__pop-step">{{ t('finderStep').replace('{n}', '1').replace('{total}', '3') }}</p>
              </div>
              <button type="button" class="fl__x" (click)="dismiss()" [attr.aria-label]="t('finderHide')">
                <span class="material-icons" aria-hidden="true">close</span>
              </button>
            </div>
            <p class="fl__q">{{ t('finderQGoal') }}</p>
            <div class="fl__goals">
              @for (g of goals(); track g.key; let i = $index) {
                <button type="button" class="fl__goal" [attr.data-tone]="i % 4" [style.animation-delay.ms]="60 * i" (click)="go(g.key)">
                  <span class="material-icons fl__goal-icon" aria-hidden="true">{{ g.icon }}</span>
                  <span class="fl__goal-title">{{ t(g.titleKey) }}</span>
                </button>
              } @empty {
                @for (s of [0, 1, 2, 3]; track s) { <span class="fl__goal fl__goal--ph"></span> }
              }
            </div>
            <button type="button" class="fl__all" (click)="go(null)">
              {{ t('finderOpenFull') }}<span class="material-icons rtl:-scale-x-100" aria-hidden="true">arrow_forward</span>
            </button>
          </div>
        }

        <button
          type="button"
          class="fl__orb"
          [class.is-compact]="compact() && !open()"
          [attr.aria-expanded]="open()"
          [attr.aria-label]="t('finderCtaTitle')"
          (click)="toggle()"
          (mouseenter)="compact.set(false)"
        >
          <span class="fl__ring" aria-hidden="true"></span>
          <span class="fl__orb-icon material-icons" aria-hidden="true">{{ open() ? 'close' : 'auto_awesome' }}</span>
          <span class="fl__orb-label">{{ t('finderLauncherLabel') }}</span>
        </button>
      </div>
    }
  `,
  styles: `
    :host { position: fixed; z-index: 41; inset-inline-start: max(1rem, env(safe-area-inset-left)); bottom: calc(5.25rem + env(safe-area-inset-bottom)); }
    @media (min-width: 1024px) { :host { bottom: max(1.25rem, env(safe-area-inset-bottom)); } }

    .fl { position: relative; display: flex; flex-direction: column; align-items: flex-start; animation: fl-in 0.5s cubic-bezier(0.2, 0.9, 0.3, 1.25) both; }
    @keyframes fl-in { from { opacity: 0; transform: translateY(1.5rem) scale(0.8); } }

    /* Launcher: a pill with a spinning conic glow that settles into an orb */
    .fl__orb {
      position: relative; display: inline-flex; align-items: center; gap: 0.5rem; height: 3.25rem; max-width: 16rem;
      padding-inline: 0.45rem 1.1rem; border: 0; border-radius: 999px; overflow: visible; isolation: isolate;
      background: linear-gradient(120deg, rgb(var(--rgb-violet-solid)), rgb(var(--rgb-sky-solid)));
      color: #fff; font: inherit; font-size: 0.85rem; font-weight: 800; cursor: pointer; white-space: nowrap;
      box-shadow: 0 18px 34px -16px rgb(var(--rgb-violet) / 0.95);
      transition: max-width 0.45s ease, padding 0.45s ease, transform 0.2s ease;
    }
    .fl__orb:hover { transform: translateY(-2px); }
    .fl__orb:active { transform: scale(0.96); }
    .fl__ring {
      position: absolute; inset: -3px; z-index: -1; border-radius: inherit; overflow: hidden;
      filter: blur(6px); opacity: 0.75;
    }
    /* Covers the ring's middle, so only a rim of glow shows and the label stays readable. */
    .fl__orb::after { content: ''; position: absolute; inset: 0; z-index: -1; border-radius: inherit; background: inherit; }
    /* The colours turn inside the ring; turning the ring itself swept a long bar across the page. */
    .fl__ring::before {
      content: ''; position: absolute; top: 50%; inset-inline-start: 50%; width: 130%; aspect-ratio: 1;
      margin-top: -65%; margin-inline-start: -65%;
      background: conic-gradient(from 0deg, rgb(var(--rgb-violet)), rgb(var(--rgb-sky)), #f0abfc, rgb(var(--rgb-lime)), rgb(var(--rgb-violet)));
      animation: fl-spin 4s linear infinite;
    }
    @keyframes fl-spin { to { transform: rotate(360deg); } }
    .fl__orb-icon {
      display: grid; place-items: center; flex: none; width: 2.35rem; height: 2.35rem; border-radius: 999px;
      background: rgb(255 255 255 / 0.2); box-shadow: inset 0 0 0 1px rgb(255 255 255 / 0.35); font-size: 20px;
      animation: fl-twinkle 2.4s ease-in-out infinite;
    }
    @keyframes fl-twinkle { 50% { transform: rotate(14deg) scale(1.08); } }
    .fl__orb-label { overflow: hidden; transition: opacity 0.3s ease; }
    .fl__orb.is-compact { max-width: 3.25rem; padding-inline: 0.45rem; }
    .fl__orb.is-compact .fl__orb-label { opacity: 0; }
    .fl.is-open .fl__orb-label { display: none; }
    .fl.is-open .fl__orb { padding-inline: 0.45rem; }

    /* Popover with the first question */
    .fl__pop {
      position: absolute; bottom: calc(100% + 0.75rem); inset-inline-start: 0; width: min(20.5rem, calc(100vw - 2rem));
      padding: 0.95rem; border-radius: 1.4rem; background: rgb(var(--rgb-surface-raised));
      border: 1px solid rgb(var(--rgb-violet) / 0.2);
      box-shadow: 0 30px 60px -28px rgb(var(--rgb-forest-deep) / 0.65), 0 0 0 4px rgb(var(--rgb-violet) / 0.06);
      transform-origin: bottom left; animation: fl-pop 0.35s cubic-bezier(0.2, 0.9, 0.3, 1.2) both;
    }
    :host-context([dir='rtl']) .fl__pop { transform-origin: bottom right; }
    @keyframes fl-pop { from { opacity: 0; transform: translateY(0.75rem) scale(0.9); } }
    .fl__pop::before {
      content: ''; position: absolute; inset: 0 0 auto; height: 5rem; border-radius: 1.4rem 1.4rem 0 0; pointer-events: none;
      background: linear-gradient(135deg, rgb(var(--rgb-violet) / 0.12), rgb(var(--rgb-sky) / 0.1) 60%, transparent);
    }
    .fl__pop-head { position: relative; display: flex; align-items: center; gap: 0.6rem; }
    .fl__spark {
      display: grid; place-items: center; flex: none; width: 2.4rem; height: 2.4rem; border-radius: 0.85rem; color: #fff;
      background: linear-gradient(135deg, rgb(var(--rgb-violet-solid)), rgb(var(--rgb-sky-solid)));
    }
    .fl__spark .material-icons { font-size: 20px; }
    .fl__pop-copy { flex: 1; min-width: 0; }
    .fl__pop-title { margin: 0; font-size: 0.92rem; font-weight: 800; color: rgb(var(--rgb-ink-900)); }
    .fl__pop-step { margin: 0; font-size: 0.7rem; font-weight: 700; color: rgb(var(--rgb-violet-fg)); }
    .fl__x {
      display: grid; place-items: center; width: 1.9rem; height: 1.9rem; border: 0; border-radius: 999px;
      background: rgb(var(--rgb-ink-100)); color: rgb(var(--rgb-ink-600)); cursor: pointer;
    }
    .fl__x .material-icons { font-size: 17px; }
    .fl__q { position: relative; margin: 0.8rem 0 0.55rem; font-size: 1rem; font-weight: 800; color: rgb(var(--rgb-ink-900)); }
    .fl__goals { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 0.45rem; }
    .fl__goal {
      --tone: var(--rgb-sky-soft); --tone-ink: var(--rgb-sky-fg);
      display: flex; flex-direction: column; align-items: flex-start; gap: 0.35rem; min-height: 4.6rem; padding: 0.6rem 0.7rem;
      border: 1.5px solid rgb(var(--tone-ink) / 0.14); border-radius: 0.95rem; background: rgb(var(--tone)); color: rgb(var(--rgb-ink-900));
      font: inherit; text-align: start; cursor: pointer; animation: fl-pop 0.35s ease both;
      transition: transform 0.15s ease, border-color 0.15s ease, box-shadow 0.2s ease;
    }
    .fl__goal[data-tone='1'] { --tone: var(--rgb-berry-soft); --tone-ink: var(--rgb-berry-fg); }
    .fl__goal[data-tone='2'] { --tone: var(--rgb-sun-soft); --tone-ink: var(--rgb-sun-fg); }
    .fl__goal[data-tone='3'] { --tone: var(--rgb-violet-soft); --tone-ink: var(--rgb-violet-fg); }
    .fl__goal:hover { transform: translateY(-2px); border-color: rgb(var(--tone-ink) / 0.6); box-shadow: 0 12px 20px -16px rgb(var(--tone-ink)); }
    .fl__goal--ph { background: rgb(var(--rgb-ink-100)); border-color: transparent; cursor: default; }
    .fl__goal-icon {
      display: grid; place-items: center; width: 1.9rem; height: 1.9rem; border-radius: 0.6rem;
      background: rgb(var(--rgb-surface-raised)); color: rgb(var(--tone-ink)); font-size: 18px;
    }
    .fl__goal-title { font-size: 0.78rem; font-weight: 800; line-height: 1.3; }
    .fl__all {
      display: inline-flex; align-items: center; gap: 0.2rem; margin-top: 0.7rem; padding: 0; border: 0; background: none;
      color: rgb(var(--rgb-violet-fg)); font: inherit; font-size: 0.78rem; font-weight: 800; cursor: pointer;
    }
    .fl__all .material-icons { font-size: 16px; }
    .fl__all:hover { text-decoration: underline; }

    @media (prefers-reduced-motion: reduce) {
      .fl, .fl__pop, .fl__goal { animation: none; }
      .fl__ring::before, .fl__orb-icon { animation: none; }
      .fl__orb, .fl__goal { transition: none; }
    }
    @media print { :host { display: none; } }
  `,
})
export class FinderLauncherComponent {
  private readonly locale = inject(LocaleService);
  private readonly nav = inject(StorefrontNavService);
  private readonly router = inject(Router);
  private readonly host = inject(ElementRef<HTMLElement>);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));

  readonly goals = computed(() => resolveShopGoals(this.nav.categories()));
  /** Shown once the customer scrolls a little, unless hidden for this visit. */
  readonly visible = signal(false);
  readonly open = signal(false);
  /** Label shows for a few seconds, then the pill settles into an orb. */
  readonly compact = signal(false);

  private dismissed = false;

  constructor() {
    if (!this.browser) return;
    this.nav.ensureLoaded();
    try {
      this.dismissed = sessionStorage.getItem(DISMISS_KEY) === '1';
    } catch {
      this.dismissed = false;
    }
    const timer = setTimeout(() => this.compact.set(true), 9000);
    inject(DestroyRef).onDestroy(() => clearTimeout(timer));
    this.onScroll();
  }

  @HostListener('window:scroll')
  onScroll(): void {
    if (!this.browser || this.dismissed || this.visible()) return;
    if (window.scrollY > 420) this.visible.set(true);
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    this.open.set(false);
  }

  @HostListener('document:pointerdown', ['$event'])
  onOutside(event: Event): void {
    if (this.open() && !this.host.nativeElement.contains(event.target as Node)) this.open.set(false);
  }

  toggle(): void {
    this.open.update((v) => !v);
    this.compact.set(false);
  }

  go(goal: string | null): void {
    this.open.set(false);
    void this.router.navigate(['/finder'], { queryParams: goal ? { goal } : {} });
  }

  dismiss(): void {
    this.open.set(false);
    this.visible.set(false);
    this.dismissed = true;
    try {
      sessionStorage.setItem(DISMISS_KEY, '1');
    } catch {
      /* private mode: hide for this page only */
    }
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }
}
