import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, effect, inject, untracked } from '@angular/core';
import { CartService } from './cart.service';

/** Selectors for a "product" around the tapped button whose picture should fly. */
const CARD_SELECTOR = '[data-fly-card], .product-card, article';
/** A tap older than this is not the cause of the add (e.g. a later programmatic add). */
const TAP_WINDOW_MS = 4000;

/**
 * App-wide "fly to cart": when an item is added, a copy of the product picture
 * near the button that was tapped glides into the visible cart icon
 * (`[data-cart-target]`: header bag on desktop, bottom-nav cart on phones).
 * Works for every add button without per-page wiring. Browser only, and off
 * under reduced motion.
 */
@Injectable({ providedIn: 'root' })
export class FlyToCartService {
  private readonly cart = inject(CartService);
  private readonly doc = inject(DOCUMENT);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));

  private lastImage: HTMLImageElement | null = null;
  private lastTapAt = 0;
  private lastSeen = untracked(() => this.cart.added());
  private started = false;

  start(): void {
    if (!this.browser || this.started) return;
    this.started = true;
    this.doc.addEventListener('pointerdown', (e) => this.rememberTap(e), { capture: true, passive: true });
  }

  constructor() {
    effect(() => {
      const tick = this.cart.added();
      if (tick === this.lastSeen) return;
      this.lastSeen = tick;
      untracked(() => this.fly());
    });
  }

  private rememberTap(event: Event): void {
    const target = event.target as Element | null;
    const button = target?.closest?.('button, a');
    if (!button) return;
    const card = button.closest(CARD_SELECTOR);
    // Product page: buttons sit beside (or in a sticky bar below) the gallery.
    const img =
      ((card?.querySelector('img') ?? this.doc.querySelector('[data-fly-default] img')) as HTMLImageElement | null) ?? null;
    this.lastImage = img && img.complete && img.naturalWidth > 0 ? img : null;
    this.lastTapAt = Date.now();
  }

  private fly(): void {
    if (!this.browser) return;
    const img = this.lastImage;
    this.lastImage = null;
    if (!img || Date.now() - this.lastTapAt > TAP_WINDOW_MS || !img.isConnected) return;
    const win = this.doc.defaultView;
    if (!win || win.matchMedia?.('(prefers-reduced-motion: reduce)').matches) return;

    const cartIcon = Array.from(this.doc.querySelectorAll<HTMLElement>('[data-cart-target]')).find(
      (el) => el.offsetParent !== null && el.getBoundingClientRect().width > 0,
    );
    if (!cartIcon) return;

    const from = img.getBoundingClientRect();
    const to = cartIcon.getBoundingClientRect();
    if (from.width === 0 || from.bottom < 0 || from.top > win.innerHeight) return;

    const size = Math.min(from.width, from.height, 140);
    const startX = from.left + from.width / 2 - size / 2;
    const startY = from.top + from.height / 2 - size / 2;
    const endX = to.left + to.width / 2 - size / 2;
    const endY = to.top + to.height / 2 - size / 2;

    const ghost = this.doc.createElement('img');
    ghost.src = img.currentSrc || img.src;
    ghost.alt = '';
    ghost.setAttribute('aria-hidden', 'true');
    Object.assign(ghost.style, {
      position: 'fixed',
      left: `${startX}px`,
      top: `${startY}px`,
      width: `${size}px`,
      height: `${size}px`,
      objectFit: 'contain',
      background: '#fff',
      borderRadius: '1rem',
      boxShadow: '0 18px 36px -14px rgba(0,0,0,.45)',
      zIndex: '9999',
      pointerEvents: 'none',
      willChange: 'transform, opacity',
    } satisfies Partial<CSSStyleDeclaration>);
    this.doc.body.appendChild(ghost);

    const dx = endX - startX;
    const dy = endY - startY;
    // Arc: rise a little first, then drop into the cart while shrinking.
    const lift = Math.min(120, Math.abs(dy) * 0.35 + 40);
    const animation = ghost.animate(
      [
        { transform: 'translate(0, 0) scale(1) rotate(0deg)', opacity: 1 },
        { transform: `translate(${dx * 0.45}px, ${dy * 0.45 - lift}px) scale(0.6) rotate(-8deg)`, opacity: 1, offset: 0.45 },
        { transform: `translate(${dx}px, ${dy}px) scale(0.12) rotate(10deg)`, opacity: 0.35 },
      ],
      { duration: 750, easing: 'cubic-bezier(0.45, 0, 0.25, 1)', fill: 'forwards' },
    );
    const cleanup = () => ghost.remove();
    animation.onfinish = cleanup;
    animation.oncancel = cleanup;
    win.setTimeout(cleanup, 1200);
  }
}
