import { A11yModule } from '@angular/cdk/a11y';
import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  HostListener,
  PLATFORM_ID,
  computed,
  effect,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { filter, map } from 'rxjs/operators';
import { UI, UiKey } from '../core/i18n/ui-text';
import { AuthService } from '../core/services/auth.service';
import { CartService } from '../core/services/cart.service';
import { LocaleService } from '../core/services/locale.service';
import { StorefrontNavService } from '../core/services/storefront-nav.service';
import { WishlistService } from '../core/services/wishlist.service';
import { signedInView } from '../core/utils/signed-in-view';
import { NotificationBellComponent } from '../shared/notification-bell/notification-bell.component';
import { StaffChatAlertComponent } from '../shared/chat/staff-chat-alert.component';
import { CartBumpDirective } from '../shared/ui/cart-bump.directive';
import { UiThemeToggleComponent } from '../shared/ui/ui-theme-toggle.component';
import { CustomerMegaMenuComponent } from './customer-mega-menu.component';
import { CustomerSearchSuggestComponent } from './customer-search-suggest.component';
import { CustomerShellState } from './customer-shell.state';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'app-customer-header',
  standalone: true,
  imports: [
    CartBumpDirective,
    A11yModule,
    RouterLink,
    RouterLinkActive,
    NotificationBellComponent,
    StaffChatAlertComponent,
    UiThemeToggleComponent,
    CustomerMegaMenuComponent,
    CustomerSearchSuggestComponent,
  ],
  templateUrl: './customer-header.component.html',
  styleUrl: './customer-header.component.css',
})
export class CustomerHeaderComponent {
  readonly auth = inject(AuthService);
  readonly signedIn = signedInView();
  readonly cart = inject(CartService);
  readonly wishlist = inject(WishlistService);
  readonly locale = inject(LocaleService);
  readonly shell = inject(CustomerShellState);
  readonly nav = inject(StorefrontNavService);
  private readonly router = inject(Router);
  private readonly platformId = inject(PLATFORM_ID);

  readonly headerScrolled = signal(false);
  readonly megaOpen = signal(false);
  private readonly mobileSearch = viewChild<CustomerSearchSuggestComponent>('mobileSearch');
  private openTimer?: ReturnType<typeof setTimeout>;
  private closeTimer?: ReturnType<typeof setTimeout>;

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((e) => e instanceof NavigationEnd),
      map(() => this.router.url),
    ),
    { initialValue: this.router.url },
  );

  /** Highlights the category link when the shop is filtered to it. */
  readonly activeCategoryId = computed(() => {
    const url = this.url();
    if (!url.startsWith('/shop')) return null;
    const id = new URLSearchParams(url.split('?')[1] ?? '').get('categoryId');
    return id ? Number(id) : null;
  });

  constructor() {
    this.nav.ensureLoaded();
    if (isPlatformBrowser(this.platformId)) {
      this.headerScrolled.set(window.scrollY > 6);
    }
    effect(() => {
      if (!isPlatformBrowser(this.platformId) || !this.shell.searchOpen()) return;
      const search = this.mobileSearch();
      if (search) queueMicrotask(() => search.focus());
    });
    this.router.events.pipe(filter((e) => e instanceof NavigationEnd)).subscribe(() => this.closeMega());
    inject(DestroyRef).onDestroy(() => {
      clearTimeout(this.openTimer);
      clearTimeout(this.closeTimer);
    });
  }

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  cartAriaLabel(): string {
    const count = this.cart.itemCount();
    return count > 0 ? this.t('cartWithCount').replace('{count}', String(count)) : this.t('cart');
  }

  wishlistAriaLabel(): string {
    const count = this.wishlist.count();
    return count > 0 ? this.t('wishlistWithCount').replace('{count}', String(count)) : this.t('wishlist');
  }

  /** The full cart page is already open there; otherwise use the drawer. */
  openCart(): void {
    if (this.router.url.startsWith('/cart')) return;
    this.cart.openDrawer();
  }

  // ---- Mega menu: click toggles; hover opens after a short intent delay ----
  toggleMega(): void {
    clearTimeout(this.openTimer);
    this.megaOpen.update((open) => !open);
  }

  openMegaSoon(): void {
    clearTimeout(this.closeTimer);
    if (this.megaOpen()) return;
    this.openTimer = setTimeout(() => this.megaOpen.set(true), 160);
  }

  cancelMegaOpen(): void {
    clearTimeout(this.openTimer);
  }

  scheduleMegaClose(): void {
    clearTimeout(this.openTimer);
    if (!this.megaOpen()) return;
    clearTimeout(this.closeTimer);
    this.closeTimer = setTimeout(() => this.megaOpen.set(false), 220);
  }

  cancelMegaClose(): void {
    clearTimeout(this.closeTimer);
  }

  closeMega(): void {
    clearTimeout(this.openTimer);
    clearTimeout(this.closeTimer);
    this.megaOpen.set(false);
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (this.shell.searchOpen()) this.shell.searchOpen.set(false);
    this.closeMega();
  }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    const target = event.target as HTMLElement | null;
    if (!target?.closest('.user-menu')) this.shell.userMenuOpen.set(false);
  }

  @HostListener('window:scroll')
  onWindowScroll(): void {
    if (!isPlatformBrowser(this.platformId)) return;
    const scrolled = window.scrollY > 6;
    if (scrolled !== this.headerScrolled()) this.headerScrolled.set(scrolled);
  }
}
