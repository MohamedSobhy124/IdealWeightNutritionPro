import { isPlatformBrowser } from '@angular/common';
import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  PLATFORM_ID,
  inject,
  input,
  signal,
  viewChild,
} from '@angular/core';

/**
 * Horizontal product slider for the side-by-side cards: three cards on top of
 * each other per swipe on phones, two rows of four on desktop. Cards are projected
 * (each direct child is a slide), so callers keep their own card template. Native scroll-snap does
 * the swiping; desktop gets prev/next arrows that mirror in RTL and disable at
 * either end.
 */
@Component({
  selector: 'ui-product-rail',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="rail" [class.rail--start]="atStart()" [class.rail--end]="atEnd()">
      <div
        #track
        class="rail__track"
        role="list"
        [attr.aria-label]="label()"
        tabindex="0"
        (scroll)="sync()"
        (keydown)="onKey($event)"
      >
        <ng-content />
      </div>
      <button
        type="button"
        class="rail__arrow rail__arrow--prev"
        [disabled]="atStart()"
        (click)="page(-1)"
        [attr.aria-label]="prevLabel()"
      >
        <span class="material-icons rtl:-scale-x-100" aria-hidden="true">chevron_left</span>
      </button>
      <button
        type="button"
        class="rail__arrow rail__arrow--next"
        [disabled]="atEnd()"
        (click)="page(1)"
        [attr.aria-label]="nextLabel()"
      >
        <span class="material-icons rtl:-scale-x-100" aria-hidden="true">chevron_right</span>
      </button>
    </div>
  `,
  styles: `
    :host { display: block; min-width: 0; }
    .rail { position: relative; }
    .rail__track {
      display: grid;
      grid-auto-flow: column;
      grid-template-rows: repeat(var(--rail-rows, 3), auto);
      grid-auto-columns: min(18.5rem, 88%);
      gap: 0.5rem;
      overflow-x: auto;
      overscroll-behavior-x: contain;
      scroll-snap-type: x mandatory;
      scroll-behavior: smooth;
      scrollbar-width: none;
      padding: 0.125rem 0.125rem 0.25rem;
      outline: none;
    }
    .rail__track::-webkit-scrollbar { display: none; }
    .rail__track:focus-visible { outline: 2px solid rgb(var(--rgb-brand-500)); outline-offset: 4px; border-radius: 1rem; }
    .rail__track > ::ng-deep * {
      width: auto;
      min-width: 0;
      max-width: none;
      scroll-snap-align: start;
      height: 100%;
    }
    @media (min-width: 640px) {
      .rail__track { grid-template-rows: repeat(var(--rail-rows, 2), auto); grid-auto-columns: calc((100% - 0.625rem) / 2); gap: 0.625rem; }
    }
    @media (min-width: 1024px) {
      .rail__track { grid-auto-columns: calc((100% - 0.625rem * 2) / 3); }
    }
    @media (min-width: 1280px) {
      .rail__track { grid-auto-columns: calc((100% - 0.625rem * (var(--rail-columns, 4) - 1)) / var(--rail-columns, 4)); }
    }
    @media (min-width: 1760px) {
      .rail__track { grid-auto-columns: calc((100% - 0.625rem * (var(--rail-columns, 5) - 1)) / var(--rail-columns, 5)); }
    }
    @media (prefers-reduced-motion: reduce) {
      .rail__track { scroll-behavior: auto; }
    }
    .rail__arrow {
      position: absolute;
      top: calc(50% - 1.375rem);
      z-index: 2;
      display: none;
      height: 2.75rem;
      width: 2.75rem;
      align-items: center;
      justify-content: center;
      border-radius: 999px;
      border: 1px solid rgb(var(--rgb-ink-200));
      background: rgb(var(--rgb-surface-raised));
      color: rgb(var(--rgb-ink-800));
      box-shadow: var(--shadow-elevated);
      cursor: pointer;
      transition: opacity 0.2s ease, transform 0.2s var(--ease-out), background-color 0.15s ease;
    }
    .rail__arrow:hover:not(:disabled) { background: rgb(var(--rgb-night)); color: rgb(var(--rgb-lime)); transform: scale(1.06); }
    .rail__arrow:disabled { opacity: 0; pointer-events: none; }
    .rail__arrow--prev { inset-inline-start: -0.75rem; }
    .rail__arrow--next { inset-inline-end: -0.75rem; }
    @media (min-width: 1024px) and (hover: hover) {
      .rail__arrow { display: inline-flex; }
    }
  `,
})
export class UiProductRailComponent implements AfterViewInit {
  readonly label = input<string | null>(null);
  readonly prevLabel = input('Previous');
  readonly nextLabel = input('Next');

  private readonly track = viewChild.required<ElementRef<HTMLElement>>('track');
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly destroyRef = inject(DestroyRef);

  protected readonly atStart = signal(true);
  protected readonly atEnd = signal(false);

  ngAfterViewInit(): void {
    if (!this.isBrowser) return;
    const el = this.track().nativeElement;
    // Children arrive with the projected @for; re-check when the size changes.
    const ro = new ResizeObserver(() => this.sync());
    ro.observe(el);
    this.destroyRef.onDestroy(() => ro.disconnect());
    queueMicrotask(() => this.sync());
  }

  /** RTL browsers report scrollLeft as 0..-max; normalise to 0..max. */
  protected sync(): void {
    const el = this.track().nativeElement;
    const max = el.scrollWidth - el.clientWidth;
    const pos = Math.abs(el.scrollLeft);
    this.atStart.set(pos <= 2);
    this.atEnd.set(max <= 2 || pos >= max - 2);
  }

  /** Scroll by one viewport of cards; `dir` is visual-reading order (+1 = forward). */
  protected page(dir: 1 | -1): void {
    const el = this.track().nativeElement;
    const rtl = getComputedStyle(el).direction === 'rtl';
    const step = el.clientWidth * 0.9 * dir * (rtl ? -1 : 1);
    el.scrollBy({ left: step });
    // Scroll events can be deferred (smooth scroll, background tabs); re-sync once it settles.
    setTimeout(() => this.sync(), 450);
  }

  protected onKey(event: KeyboardEvent): void {
    if (event.key !== 'ArrowRight' && event.key !== 'ArrowLeft') return;
    if (event.target !== this.track().nativeElement) return;
    event.preventDefault();
    const rtl = getComputedStyle(this.track().nativeElement).direction === 'rtl';
    const forward = (event.key === 'ArrowRight') !== rtl;
    this.page(forward ? 1 : -1);
  }
}
