import { isPlatformBrowser } from '@angular/common';
import { Directive, ElementRef, OnDestroy, OnInit, PLATFORM_ID, inject, input } from '@angular/core';

/**
 * Subtle fade-up as an element scrolls into view.
 *
 * SSR-safe: nothing is hidden in server HTML. In the browser, elements already
 * in the viewport are left alone (no flash on first paint); only those below
 * the fold are opted in. Reduced-motion users see no animation (CSS-gated in
 * `_base.scss`).
 */
@Directive({
  selector: '[uiReveal]',
  standalone: true,
})
export class UiRevealDirective implements OnInit, OnDestroy {
  /** Optional stagger delay in ms. */
  readonly uiReveal = input<number | ''>('');

  private readonly el = inject(ElementRef<HTMLElement>);
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  private observer?: IntersectionObserver;

  ngOnInit(): void {
    if (!this.isBrowser || typeof IntersectionObserver === 'undefined') return;
    if (window.matchMedia?.('(prefers-reduced-motion: reduce)').matches) return;

    const node = this.el.nativeElement as HTMLElement;
    const rect = node.getBoundingClientRect();
    if (rect.top < window.innerHeight * 0.95) return;

    const delay = this.uiReveal();
    if (typeof delay === 'number' && delay > 0) node.style.setProperty('--reveal-delay', `${delay}ms`);
    node.classList.add('ui-reveal-pending');

    this.observer = new IntersectionObserver(
      (entries) => {
        for (const entry of entries) {
          if (!entry.isIntersecting) continue;
          node.classList.add('ui-reveal-in');
          node.classList.remove('ui-reveal-pending');
          this.observer?.disconnect();
        }
      },
      { rootMargin: '0px 0px -8% 0px', threshold: 0.05 },
    );
    this.observer.observe(node);
  }

  ngOnDestroy(): void {
    this.observer?.disconnect();
  }
}
