import { A11yModule } from '@angular/cdk/a11y';
import { ChangeDetectionStrategy, Component, HostListener, computed, effect, inject, signal } from '@angular/core';
import { NavigationStart, Router, RouterLink } from '@angular/router';
import { filter } from 'rxjs/operators';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { CartItem } from '../../core/models/cart.models';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { CartService } from '../../core/services/cart.service';
import { CatalogueService } from '../../core/services/catalogue.service';
import { LocaleService } from '../../core/services/locale.service';
import { formatIwnCurrency } from '../../core/utils/iwn-currency';

/**
 * Mini-cart drawer. Pure presentation over CartService — it reads the cart
 * signal and calls the same update/remove endpoints as the cart page.
 */
@Component({
  selector: 'app-cart-drawer',
  standalone: true,
  imports: [A11yModule, RouterLink, IwnCurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (cart.drawerOpen()) {
      <div class="fixed inset-0 z-drawer">
        <div class="cart-drawer__scrim absolute inset-0" (click)="close()" aria-hidden="true"></div>
        <aside
          class="cart-drawer absolute inset-y-0 end-0 flex w-full max-w-[26rem] flex-col"
          role="dialog"
          aria-modal="true"
          aria-labelledby="cart-drawer-title"
          cdkTrapFocus
          [cdkTrapFocusAutoCapture]="true"
        >
          <header class="flex items-center justify-between gap-3 border-b border-ink-200/80 px-5 py-4">
            <h2 id="cart-drawer-title" class="display-title m-0 flex items-center gap-2 text-lg">
              {{ t('cartDrawerTitle') }}
              @if (count() > 0) {
                <span class="rounded-full bg-brand-50 px-2 py-0.5 text-xs font-bold text-brand-700 tabular-nums">{{ count() }}</span>
              }
            </h2>
            <button type="button" class="ui-btn-icon" (click)="close()" [attr.aria-label]="t('cartDrawerClose')">
              <span class="material-icons" aria-hidden="true">close</span>
            </button>
          </header>

          @if (items().length === 0) {
            <div class="flex flex-1 flex-col items-center justify-center gap-3 px-8 text-center">
              <span class="flex h-16 w-16 items-center justify-center rounded-full bg-brand-50 text-brand-600">
                <span class="material-icons !text-[30px]" aria-hidden="true">shopping_bag</span>
              </span>
              <p class="m-0 text-base font-semibold text-ink-900">{{ t('cartEmpty') }}</p>
              <p class="m-0 text-sm text-ink-500">{{ t('cartDrawerEmptyLead') }}</p>
              <a routerLink="/shop" class="ui-btn-primary mt-2 no-underline" (click)="close()">{{ t('shopNow') }}</a>
            </div>
          } @else {
            @if (freeDelivery(); as fd) {
              <div class="border-b border-ink-200/80 bg-brand-50/60 px-5 py-3">
                <p class="m-0 flex items-center gap-1.5 text-xs font-semibold text-brand-800">
                  <span class="material-icons !text-[16px]" aria-hidden="true">local_shipping</span>
                  {{ fd.qualifies ? t('freeDeliveryUnlocked') : freeDeliveryRemaining(fd.amountRemaining) }}
                </p>
                <div class="mt-2 h-1.5 overflow-hidden rounded-full bg-brand-100" role="progressbar" [attr.aria-valuenow]="fd.progress" aria-valuemin="0" aria-valuemax="100">
                  <div class="cart-drawer__bar h-full rounded-full bg-brand-600" [style.width.%]="fd.progress"></div>
                </div>
              </div>
            }

            <ul class="m-0 flex-1 list-none space-y-1 overflow-y-auto overscroll-contain px-3 py-3" [attr.aria-busy]="busyLine() !== null">
              @for (item of items(); track item.lineId) {
                <li class="cart-drawer__line flex gap-3 rounded-2xl p-2" [class.opacity-60]="busyLine() === item.lineId">
                  <a [routerLink]="['/product', item.slug]" (click)="close()" class="cart-drawer__thumb relative block h-20 w-20 shrink-0 overflow-hidden rounded-xl">
                    @if (item.imageUrl) {
                      <img [src]="catalogue.resolveImageUrl(item.imageUrl)" [alt]="title(item)" class="h-full w-full object-contain p-1.5" loading="lazy" width="80" height="80" />
                    }
                  </a>
                  <div class="flex min-w-0 flex-1 flex-col">
                    <div class="flex items-start justify-between gap-2">
                      <a [routerLink]="['/product', item.slug]" (click)="close()" class="line-clamp-2 text-sm font-semibold leading-snug text-ink-900 no-underline hover:text-brand-700">{{ title(item) }}</a>
                      <button type="button" class="cart-drawer__remove" [disabled]="busyLine() !== null" (click)="remove(item)" [attr.aria-label]="t('cartDrawerRemove') + ': ' + title(item)">
                        <span class="material-icons !text-[18px]" aria-hidden="true">delete_outline</span>
                      </button>
                    </div>
                    <div class="mt-auto flex items-center justify-between gap-2 pt-2">
                      <div class="cart-drawer__qty inline-flex items-center rounded-full border border-ink-200" dir="ltr">
                        <button type="button" [disabled]="busyLine() !== null || item.quantity <= 1" (click)="setQty(item, item.quantity - 1)" [attr.aria-label]="t('cartDrawerQtyDecrease')">
                          <span class="material-icons !text-[16px]" aria-hidden="true">remove</span>
                        </button>
                        <span class="min-w-[1.75rem] text-center text-sm font-bold tabular-nums" aria-live="polite">{{ item.quantity }}</span>
                        <button type="button" [disabled]="busyLine() !== null || item.quantity >= item.maxQuantity" (click)="setQty(item, item.quantity + 1)" [attr.aria-label]="t('cartDrawerQtyIncrease')">
                          <span class="material-icons !text-[16px]" aria-hidden="true">add</span>
                        </button>
                      </div>
                      <span class="text-sm font-extrabold tabular-nums text-ink-900">{{ item.lineTotal | iwnCurrency }}</span>
                    </div>
                  </div>
                </li>
              }
            </ul>

            <footer class="space-y-3 border-t border-ink-200/80 px-5 pb-5 pt-4">
              @if (discount() > 0) {
                <div class="flex items-center justify-between text-sm text-success-fg">
                  <span>{{ t('discount') }}</span>
                  <span class="font-semibold tabular-nums">-{{ discount() | iwnCurrency }}</span>
                </div>
              }
              <div class="flex items-baseline justify-between">
                <span class="text-sm font-semibold text-ink-700">{{ t('subtotal') }}</span>
                <span class="text-xl font-extrabold tabular-nums text-ink-900">{{ total() | iwnCurrency }}</span>
              </div>
              <p class="m-0 text-xs text-ink-500">{{ t('cartDrawerDeliveryNote') }}</p>
              <div class="grid grid-cols-2 gap-2">
                <a routerLink="/cart" class="ui-btn-secondary no-underline" (click)="close()">{{ t('viewCart') }}</a>
                <a routerLink="/checkout" class="ui-btn-gradient no-underline" (click)="close()">
                  {{ t('checkout') }}
                  <span class="material-icons !text-[18px] rtl:-scale-x-100" aria-hidden="true">arrow_forward</span>
                </a>
              </div>
            </footer>
          }
        </aside>
      </div>
    }
  `,
  styles: `
    .cart-drawer__scrim {
      background: rgb(var(--rgb-scrim) / 0.45);
      backdrop-filter: blur(3px);
      animation: cart-fade 0.25s ease both;
    }
    .cart-drawer {
      background: rgb(var(--rgb-surface));
      box-shadow: var(--shadow-overlay);
      animation: cart-in 0.35s var(--ease-out) both;
    }
    :host-context([dir='rtl']) .cart-drawer { animation-name: cart-in-rtl; }
    .cart-drawer__line { transition: background-color 0.15s ease, opacity 0.15s ease; }
    .cart-drawer__line:hover { background: rgb(var(--rgb-ink-50)); }
    .cart-drawer__thumb { background: rgb(var(--rgb-stage)); }
    .cart-drawer__bar { transition: width 0.5s var(--ease-out); }
    .cart-drawer__remove {
      display: inline-flex; height: 2rem; width: 2rem; flex-shrink: 0;
      align-items: center; justify-content: center; border-radius: 999px;
      border: 0; background: transparent; color: rgb(var(--rgb-ink-400)); cursor: pointer;
    }
    .cart-drawer__remove:hover:not(:disabled) { color: rgb(var(--rgb-danger)); background: rgb(var(--rgb-danger-soft)); }
    .cart-drawer__qty button {
      display: inline-flex; height: 2rem; width: 2rem; align-items: center; justify-content: center;
      border: 0; border-radius: 999px; background: transparent; color: rgb(var(--rgb-ink-700)); cursor: pointer;
    }
    .cart-drawer__qty button:hover:not(:disabled) { background: rgb(var(--rgb-ink-100)); }
    .cart-drawer__qty button:disabled { opacity: 0.35; cursor: not-allowed; }
    @keyframes cart-fade { from { opacity: 0; } }
    @keyframes cart-in { from { transform: translateX(100%); } }
    @keyframes cart-in-rtl { from { transform: translateX(-100%); } }
  `,
})
export class CartDrawerComponent {
  protected readonly cart = inject(CartService);
  protected readonly catalogue = inject(CatalogueService);
  private readonly locale = inject(LocaleService);
  private readonly router = inject(Router);

  protected readonly busyLine = signal<string | null>(null);
  protected readonly items = computed(() => this.cart.cart()?.items ?? []);
  protected readonly count = computed(() => this.cart.itemCount());
  protected readonly discount = computed(() => this.cart.cart()?.discount ?? 0);
  protected readonly total = computed(() => this.cart.cart()?.total ?? 0);
  protected readonly freeDelivery = computed(() => {
    const fd = this.cart.cart()?.freeDelivery;
    if (!fd?.available || !fd.threshold) return null;
    const subtotal = this.cart.cart()?.subtotal ?? 0;
    const progress = fd.qualifies ? 100 : Math.max(4, Math.min(100, Math.round((subtotal / fd.threshold) * 100)));
    return { qualifies: fd.qualifies, amountRemaining: fd.amountRemaining, progress };
  });

  constructor() {
    this.router.events.pipe(filter((e) => e instanceof NavigationStart)).subscribe(() => this.close());
    effect(() => {
      if (typeof document === 'undefined') return;
      document.documentElement.style.overflow = this.cart.drawerOpen() ? 'hidden' : '';
    });
  }

  protected t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  protected title(item: CartItem): string {
    return this.locale.isArabic() && item.titleAr ? item.titleAr : item.title;
  }

  protected freeDeliveryRemaining(amount: number): string {
    return this.t('freeDeliveryRemaining').replace('{amount}', formatIwnCurrency(amount, this.locale));
  }

  @HostListener('document:keydown.escape')
  protected close(): void {
    if (this.cart.drawerOpen()) this.cart.closeDrawer();
  }

  protected setQty(item: CartItem, quantity: number): void {
    if (quantity < 1 || quantity > item.maxQuantity) return;
    this.busyLine.set(item.lineId);
    this.cart.updateQuantity(item.lineId, quantity).subscribe({
      next: () => this.busyLine.set(null),
      error: () => this.busyLine.set(null),
    });
  }

  protected remove(item: CartItem): void {
    this.busyLine.set(item.lineId);
    this.cart.removeItem(item.lineId).subscribe({
      next: () => this.busyLine.set(null),
      error: () => this.busyLine.set(null),
    });
  }
}
