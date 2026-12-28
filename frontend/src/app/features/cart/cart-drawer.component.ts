import { A11yModule } from '@angular/cdk/a11y';
import { ChangeDetectionStrategy, Component, HostListener, computed, effect, inject, signal, untracked } from '@angular/core';
import { NavigationStart, Router, RouterLink } from '@angular/router';
import { filter } from 'rxjs/operators';
import { UI, UiKey } from '../../core/i18n/ui-text';
import { CartItem } from '../../core/models/cart.models';
import { IwnCurrencyPipe } from '../../core/pipes/iwn-currency.pipe';
import { CartService } from '../../core/services/cart.service';
import { CatalogueService } from '../../core/services/catalogue.service';
import { LocaleService } from '../../core/services/locale.service';
import { cartLineStock, oneFewer } from '../../core/utils/cart-line-stock';
import { cartPriceChange } from '../../core/utils/cart-price-change';
import { formatIwnCurrency } from '../../core/utils/iwn-currency';
import { chosenOption, withOption } from '../../core/utils/order-line-name';
import { UiLoadErrorComponent } from '../../shared/ui';

/**
 * Mini-cart drawer. Pure presentation over CartService — it reads the cart
 * signal and calls the same update/remove endpoints as the cart page.
 */
@Component({
  selector: 'app-cart-drawer',
  standalone: true,
  imports: [A11yModule, RouterLink, IwnCurrencyPipe, UiLoadErrorComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (cart.drawerOpen()) {
      <div class="fixed inset-0 z-drawer">
        <div class="cd__scrim absolute inset-0" (click)="close()" aria-hidden="true"></div>
        <aside
          class="cd absolute inset-y-0 end-0 flex w-full max-w-[27rem] flex-col"
          role="dialog"
          aria-modal="true"
          aria-labelledby="cart-drawer-title"
          cdkTrapFocus
          [cdkTrapFocusAutoCapture]="true"
        >
          <header class="cd__head">
            <span class="cd__bag" aria-hidden="true">
              <span class="material-icons">shopping_bag</span>
              @if (count() > 0) { <span class="cd__bag-count">{{ count() }}</span> }
            </span>
            <div class="cd__head-copy">
              <h2 id="cart-drawer-title" class="cd__title">{{ t('cartDrawerTitle') }}</h2>
              @if (count() > 0) {
                <p class="cd__sub">{{ t('cartDrawerItemCount').replace('{n}', '' + count()) }}</p>
              }
            </div>
            <button type="button" class="cd__close" (click)="close()" [attr.aria-label]="t('cartDrawerClose')">
              <span class="material-icons" aria-hidden="true">close</span>
            </button>
          </header>

          @if (!cart.cart()) {
            <div class="cd__empty">
              @if (loadFailed()) {
                <ui-load-error (retry)="load()" />
              } @else {
                <p class="cd__empty-lead" role="status">{{ t('loading') }}</p>
              }
            </div>
          } @else if (items().length === 0) {
            <div class="cd__empty">
              <span class="cd__empty-art" aria-hidden="true">
                <span class="cd__empty-ring"></span>
                <span class="material-icons">shopping_bag</span>
              </span>
              <p class="cd__empty-title">{{ t('cartEmpty') }}</p>
              <p class="cd__empty-lead">{{ t('cartDrawerEmptyLead') }}</p>
              <a routerLink="/shop" class="cd__cta no-underline" (click)="close()">
                {{ t('shopNow') }}<span class="material-icons rtl:-scale-x-100" aria-hidden="true">arrow_forward</span>
              </a>
            </div>
          } @else {
            <div class="cd__body">
              @if (freeDelivery(); as fd) {
                <div class="cd__fd" [class.is-done]="fd.qualifies">
                  <div class="cd__fd-top">
                    <span class="cd__fd-icon material-icons" aria-hidden="true">{{ fd.qualifies ? 'celebration' : 'local_shipping' }}</span>
                    <div class="min-w-0">
                      <p class="cd__fd-title">{{ fd.qualifies ? t('cartDrawerUnlocked') : t('cartDrawerAlmost') }}</p>
                      <p class="cd__fd-lead">{{ fd.qualifies ? t('freeDeliveryUnlocked') : freeDeliveryRemaining(fd.amountRemaining) }}</p>
                    </div>
                  </div>
                  <div class="cd__track" role="progressbar" [attr.aria-valuenow]="fd.progress" aria-valuemin="0" aria-valuemax="100">
                    <div class="cd__fill" [style.width.%]="fd.progress"></div>
                    <span class="cd__truck material-icons" aria-hidden="true" [style.inset-inline-start]="'calc(' + fd.progress + '% - 0.8rem)'">local_shipping</span>
                  </div>
                </div>
              }

              <ul class="cd__list" [attr.aria-busy]="busyLine() !== null">
                @for (item of items(); track item.lineId; let i = $index) {
                  <li class="cd__line" [class.is-busy]="busyLine() === item.lineId" [style.animation-delay.ms]="40 * i">
                    <a [routerLink]="link(item)" (click)="close()" class="cd__thumb">
                      @if (item.imageUrl) {
                        <img [src]="catalogue.resolveImageUrl(item.imageUrl, 84)" [alt]="title(item)" loading="lazy" width="84" height="84" />
                      }
                    </a>
                    <div class="cd__info">
                      <div class="cd__row">
                        <a [routerLink]="link(item)" (click)="close()" class="cd__name">{{ title(item) }}</a>
                        <button type="button" class="cd__remove" [disabled]="busyLine() !== null" (click)="remove(item)" [attr.aria-label]="t('cartDrawerRemove') + ': ' + fullName(item)">
                          <span class="material-icons" aria-hidden="true">delete_outline</span>
                        </button>
                      </div>
                      @if (option(item); as chosen) {
                        <span class="cd__option"><bdi>{{ chosen }}</bdi></span>
                      }
                      @if (lineStock(item) === 'out') {
                        <span class="cd__oos">{{ t('outOfStock') }}</span>
                      } @else if (lineStock(item) === 'over') {
                        <span class="cd__price-up">{{ t('cartLineOver').replace('{n}', '' + item.maxQuantity) }}</span>
                      } @else if (item.quantity > 1) {
                        <span class="cd__each">{{ t('cartDrawerEach').replace('{price}', money(item.unitPrice)) }}</span>
                      }
                      @if (item.previousUnitPrice) {
                        <span class="cd__price-up">{{ priceChange(item) }}</span>
                      }
                      <div class="cd__row cd__row--end">
                        <div class="cd__qty" dir="ltr">
                          <button type="button" [disabled]="busyLine() !== null || item.quantity <= 1" (click)="setQty(item, oneFewer(item))" [attr.aria-label]="t('cartDrawerQtyDecrease')">
                            <span class="material-icons" aria-hidden="true">remove</span>
                          </button>
                          <span class="cd__qty-n" aria-live="polite">{{ item.quantity }}</span>
                          <button type="button" [disabled]="busyLine() !== null || item.quantity >= item.maxQuantity" (click)="setQty(item, item.quantity + 1)" [attr.aria-label]="t('cartDrawerQtyIncrease')">
                            <span class="material-icons" aria-hidden="true">add</span>
                          </button>
                        </div>
                        <span class="cd__total">{{ item.lineTotal | iwnCurrency }}</span>
                      </div>
                    </div>
                  </li>
                }
              </ul>
            </div>

            <footer class="cd__foot">
              <div class="cd__sum">
                @if (discount() > 0) {
                  <div class="cd__sum-row cd__sum-row--save">
                    <span><span class="material-icons" aria-hidden="true">sell</span>{{ t('discount') }}</span>
                    <span class="tabular-nums">-{{ discount() | iwnCurrency }}</span>
                  </div>
                }
                <div class="cd__sum-row">
                  <span class="cd__sum-label">{{ t('total') }}</span>
                  <span class="cd__sum-total">{{ total() | iwnCurrency }}</span>
                </div>
                <p class="cd__note">{{ t('cartDrawerDeliveryNote') }}</p>
              </div>
              @if (blocked()) {
                <p class="cd__blocked" role="status">{{ t('cartBlocked') }}</p>
              } @else {
                <a routerLink="/checkout" class="cd__checkout no-underline" (click)="close()">
                  <span class="cd__checkout-shine" aria-hidden="true"></span>
                  <span class="material-icons" aria-hidden="true">lock</span>
                  <span class="cd__checkout-label">{{ t('checkout') }}</span>
                  <span class="cd__checkout-total">{{ total() | iwnCurrency }}</span>
                </a>
              }
              <div class="cd__links">
                <a routerLink="/cart" class="cd__link no-underline" (click)="close()">
                  <span class="material-icons" aria-hidden="true">shopping_cart</span>{{ t('viewCart') }}
                </a>
                <button type="button" class="cd__link" (click)="close()">
                  {{ t('cartDrawerKeepShopping') }}
                </button>
              </div>
              <div class="cd__trust">
                <span><span class="material-icons" aria-hidden="true">verified_user</span>{{ t('cartDrawerSecure') }}</span>
                <span><span class="material-icons" aria-hidden="true">credit_card</span>{{ t('cartDrawerPayLater') }}</span>
              </div>
            </footer>
          }
        </aside>
      </div>
    }
  `,
  styles: `
    .cd__scrim { background: rgb(var(--rgb-scrim) / 0.45); backdrop-filter: blur(4px); animation: cd-fade 0.25s ease both; }
    .cd {
      background: rgb(var(--rgb-surface)); box-shadow: var(--shadow-overlay);
      animation: cd-in 0.4s cubic-bezier(0.2, 0.9, 0.25, 1) both;
    }
    @media (min-width: 480px) {
      .cd { inset-block: 0.6rem; inset-inline-end: 0.6rem; border-radius: 1.6rem; overflow: hidden; }
    }
    :host-context([dir='rtl']) .cd { animation-name: cd-in-rtl; }

    /* Header */
    .cd__head {
      position: relative; display: flex; align-items: center; gap: 0.75rem; padding: 1rem 1.1rem 0.9rem;
      background: linear-gradient(135deg, rgb(var(--rgb-brand-50)), rgb(var(--rgb-sky-soft) / 0.7));
      border-bottom: 1px solid rgb(var(--rgb-ink-200) / 0.6);
    }
    .cd__bag {
      position: relative; display: grid; place-items: center; flex: none; width: 2.75rem; height: 2.75rem; border-radius: 0.95rem;
      background: var(--grad-brand, rgb(var(--rgb-brand-solid))); color: #fff; box-shadow: 0 12px 22px -14px rgb(var(--rgb-brand-600));
    }
    .cd__bag-count {
      position: absolute; top: -0.35rem; inset-inline-end: -0.35rem; min-width: 1.3rem; height: 1.3rem; padding-inline: 0.3rem;
      display: grid; place-items: center; border-radius: 999px; background: rgb(var(--rgb-berry-solid)); color: #fff;
      font-size: 0.68rem; font-weight: 800; box-shadow: 0 0 0 2px rgb(var(--rgb-surface));
    }
    .cd__head-copy { flex: 1; min-width: 0; }
    .cd__title { margin: 0; font-size: 1.15rem; font-weight: 800; color: rgb(var(--rgb-ink-900)); }
    .cd__sub { margin: 0; font-size: 0.75rem; font-weight: 600; color: rgb(var(--rgb-ink-600)); }
    .cd__close {
      display: grid; place-items: center; width: 2.75rem; height: 2.75rem; border: 0; border-radius: 999px;
      background: rgb(var(--rgb-surface-raised)); color: rgb(var(--rgb-ink-700)); cursor: pointer;
      box-shadow: 0 6px 14px -10px rgb(0 0 0 / 0.5); transition: transform 0.2s ease;
    }
    .cd__close:hover { transform: rotate(90deg); color: rgb(var(--rgb-ink-900)); }

    .cd__body { flex: 1; min-height: 0; overflow-y: auto; overscroll-behavior: contain; padding: 0.9rem 0.9rem 0.5rem; }

    /* Free delivery progress */
    .cd__fd {
      margin-bottom: 0.8rem; padding: 0.8rem 0.9rem 0.95rem; border-radius: 1.1rem;
      background: rgb(var(--rgb-surface-raised)); border: 1px solid rgb(var(--rgb-brand-500) / 0.18);
    }
    .cd__fd.is-done { background: linear-gradient(135deg, rgb(var(--rgb-success-soft)), rgb(var(--rgb-brand-50))); border-color: rgb(var(--rgb-success-fg) / 0.25); }
    .cd__fd-top { display: flex; align-items: center; gap: 0.6rem; }
    .cd__fd-icon {
      display: grid; place-items: center; flex: none; width: 2.1rem; height: 2.1rem; border-radius: 0.7rem;
      background: rgb(var(--rgb-brand-50)); color: rgb(var(--rgb-brand-700)); font-size: 19px;
    }
    .cd__fd.is-done .cd__fd-icon { background: rgb(var(--rgb-brand-solid)); color: #fff; animation: cd-pop 0.6s ease both; }
    .cd__fd-title { margin: 0; font-size: 0.82rem; font-weight: 800; color: rgb(var(--rgb-ink-900)); }
    .cd__fd-lead { margin: 0; font-size: 0.74rem; color: rgb(var(--rgb-ink-600)); }
    .cd__track { position: relative; height: 0.5rem; margin-top: 0.85rem; border-radius: 999px; background: rgb(var(--rgb-ink-100)); }
    .cd__fill {
      height: 100%; border-radius: inherit; transition: width 0.6s cubic-bezier(0.2, 0.9, 0.25, 1);
      background: linear-gradient(90deg, rgb(var(--rgb-brand-500)), rgb(var(--rgb-lime)));
      background-size: 200% 100%; animation: cd-flow 2.5s linear infinite;
    }
    :host-context([dir='rtl']) .cd__fill { background: linear-gradient(270deg, rgb(var(--rgb-brand-500)), rgb(var(--rgb-lime))); background-size: 200% 100%; }
    .cd__truck {
      position: absolute; top: 50%; display: grid; place-items: center; width: 1.6rem; height: 1.6rem; margin-top: -0.8rem;
      border-radius: 999px; background: rgb(var(--rgb-surface-raised)); color: rgb(var(--rgb-brand-700)); font-size: 15px;
      box-shadow: 0 3px 10px -3px rgb(0 0 0 / 0.35); transition: inset-inline-start 0.6s cubic-bezier(0.2, 0.9, 0.25, 1);
    }
    :host-context([dir='rtl']) .cd__truck { transform: scaleX(-1); }
    .cd__fd.is-done .cd__truck { color: rgb(var(--rgb-success-fg)); }

    /* Lines */
    .cd__list { margin: 0; padding: 0; list-style: none; display: flex; flex-direction: column; gap: 0.55rem; }
    .cd__line {
      display: flex; gap: 0.75rem; padding: 0.6rem; border-radius: 1.1rem; background: rgb(var(--rgb-surface-raised));
      border: 1px solid rgb(var(--rgb-ink-200) / 0.7); animation: cd-rise 0.35s ease both;
      transition: opacity 0.2s ease, transform 0.2s ease, box-shadow 0.2s ease;
    }
    .cd__line:hover { box-shadow: 0 14px 26px -22px rgb(var(--rgb-forest-deep) / 0.8); }
    .cd__line.is-busy { opacity: 0.55; transform: scale(0.99); }
    .cd__thumb {
      display: block; flex: none; width: 5.25rem; height: 5.25rem; border-radius: 0.85rem; overflow: hidden;
      background: radial-gradient(110% 80% at 50% 0%, rgb(255 255 255 / 0.95), transparent 60%), rgb(var(--rgb-stage));
    }
    :host-context(.dark) .cd__thumb { background: radial-gradient(70% 66% at 50% 48%, #f3f6f4 0%, #e6ece8 50%, #a9b5ae 78%, rgb(var(--rgb-stage)) 100%); }
    .cd__thumb img { width: 100%; height: 100%; object-fit: contain; padding: 0.4rem; mix-blend-mode: multiply; }
    .cd__info { display: flex; flex: 1; min-width: 0; flex-direction: column; gap: 0.2rem; }
    .cd__row { display: flex; align-items: flex-start; justify-content: space-between; gap: 0.4rem; }
    .cd__row--end { align-items: center; margin-top: auto; padding-top: 0.3rem; }
    .cd__name {
      display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden;
      font-size: 0.85rem; font-weight: 700; line-height: 1.35; color: rgb(var(--rgb-ink-900)); text-decoration: none;
    }
    .cd__name:hover { color: rgb(var(--rgb-brand-700)); }
    .cd__remove {
      display: grid; place-items: center; flex: none; width: 2.75rem; height: 2.75rem; margin-block: -0.45rem; margin-inline: 0 -0.4rem; border: 0; border-radius: 999px;
      background: transparent; color: rgb(var(--rgb-ink-400)); cursor: pointer; transition: color 0.15s, background 0.15s;
    }
    .cd__remove .material-icons { font-size: 18px; }
    .cd__remove:hover:not(:disabled) { color: rgb(var(--rgb-danger)); background: rgb(var(--rgb-danger-soft)); }
    .cd__option { font-size: 0.75rem; line-height: 1.4; color: rgb(var(--rgb-ink-700)); overflow-wrap: anywhere; }
    .cd__each { font-size: 0.72rem; color: rgb(var(--rgb-ink-500)); }
    .cd__price-up { font-size: 0.75rem; font-weight: 600; color: rgb(var(--rgb-warning-fg)); }
    .cd__oos {
      align-self: flex-start; padding: 0.1rem 0.5rem; border-radius: 999px; background: rgb(var(--rgb-danger-soft));
      color: rgb(var(--rgb-danger)); font-size: 0.7rem; font-weight: 800;
    }
    .cd__qty { display: inline-flex; align-items: center; padding: 0.15rem; border-radius: 999px; background: rgb(var(--rgb-brand-50)); }
    .cd__qty button {
      display: grid; place-items: center; width: 2.75rem; height: 2.75rem; border: 0; border-radius: 999px;
      background: rgb(var(--rgb-surface-raised)); color: rgb(var(--rgb-brand-700)); cursor: pointer;
      box-shadow: 0 2px 6px -3px rgb(0 0 0 / 0.3); transition: transform 0.12s ease;
    }
    .cd__qty button .material-icons { font-size: 16px; }
    .cd__qty button:active:not(:disabled) { transform: scale(0.88); }
    .cd__qty button:disabled { opacity: 0.4; cursor: not-allowed; box-shadow: none; }
    .cd__qty-n { min-width: 1.9rem; text-align: center; font-size: 0.88rem; font-weight: 800; color: rgb(var(--rgb-ink-900)); font-variant-numeric: tabular-nums; }
    .cd__total { font-size: 0.95rem; font-weight: 900; color: rgb(var(--rgb-ink-900)); font-variant-numeric: tabular-nums; }

    /* Footer */
    .cd__foot {
      position: relative; padding: 0.9rem 1.1rem calc(1rem + env(safe-area-inset-bottom));
      background: rgb(var(--rgb-surface) / 0.92); backdrop-filter: blur(10px);
      border-top: 1px solid rgb(var(--rgb-ink-200) / 0.7); box-shadow: 0 -18px 30px -26px rgb(0 0 0 / 0.5);
    }
    .cd__sum { display: flex; flex-direction: column; gap: 0.25rem; margin-bottom: 0.75rem; }
    .cd__sum-row { display: flex; align-items: baseline; justify-content: space-between; gap: 0.5rem; }
    .cd__sum-row--save { font-size: 0.82rem; font-weight: 700; color: rgb(var(--rgb-success-fg)); }
    .cd__sum-row--save > span:first-child { display: inline-flex; align-items: center; gap: 0.3rem; }
    .cd__sum-row--save .material-icons { font-size: 16px; }
    .cd__sum-label { font-size: 0.85rem; font-weight: 700; color: rgb(var(--rgb-ink-700)); }
    .cd__sum-total { font-size: 1.45rem; font-weight: 900; color: rgb(var(--rgb-ink-900)); font-variant-numeric: tabular-nums; }
    .cd__note { margin: 0; font-size: 0.72rem; color: rgb(var(--rgb-ink-500)); }
    .cd__checkout {
      position: relative; display: flex; align-items: center; gap: 0.55rem; min-height: 3.35rem; padding-inline: 1.1rem 0.45rem;
      overflow: hidden; border-radius: 999px; background: var(--grad-brand, rgb(var(--rgb-brand-solid))); color: #fff;
      box-shadow: 0 18px 30px -18px rgb(var(--rgb-brand-600)); transition: transform 0.15s ease, filter 0.15s ease;
    }
    .cd__checkout:hover { filter: brightness(1.06); transform: translateY(-1px); }
    .cd__checkout:active { transform: scale(0.985); }
    .cd__checkout .material-icons { font-size: 18px; opacity: 0.9; }
    .cd__checkout-label { flex: 1; font-size: 1rem; font-weight: 800; }
    .cd__checkout-total {
      padding: 0.5rem 0.85rem; border-radius: 999px; background: rgb(0 0 0 / 0.18); box-shadow: inset 0 0 0 1px rgb(255 255 255 / 0.3);
      font-size: 0.88rem; font-weight: 800; font-variant-numeric: tabular-nums;
    }
    .cd__checkout-shine {
      position: absolute; inset: 0 auto 0 -40%; width: 35%; pointer-events: none;
      background: linear-gradient(100deg, transparent, rgb(255 255 255 / 0.35), transparent);
      animation: cd-shine 3.2s ease-in-out infinite;
    }
    .cd__blocked { margin: 0; padding: 0.7rem 0.9rem; border-radius: 1rem; background: rgb(var(--rgb-warning-soft)); color: rgb(var(--rgb-warning-fg)); font-size: 0.8rem; font-weight: 700; }
    .cd__links { display: flex; justify-content: space-between; gap: 0.5rem; margin-top: 0.6rem; }
    .cd__link {
      display: inline-flex; align-items: center; gap: 0.3rem; min-height: 2.75rem; padding: 0.35rem 0.2rem; border: 0; background: none;
      color: rgb(var(--rgb-ink-700)); font: inherit; font-size: 0.8rem; font-weight: 700; cursor: pointer;
    }
    .cd__link .material-icons { font-size: 17px; }
    .cd__link:hover { color: rgb(var(--rgb-brand-700)); text-decoration: underline; }
    .cd__trust {
      display: flex; flex-wrap: wrap; justify-content: center; gap: 0.35rem 1rem; margin-top: 0.55rem; padding-top: 0.6rem;
      border-top: 1px dashed rgb(var(--rgb-ink-200)); font-size: 0.7rem; font-weight: 600; color: rgb(var(--rgb-ink-500));
    }
    .cd__trust span { display: inline-flex; align-items: center; gap: 0.25rem; }
    .cd__trust .material-icons { font-size: 15px; color: rgb(var(--rgb-brand-600)); }

    /* Empty */
    .cd__empty { display: flex; flex: 1; flex-direction: column; align-items: center; justify-content: center; gap: 0.5rem; padding: 2rem; text-align: center; }
    .cd__empty-art {
      position: relative; display: grid; place-items: center; width: 6rem; height: 6rem; margin-bottom: 0.5rem; border-radius: 999px;
      background: linear-gradient(135deg, rgb(var(--rgb-brand-50)), rgb(var(--rgb-sky-soft))); color: rgb(var(--rgb-brand-600));
    }
    .cd__empty-art .material-icons { font-size: 40px; animation: cd-float 3s ease-in-out infinite; }
    .cd__empty-ring { position: absolute; inset: -0.5rem; border-radius: 999px; border: 2px dashed rgb(var(--rgb-brand-500) / 0.35); animation: cd-spin 14s linear infinite; }
    .cd__empty-title { margin: 0; font-size: 1.05rem; font-weight: 800; color: rgb(var(--rgb-ink-900)); }
    .cd__empty-lead { margin: 0; font-size: 0.85rem; color: rgb(var(--rgb-ink-500)); }
    .cd__cta {
      display: inline-flex; align-items: center; gap: 0.35rem; margin-top: 0.6rem; padding: 0.75rem 1.4rem; border-radius: 999px;
      background: var(--grad-brand, rgb(var(--rgb-brand-solid))); color: #fff; font-weight: 800;
    }
    .cd__cta .material-icons { font-size: 18px; }

    @keyframes cd-fade { from { opacity: 0; } }
    @keyframes cd-in { from { transform: translateX(105%); } }
    @keyframes cd-in-rtl { from { transform: translateX(-105%); } }
    @keyframes cd-rise { from { opacity: 0; transform: translateY(8px); } }
    @keyframes cd-flow { to { background-position: -200% 0; } }
    @keyframes cd-shine { 0%, 55% { left: -40%; } 100% { left: 120%; } }
    @keyframes cd-pop { 40% { transform: scale(1.18) rotate(-8deg); } }
    @keyframes cd-float { 50% { transform: translateY(-4px); } }
    @keyframes cd-spin { to { transform: rotate(360deg); } }
    @media (prefers-reduced-motion: reduce) {
      .cd, .cd__scrim, .cd__line, .cd__fill, .cd__checkout-shine, .cd__fd-icon, .cd__empty-art .material-icons, .cd__empty-ring { animation: none !important; }
      .cd__fill, .cd__truck, .cd__close, .cd__checkout { transition: none; }
      .cd__checkout-shine { display: none; }
    }
  `,
})
export class CartDrawerComponent {
  protected readonly cart = inject(CartService);
  protected readonly catalogue = inject(CatalogueService);
  private readonly locale = inject(LocaleService);
  private readonly router = inject(Router);

  protected readonly busyLine = signal<string | null>(null);
  protected readonly items = computed(() => this.cart.cart()?.items ?? []);
  protected readonly loadFailed = signal(false);
  protected readonly blocked = computed(() => this.items().some((item) => cartLineStock(item) !== 'ok'));
  protected readonly lineStock = cartLineStock;
  protected readonly oneFewer = oneFewer;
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
    // The cart may not have arrived when the page opened.
    effect(() => {
      if (this.cart.drawerOpen() && !untracked(this.cart.cart)) untracked(() => this.load());
    });
  }

  protected load(): void {
    this.loadFailed.set(false);
    this.cart.load().subscribe({ error: () => this.loadFailed.set(true) });
  }

  protected link(item: CartItem): (string | number)[] {
    return item.comboOfferId ? ['/combos', item.comboOfferId] : ['/product', item.slug];
  }

  protected t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  protected title(item: CartItem): string {
    return this.locale.isArabic() && item.titleAr ? item.titleAr : item.title;
  }

  protected option(item: CartItem): string | null {
    return chosenOption(item, this.locale.isArabic());
  }

  /** For screen readers and messages: the same product can be in the cart with several options. */
  protected fullName(item: CartItem): string {
    return withOption(this.title(item), this.option(item));
  }

  protected priceChange(item: CartItem): string {
    return cartPriceChange(item, this.locale);
  }

  protected money(amount: number): string {
    return formatIwnCurrency(amount, this.locale);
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
      error: (error) => {
        this.busyLine.set(null);
        this.cart.announceUpdateFailed(error);
      },
    });
  }

  protected remove(item: CartItem): void {
    this.busyLine.set(item.lineId);
    this.cart.removeItem(item.lineId).subscribe({
      next: () => this.busyLine.set(null),
      error: (error) => {
        this.busyLine.set(null);
        this.cart.announceUpdateFailed(error);
      },
    });
  }
}
