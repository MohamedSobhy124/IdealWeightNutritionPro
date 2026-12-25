import { Injectable, computed, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import { tap } from 'rxjs/operators';
import { environment } from '../../../environments/environment';
import { WishlistResponse, WishlistToggleResponse } from '../models/wishlist.models';
import { UI } from '../i18n/ui-text';
import { UiToastService } from '../../shared/ui/ui-toast.service';
import { AuthService } from './auth.service';
import { LocaleService } from './locale.service';

@Injectable({ providedIn: 'root' })
export class WishlistService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.apiBaseUrl;
  private readonly toast = inject(UiToastService);
  private readonly locale = inject(LocaleService);
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);

  private readonly countSignal = signal(0);
  private readonly productIdsSignal = signal<Set<number>>(new Set());

  readonly count = computed(() => this.countSignal());
  readonly productIds = computed(() => this.productIdsSignal());

  isInWishlist(productId: number): boolean {
    return this.productIdsSignal().has(productId);
  }

  load() {
    return this.http
      .get<WishlistResponse>(`${this.baseUrl}/wishlist`, { withCredentials: true })
      .pipe(
        tap((res) => {
          this.countSignal.set(res.count);
          this.productIdsSignal.set(new Set(res.items.map((i) => i.productId)));
        })
      );
  }

  loadProductIds() {
    return this.http
      .get<{ productIds: number[] }>(`${this.baseUrl}/wishlist/product-ids`, { withCredentials: true })
      .pipe(
        tap((res) => {
          this.productIdsSignal.set(new Set(res.productIds));
          this.countSignal.set(res.productIds.length);
        })
      );
  }

  getWishlist() {
    return this.http.get<WishlistResponse>(`${this.baseUrl}/wishlist`, { withCredentials: true });
  }

  /** True when signed in. Otherwise says why and opens the sign-in page, which leads back here. */
  requireSignIn(): boolean {
    if (this.auth.isAuthenticated()) return true;
    this.toast.info(this.locale.pick(UI.loginForWishlist.en, UI.loginForWishlist.ar));
    void this.router.navigate(['/auth/login'], { queryParams: { returnUrl: this.router.url } });
    return false;
  }

  toggle(productId: number) {
    return this.http
      .post<WishlistToggleResponse>(`${this.baseUrl}/wishlist/toggle`, { productId }, { withCredentials: true })
      .pipe(
        tap({
          error: (error) => this.toast.failure(error, this.locale.pick(UI.wishlistFailed.en, UI.wishlistFailed.ar)),
        }),
        tap((res) => {
          this.countSignal.set(res.wishlistCount);
          const next = new Set(this.productIdsSignal());
          if (res.isInWishlist) next.add(productId);
          else next.delete(productId);
          this.productIdsSignal.set(next);
          this.announceToggle(res.isInWishlist);
        })
      );
  }

  /** One toast for every heart tap in the app; "added" links straight to the wishlist. */
  private announceToggle(added: boolean): void {
    const pick = (key: 'wishlistAdded' | 'wishlistRemoved' | 'viewWishlist') => this.locale.pick(UI[key].en, UI[key].ar);
    if (added) {
      this.toast.success(pick('wishlistAdded'), {
        actionLabel: pick('viewWishlist'),
        action: () => void this.router.navigateByUrl('/wishlist'),
      });
    } else {
      this.toast.info(pick('wishlistRemoved'), { duration: 2500 });
    }
  }

  remove(wishlistItemId: number) {
    return this.http.delete(`${this.baseUrl}/wishlist/${wishlistItemId}`, { withCredentials: true });
  }

  clearLocal() {
    this.countSignal.set(0);
    this.productIdsSignal.set(new Set());
  }
}
