import { Injectable, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, ReplaySubject, defer } from 'rxjs';
import { finalize, switchMap, tap } from 'rxjs/operators';
import { environment } from '../../../environments/environment';
import { UI } from '../i18n/ui-text';
import { AddCartItemRequest, CartResponse } from '../models/cart.models';
import { UiToastService } from '../../shared/ui/ui-toast.service';
import { LocaleService } from './locale.service';

export interface AddToCartOptions {
  /** No toast or cart-icon bounce (e.g. restoring a removed line, or Buy now going straight to checkout). */
  silent?: boolean;
  /** Toast text instead of the default "Added to cart." (e.g. flash-sale or combo wording). */
  successMessage?: string;
}

@Injectable({ providedIn: 'root' })
export class CartService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.apiBaseUrl;
  private readonly httpOptions = { withCredentials: true };
  private readonly toast = inject(UiToastService);
  private readonly locale = inject(LocaleService);

  private readonly cartSignal = signal<CartResponse | null>(null);
  readonly cart = this.cartSignal.asReadonly();
  readonly itemCount = () => this.cartSignal()?.itemCount ?? 0;

  /** Bumps on every announced add; the cart icons watch it to play their bounce. */
  private readonly addedTick = signal(0);
  readonly added = this.addedTick.asReadonly();

  /** Tells when the add before is done; null when none is under way. */
  private lastAdd: Observable<void> | null = null;

  /** Mini-cart drawer visibility (mounted once in the app shell). */
  readonly drawerOpen = signal(false);

  openDrawer(): void {
    this.drawerOpen.set(true);
  }

  closeDrawer(): void {
    this.drawerOpen.set(false);
  }

  /** Forget the cart on screen: it belongs to the shopper who just signed out. */
  clearLocal(): void {
    this.cartSignal.set(null);
    this.closeDrawer();
  }

  load() {
    return this.http
      .get<CartResponse>(`${this.baseUrl}/cart`, this.httpOptions)
      .pipe(tap((cart) => this.cartSignal.set(cart)));
  }

  addItem(request: AddCartItemRequest, options: AddToCartOptions = {}) {
    const add = this.http.post<CartResponse>(`${this.baseUrl}/cart/items`, request, this.httpOptions);
    return this.oneAddAtATime(add).pipe(
      tap((cart) => {
        this.cartSignal.set(cart);
        if (!options.silent) this.announceAdded(options.successMessage);
      }),
    );
  }

  /** A guest gets a cart with the first add: a second one sent before the answer would start another cart. */
  private oneAddAtATime(add: Observable<CartResponse>): Observable<CartResponse> {
    return defer(() => {
      const before = this.lastAdd;
      const done = new ReplaySubject<void>(1);
      this.lastAdd = done;
      return (before ? before.pipe(switchMap(() => add)) : add).pipe(
        finalize(() => {
          if (this.lastAdd === done) this.lastAdd = null;
          done.next();
          done.complete();
        }),
      );
    });
  }

  /**
   * One success cue for every "add to cart" in the app: the icon bounce, plus
   * the mini-cart drawer on wide screens or a toast (whose action opens the
   * drawer) on phones, where a sliding panel after every tap is intrusive.
   */
  private announceAdded(message?: string): void {
    this.addedTick.update((n) => n + 1);
    const wide = typeof window !== 'undefined' && window.matchMedia?.('(min-width: 1024px)').matches;
    if (wide) {
      this.openDrawer();
      return;
    }
    const pick = (key: 'addedToCart' | 'viewCart') => this.locale.pick(UI[key].en, UI[key].ar);
    this.toast.success(message ?? pick('addedToCart'), {
      actionLabel: pick('viewCart'),
      action: () => this.openDrawer(),
    });
  }

  /** One failure message for every "add to cart" in the app, with the shop's reason when it gave one. */
  announceAddFailed(error: unknown): void {
    this.toast.failure(error, this.locale.pick(UI.addToCartFailed.en, UI.addToCartFailed.ar));
  }

  /** The same for changing or removing what is in the cart. */
  announceUpdateFailed(error: unknown): void {
    this.toast.failure(error, this.locale.pick(UI.cartUpdateFailed.en, UI.cartUpdateFailed.ar));
  }

  updateQuantity(lineId: string, quantity: number) {
    return this.http
      .put<CartResponse>(`${this.baseUrl}/cart/items/${lineId}`, { quantity }, this.httpOptions)
      .pipe(tap((cart) => this.cartSignal.set(cart)));
  }

  removeItem(lineId: string) {
    return this.http
      .delete<CartResponse>(`${this.baseUrl}/cart/items/${lineId}`, this.httpOptions)
      .pipe(tap((cart) => this.cartSignal.set(cart)));
  }

  clear() {
    return this.http
      .delete<CartResponse>(`${this.baseUrl}/cart`, this.httpOptions)
      .pipe(tap((cart) => this.cartSignal.set(cart)));
  }

  applyPromo(code: string) {
    return this.http
      .post<CartResponse>(`${this.baseUrl}/cart/promo`, { code }, this.httpOptions)
      .pipe(tap((cart) => this.cartSignal.set(cart)));
  }

  removePromo() {
    return this.http
      .delete<CartResponse>(`${this.baseUrl}/cart/promo`, this.httpOptions)
      .pipe(tap((cart) => this.cartSignal.set(cart)));
  }
}
