import { Injectable, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import { tap } from 'rxjs/operators';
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
  private readonly router = inject(Router);

  private readonly cartSignal = signal<CartResponse | null>(null);
  readonly cart = this.cartSignal.asReadonly();
  readonly itemCount = () => this.cartSignal()?.itemCount ?? 0;

  /** Bumps on every announced add; the cart icons watch it to play their bounce. */
  private readonly addedTick = signal(0);
  readonly added = this.addedTick.asReadonly();

  load() {
    return this.http
      .get<CartResponse>(`${this.baseUrl}/cart`, this.httpOptions)
      .pipe(tap((cart) => this.cartSignal.set(cart)));
  }

  addItem(request: AddCartItemRequest, options: AddToCartOptions = {}) {
    return this.http
      .post<CartResponse>(`${this.baseUrl}/cart/items`, request, this.httpOptions)
      .pipe(
        tap((cart) => {
          this.cartSignal.set(cart);
          if (!options.silent) this.announceAdded(options.successMessage);
        }),
      );
  }

  /** One success cue for every "add to cart" in the app: a toast with View cart, and the icon bounce. */
  private announceAdded(message?: string): void {
    this.addedTick.update((n) => n + 1);
    const pick = (key: 'addedToCart' | 'viewCart') => this.locale.pick(UI[key].en, UI[key].ar);
    this.toast.success(message ?? pick('addedToCart'), {
      actionLabel: pick('viewCart'),
      action: () => void this.router.navigate(['/cart']),
    });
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
