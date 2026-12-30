import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, inject, OnInit, PLATFORM_ID, signal, untracked } from '@angular/core';
import { ActivatedRouteSnapshot, NavigationEnd, NavigationStart, Router, RouterOutlet, Scroll } from '@angular/router';
import { filter } from 'rxjs/operators';
import { UI, UiKey } from './core/i18n/ui-text';
import { AuthService } from './core/services/auth.service';
import { CartService } from './core/services/cart.service';
import { FlyToCartService } from './core/services/fly-to-cart.service';
import { StorefrontThemeService } from './core/services/storefront-theme.service';
import { SeasonRibbonComponent } from './layout/season-ribbon.component';
import { LocaleService } from './core/services/locale.service';
import { SeoService } from './core/services/seo.service';
import { WishlistService } from './core/services/wishlist.service';
import { AnalyticsService } from './core/services/analytics.service';
import { organizationSchema, websiteSchema } from './core/seo/structured-data';
import { environment } from '../environments/environment';
import { FlashSaleBannerComponent } from './features/promotions/flash-sale-banner.component';
import { CartDrawerComponent } from './features/cart/cart-drawer.component';
import { CustomerBottomNavComponent } from './layout/customer-bottom-nav.component';
import { CustomerDrawerComponent } from './layout/customer-drawer.component';
import { CustomerFooterComponent } from './layout/customer-footer.component';
import { CustomerHeaderComponent } from './layout/customer-header.component';
import { CustomerShellState } from './layout/customer-shell.state';
import { LiveChatComponent } from './shared/chat/live-chat.component';
import { ContactFloatingComponent } from './shared/contact-floating/contact-floating.component';
import { UiFeedbackHostComponent } from './shared/ui/ui-feedback-host.component';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'app-root',
  standalone: true,
  imports: [
    SeasonRibbonComponent,
    RouterOutlet,
    FlashSaleBannerComponent,
    ContactFloatingComponent,
    LiveChatComponent,
    UiFeedbackHostComponent,
    CustomerHeaderComponent,
    CustomerDrawerComponent,
    CustomerFooterComponent,
    CustomerBottomNavComponent,
    CartDrawerComponent,
  ],
  templateUrl: './app.component.html',
  styleUrl: './app.component.css',
})
export class AppComponent implements OnInit {
  private readonly auth = inject(AuthService);
  private readonly cart = inject(CartService);
  private readonly flyToCart = inject(FlyToCartService);
  private readonly storefrontTheme = inject(StorefrontThemeService);
  private readonly wishlist = inject(WishlistService);
  private readonly router = inject(Router);
  private readonly seo = inject(SeoService);
  private readonly analytics = inject(AnalyticsService);
  private readonly platformId = inject(PLATFORM_ID);
  readonly locale = inject(LocaleService);

  /** Eager: overlay dismissal and the back button must track navigation on /admin too. */
  readonly shell = inject(CustomerShellState);

  readonly isAdminRoute = signal(this.detectAdminRoute());

  t(key: UiKey): string {
    return this.locale.pick(UI[key].en, UI[key].ar);
  }

  private wasSignedIn = false;

  constructor() {
    void this.shell;

    effect(() => {
      if (this.auth.isAuthenticated()) {
        untracked(() => {
          this.scheduleNonCritical(() => this.wishlist.loadProductIds().subscribe({ error: () => undefined }));
          if (!this.auth.profile()) {
            this.auth.loadProfile().subscribe({ error: () => undefined });
          }
        });
        this.wasSignedIn = true;
      } else {
        this.wishlist.clearLocal();
        if (this.wasSignedIn) {
          this.wasSignedIn = false;
          this.cart.clearLocal();
          this.cart.load().subscribe({ error: () => undefined });
        }
      }
    });

    effect(() => {
      const locale = this.locale.locale();
      untracked(() => {
        this.dropOldCulture(locale);
        this.seo.refresh();
        this.applySiteSchema();
      });
    });
  }

  ngOnInit(): void {
    if (isPlatformBrowser(this.platformId)) {
      this.applyCultureFromQuery();
      this.flyToCart.start();
      this.storefrontTheme.load();
      this.scheduleNonCritical(() => this.cart.load().subscribe());
      this.isAdminRoute.set(this.detectAdminRoute());
      if (this.auth.isAuthenticated() && !this.auth.profile()) {
        this.auth.loadProfile().subscribe({ error: () => undefined });
      }
      this.router.events.pipe(filter((event): event is Scroll => event instanceof Scroll)).subscribe((event) => {
        if (event.position || !event.anchor) {
          // Override the global smooth-scroll behavior for page transitions.
          window.scrollTo({ top: 0, left: 0, behavior: 'instant' });
        }
      });
    }
    this.analytics.init();
    this.applySiteSchema();
    this.applyRouteSeo();
    this.router.events
      .pipe(filter((event) => event instanceof NavigationStart))
      .subscribe(() => this.seo.clearPageStructuredData());
    this.router.events
      .pipe(filter((event) => event instanceof NavigationEnd))
      .subscribe((event) => {
        this.applyRouteSeo();
        this.isAdminRoute.set((event as NavigationEnd).urlAfterRedirects.startsWith('/admin'));
      });
  }

  private detectAdminRoute(): boolean {
    if (isPlatformBrowser(this.platformId)) {
      return window.location.pathname.startsWith('/admin');
    }
    return this.router.url.startsWith('/admin');
  }

  private scheduleNonCritical(task: () => void): void {
    if (!isPlatformBrowser(this.platformId)) {
      task();
      return;
    }
    const win = window as Window & {
      requestIdleCallback?: (cb: () => void, options?: { timeout: number }) => number;
    };
    if (typeof win.requestIdleCallback === 'function') {
      win.requestIdleCallback(() => task(), { timeout: 2000 });
      return;
    }
    window.setTimeout(task, 250);
  }

  private applyCultureFromQuery(): void {
    const culture = new URLSearchParams(window.location.search).get('culture');
    if (culture === 'ar' || culture === 'en') {
      this.locale.setLocale(culture);
    }
  }

  /** After switching the language, `?culture=en` would bring the old one back on the next reload. */
  private dropOldCulture(locale: string): void {
    const culture = this.router.parseUrl(this.router.url).queryParams['culture'];
    if (!isPlatformBrowser(this.platformId) || !culture || culture === locale) return;
    void this.router.navigate([], { queryParams: { culture: null }, queryParamsHandling: 'merge', replaceUrl: true });
  }

  private applyRouteSeo(): void {
    let route: ActivatedRouteSnapshot = this.router.routerState.snapshot.root;
    let noIndex = !!route.data['seoNoIndex'];
    while (route.firstChild) {
      route = route.firstChild;
      noIndex = noIndex || !!route.data['seoNoIndex'];
    }
    this.seo.setRouteIndexable(!noIndex);

    const data = route.data;
    if (data['seoDynamic']) {
      return;
    }
    if (data['seoHome']) {
      this.seo.applyRoute('seoHomeTitle', 'seoHomeDescription');
      return;
    }
    const titleKey = data['seoTitle'] as UiKey | undefined;
    if (titleKey) {
      const descriptionKey = data['seoDescription'] as UiKey | undefined;
      this.seo.applyRoute(titleKey, descriptionKey);
      return;
    }
    this.seo.reset();
  }

  /** Site-wide Organization + WebSite entities (kept across navigations). */
  private applySiteSchema(): void {
    const siteUrl = this.seo.siteUrl;
    const b = environment.business;
    const isAr = this.locale.isArabic();
    this.seo.setStructuredData(
      'organization',
      organizationSchema({
        siteUrl,
        name: b.name,
        alternateName: b.nameAr,
        logoUrl: this.seo.absoluteUrl('/images/logo.png'),
        phone: b.phone,
        email: b.email,
        city: b.city,
        region: b.region,
        country: b.country,
      })
    );
    this.seo.setStructuredData(
      'website',
      websiteSchema(siteUrl, isAr ? b.nameAr : b.name, isAr ? 'ar' : 'en')
    );
  }
}
