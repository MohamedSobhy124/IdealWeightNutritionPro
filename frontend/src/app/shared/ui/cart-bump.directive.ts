import { Directive, ElementRef, effect, inject, input, untracked } from '@angular/core';
import { CartService } from '../../core/services/cart.service';

/**
 * Plays a short bounce on a cart icon each time something is added to the cart.
 * `[appCartBump]="false"` turns it off (e.g. the non-cart tabs of the bottom nav).
 */
@Directive({
  selector: '[appCartBump]',
  standalone: true,
  host: { '(animationend)': 'onAnimationEnd($event)' },
})
export class CartBumpDirective {
  readonly appCartBump = input<boolean | ''>(true);

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly cart = inject(CartService);
  /** Ignore adds that happened before this icon was created. */
  private lastSeen = untracked(() => this.cart.added());

  constructor() {
    effect(() => {
      const tick = this.cart.added();
      if (tick === this.lastSeen) return;
      this.lastSeen = tick;
      if (this.appCartBump() === false) return;
      // Restart the animation even if a previous bounce is still running.
      this.host.classList.remove('cart-bump');
      void this.host.offsetWidth;
      this.host.classList.add('cart-bump');
      // animationend may never fire (background tab, reduced motion), so clear it on a timer too.
      if (this.clearTimer) clearTimeout(this.clearTimer);
      this.clearTimer = setTimeout(() => this.host.classList.remove('cart-bump'), 800);
    });
  }

  private clearTimer: ReturnType<typeof setTimeout> | null = null;

  onAnimationEnd(event: AnimationEvent): void {
    if (event.animationName === 'cart-bump') this.host.classList.remove('cart-bump');
  }
}
